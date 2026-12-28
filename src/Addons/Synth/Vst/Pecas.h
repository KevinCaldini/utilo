// As peças que um programa de música entrega a um plugin VST3: memória em fluxo, listas de atributos, mensagens, notas e parâmetros.
// Só o que a interface pública (pluginterfaces, licença MIT) pede; nada vem do resto do SDK da Steinberg.
#pragma once

#include <windows.h>
#include <atomic>
#include <cstring>
#include <map>
#include <string>
#include <vector>

#include "pluginterfaces/base/funknown.h"
#include "pluginterfaces/base/ibstream.h"
#include "pluginterfaces/base/ipluginbase.h"
#include "pluginterfaces/gui/iplugview.h"
#include "pluginterfaces/gui/iplugviewcontentscalesupport.h"
#include "pluginterfaces/vst/ivstattributes.h"
#include "pluginterfaces/vst/ivstaudioprocessor.h"
#include "pluginterfaces/vst/ivstcomponent.h"
#include "pluginterfaces/vst/ivsteditcontroller.h"
#include "pluginterfaces/vst/ivstevents.h"
#include "pluginterfaces/vst/ivsthostapplication.h"
#include "pluginterfaces/vst/ivstmessage.h"
#include "pluginterfaces/vst/ivstmidicontrollers.h"
#include "pluginterfaces/vst/ivstparameterchanges.h"
#include "pluginterfaces/vst/ivstpluginterfacesupport.h"
#include "pluginterfaces/vst/ivstprocesscontext.h"
#include "pluginterfaces/vst/ivstunits.h"

using namespace Steinberg;
using namespace Steinberg::Vst;

inline bool Igual(const TUID a, const TUID b) { return memcmp(a, b, sizeof(TUID)) == 0; }

/// Guarda uma interface e a solta sozinho.
template <class T> class Ref {
    T* p = nullptr;
public:
    Ref() {}
    explicit Ref(T* dono) : p(dono) {}
    Ref(const Ref& o) : p(o.p) { if (p) p->addRef(); }
    Ref& operator=(const Ref& o) { if (o.p) o.p->addRef(); Soltar(); p = o.p; return *this; }
    ~Ref() { Soltar(); }
    void Soltar() { if (auto x = p) { p = nullptr; x->release(); } }
    T* operator->() const { return p; }
    T* get() const { return p; }
    explicit operator bool() const { return p != nullptr; }
    void** Lugar() { Soltar(); return reinterpret_cast<void**>(&p); }
    /// A interface I deste objeto (vazio: ele não tem).
    template <class I> Ref<I> Como(const TUID iid) const { Ref<I> r; if (p && p->queryInterface(iid, r.Lugar()) != kResultOk) return Ref<I>(); return r; }
};

/// Conta as referências dos objetos que nascem com new.
template <class I> class Contado : public I {
    std::atomic<uint32> n{1};
public:
    virtual ~Contado() {}
    uint32 PLUGIN_API addRef() override { return ++n; }
    uint32 PLUGIN_API release() override { uint32 r = --n; if (r == 0) delete this; return r; }
};

