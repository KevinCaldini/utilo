// Um instrumento VST3 aberto: o som, os controles e a janela dele.
#pragma once
#include "Modulo.h"
#include "Troca.h"

/// O que o plugin pergunta ao programa em que está: o nome, e mensagens vazias para as duas metades dele conversarem.
class Casa : public IHostApplication {
public:
    RESPONDE_A(IHostApplication)
    uint32 PLUGIN_API addRef() override { return 1; }
    uint32 PLUGIN_API release() override { return 1; }
    tresult PLUGIN_API getName(String128 n) override { const char16_t* t = u"Utilo Synth"; int i = 0; do n[i] = t[i]; while (t[i++]); return kResultOk; }
    tresult PLUGIN_API createInstance(TUID cid, TUID iid, void** obj) override {
        *obj = nullptr;
        FUnknown* u = nullptr;
        if (Igual(cid, IMessage_iid)) u = new Mensagem(); else if (Igual(cid, IAttributeList_iid)) u = new Atributos(); else return kNoInterface;
        tresult r = u->queryInterface(iid, obj); u->release();
        return r;
    }
};

class Plugin : public IComponentHandler, public IPlugFrame {
public:
    /// Mensagens que o plugin manda à linha da tela.
    static const UINT WM_REFAZER = WM_APP + 1, WM_MAPA = WM_APP + 2;

    explicit Plugin(HWND ordens) : tela(ordens) {}
    virtual ~Plugin() {}

    // ---- linha da tela ----
    std::string Abrir(Modulo& m, const TUID cid, int taxa);
    void Fechar();
    void Refazer();
    void LerMapa();
    /// Os valores que o som mudou sozinho (medidores, LFO) chegam aos controles da janela.
    void AcertarTela();
    std::vector<char> Guardar();
    void Devolver(const std::vector<char>& d);

    void Mostrar(bool sim, bool porCima);
    bool Mostrando() const { return janela != nullptr; }
    bool TemJanela() const { return (bool)controle; }

    // ---- linha do áudio ----
    void Tocar(Troca& t);

    // ---- IComponentHandler e IPlugFrame ----
    tresult PLUGIN_API queryInterface(const TUID iid, void** obj) override;
    uint32 PLUGIN_API addRef() override { return 1; }
    uint32 PLUGIN_API release() override { return 1; }
    tresult PLUGIN_API beginEdit(ParamID) override { return kResultOk; }
    tresult PLUGIN_API performEdit(ParamID id, ParamValue v) override { praOSom.Por(id, v); return kResultOk; }
    tresult PLUGIN_API endEdit(ParamID) override { return kResultOk; }
    tresult PLUGIN_API restartComponent(int32 o) override;
    tresult PLUGIN_API resizeView(IPlugView* v, ViewRect* r) override;

private:
    HWND tela;
    Casa casa;
    Ref<IComponent> som;
    Ref<IAudioProcessor> processo;
    Ref<IEditController> controle;
    bool controleAParte = false, ligado = false;
    int taxa = 48000;

    // os sons de saída e de entrada do plugin: a saída principal é a que se ouve
    struct Barramentos { std::vector<AudioBusBuffers> b; std::vector<std::vector<float>> dados; std::vector<std::vector<float*>> canais; };
    Barramentos saidas, entradas;
    void Montar(Barramentos& b, BusDirection d);
    std::string Ligar();
    void Desligar();

    SRWLOCK trava = SRWLOCK_INIT;       // fechada enquanto o plugin é refeito: a linha do áudio não espera, dá silêncio
    Notas notas; Parametros vao, vem;
    ProcessContext contexto;
    FilaDeParametros praOSom, praTela;
    std::atomic<ParamID> mapa[kCountCtrlNumber];
    bool tocando[128] = {}, presas[128] = {}, pedal = false;
    void Midi(uint32 m);
    void Nota(int n, float forca);
    void Controlar(int qual, double v);

    // a janela do próprio plugin
    HWND janela = nullptr;
    Ref<IPlugView> vista;
    static LRESULT CALLBACK Mensagens(HWND h, UINT m, WPARAM w, LPARAM l);
    void Caber(int w, int h);
};