#define RESPONDE_A(Interface)                                                                     \
    tresult PLUGIN_API queryInterface(const TUID iid, void** obj) override {                      \
        if (Igual(iid, FUnknown_iid) || Igual(iid, Interface##_iid)) { addRef(); *obj = this; return kResultOk; } \
        *obj = nullptr; return kNoInterface;                                                      \
    }

/// Um arquivo na memória: é por ele que o plugin guarda e recebe de volta o que a pessoa escolheu.
class Fluxo : public Contado<IBStream> {
    size_t pos = 0;
public:
    std::vector<char> dados;
    Fluxo() {}
    explicit Fluxo(std::vector<char> d) : dados(std::move(d)) {}
    RESPONDE_A(IBStream)
    tresult PLUGIN_API read(void* b, int32 n, int32* lidos) override {
        size_t k = n < 0 || pos >= dados.size() ? 0 : std::min<size_t>(n, dados.size() - pos);
        if (k) memcpy(b, dados.data() + pos, k);
        pos += k; if (lidos) *lidos = (int32)k;
        return kResultOk;
    }
    tresult PLUGIN_API write(void* b, int32 n, int32* gravados) override {
        if (n < 0) return kInvalidArgument;
        if (pos + n > dados.size()) dados.resize(pos + n);
        if (n) memcpy(dados.data() + pos, b, n);
        pos += n; if (gravados) *gravados = n;
        return kResultOk;
    }
    tresult PLUGIN_API seek(int64 p, int32 modo, int64* onde) override {
        int64 de = modo == kIBSeekCur ? (int64)pos : modo == kIBSeekEnd ? (int64)dados.size() : 0;
        if (de + p < 0) return kInvalidArgument;
        pos = (size_t)(de + p); if (onde) *onde = (int64)pos;
        return kResultOk;
    }
    tresult PLUGIN_API tell(int64* onde) override { if (onde) *onde = (int64)pos; return kResultOk; }
    void DoComeco() { pos = 0; }
};

class Atributos : public Contado<IAttributeList> {
    struct Valor { int64 i = 0; double f = 0; std::u16string s; std::vector<char> b; };
    std::map<std::string, Valor> v;
public:
    RESPONDE_A(IAttributeList)
    tresult PLUGIN_API setInt(AttrID id, int64 x) override { v[id].i = x; return kResultOk; }
    tresult PLUGIN_API getInt(AttrID id, int64& x) override { auto a = v.find(id); if (a == v.end()) return kResultFalse; x = a->second.i; return kResultOk; }
    tresult PLUGIN_API setFloat(AttrID id, double x) override { v[id].f = x; return kResultOk; }
    tresult PLUGIN_API getFloat(AttrID id, double& x) override { auto a = v.find(id); if (a == v.end()) return kResultFalse; x = a->second.f; return kResultOk; }
    tresult PLUGIN_API setString(AttrID id, const TChar* s) override { v[id].s = s; return kResultOk; }
    tresult PLUGIN_API getString(AttrID id, TChar* s, uint32 bytes) override {
        auto a = v.find(id); if (a == v.end() || bytes < sizeof(TChar)) return kResultFalse;
        size_t n = std::min<size_t>(a->second.s.size(), bytes / sizeof(TChar) - 1);
        memcpy(s, a->second.s.data(), n * sizeof(TChar)); s[n] = 0;
        return kResultOk;
    }
    tresult PLUGIN_API setBinary(AttrID id, const void* d, uint32 n) override { auto c = (const char*)d; v[id].b.assign(c, c + n); return kResultOk; }
    tresult PLUGIN_API getBinary(AttrID id, const void*& d, uint32& n) override {
        auto a = v.find(id); if (a == v.end()) { n = 0; return kResultFalse; }
        d = a->second.b.data(); n = (uint32)a->second.b.size();
        return kResultOk;
    }
};

class Mensagem : public Contado<IMessage> {
    std::string id; Atributos* a = new Atributos();
public:
    ~Mensagem() { a->release(); }
    RESPONDE_A(IMessage)
    FIDString PLUGIN_API getMessageID() override { return id.c_str(); }
    void PLUGIN_API setMessageID(FIDString x) override { id = x ? x : ""; }
    IAttributeList* PLUGIN_API getAttributes() override { return a; }
};

/// As notas de um bloco. Nada é criado na linha do áudio.
class Notas : public IEventList {
    static const int32 Maximo = 512;
    Event e[Maximo]; int32 n = 0;
public:
    RESPONDE_A(IEventList)
    uint32 PLUGIN_API addRef() override { return 1; }
    uint32 PLUGIN_API release() override { return 1; }
    int32 PLUGIN_API getEventCount() override { return n; }
    tresult PLUGIN_API getEvent(int32 i, Event& x) override { if (i < 0 || i >= n) return kResultFalse; x = e[i]; return kResultOk; }
    tresult PLUGIN_API addEvent(Event& x) override { if (n >= Maximo) return kResultFalse; e[n++] = x; return kResultOk; }
    void Limpar() { n = 0; }
};

/// As mudanças de um parâmetro dentro do bloco.
class Pontos : public IParamValueQueue {
    static const int32 Maximo = 32;
    int32 onde[Maximo]; ParamValue v[Maximo]; int32 n = 0;
public:
    ParamID id = 0;
    RESPONDE_A(IParamValueQueue)
    uint32 PLUGIN_API addRef() override { return 1; }
    uint32 PLUGIN_API release() override { return 1; }
    ParamID PLUGIN_API getParameterId() override { return id; }
    int32 PLUGIN_API getPointCount() override { return n; }
    tresult PLUGIN_API getPoint(int32 i, int32& quadro, ParamValue& x) override { if (i < 0 || i >= n) return kResultFalse; quadro = onde[i]; x = v[i]; return kResultOk; }
    tresult PLUGIN_API addPoint(int32 quadro, ParamValue x, int32& i) override {
        i = n < Maximo ? n++ : Maximo - 1;      // cheio: vale o último valor
        onde[i] = quadro; v[i] = x;
        return kResultOk;
    }
    void Limpar(ParamID x) { id = x; n = 0; }
};

class Parametros : public IParameterChanges {
    static const int32 Maximo = 256;
    Pontos p[Maximo]; int32 n = 0;
public:
    RESPONDE_A(IParameterChanges)
    uint32 PLUGIN_API addRef() override { return 1; }
    uint32 PLUGIN_API release() override { return 1; }
    int32 PLUGIN_API getParameterCount() override { return n; }
    IParamValueQueue* PLUGIN_API getParameterData(int32 i) override { return i < 0 || i >= n ? nullptr : &p[i]; }
    IParamValueQueue* PLUGIN_API addParameterData(const ParamID& id, int32& i) override {
        for (i = 0; i < n; i++) if (p[i].id == id) return &p[i];
        if (n >= Maximo) { i = -1; return nullptr; }
        i = n++; p[i].Limpar(id);
        return &p[i];
    }
    void Por(ParamID id, int32 quadro, ParamValue v) { int32 i; if (auto f = addParameterData(id, i)) f->addPoint(quadro, v, i); }
    void Limpar() { n = 0; }
};

/// Fila de parâmetros entre a linha da tela e a do áudio: uma escreve, a outra lê, sem trava.
class FilaDeParametros {
    static const uint32 Tamanho = 2048;
    struct { ParamID id; ParamValue v; } f[Tamanho];
    std::atomic<uint32> w{0}, r{0};
public:
    void Por(ParamID id, ParamValue v) {
        uint32 a = w.load(std::memory_order_relaxed);
        if (a - r.load(std::memory_order_acquire) >= Tamanho) return;
        f[a % Tamanho] = {id, v}; w.store(a + 1, std::memory_order_release);
    }
    bool Tirar(ParamID& id, ParamValue& v) {
        uint32 a = r.load(std::memory_order_relaxed);
        if (a == w.load(std::memory_order_acquire)) return false;
        id = f[a % Tamanho].id; v = f[a % Tamanho].v; r.store(a + 1, std::memory_order_release);
        return true;
    }
};
