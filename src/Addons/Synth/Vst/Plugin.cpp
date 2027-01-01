#include "Plugin.h"
#include <cmath>
#include <sstream>

static const ParamID SemParametro = kNoParamId;

tresult PLUGIN_API Plugin::queryInterface(const TUID iid, void** obj) {
    if (Igual(iid, IPlugFrame_iid)) *obj = static_cast<IPlugFrame*>(this);
    else if (Igual(iid, IComponentHandler2_iid)) *obj = static_cast<IComponentHandler2*>(this);
    else if (Igual(iid, IUnitHandler_iid)) *obj = static_cast<IUnitHandler*>(this);
    else if (Igual(iid, IComponentHandler_iid) || Igual(iid, FUnknown_iid)) *obj = static_cast<IComponentHandler*>(this);
    else { *obj = nullptr; return kNoInterface; }
    return kResultOk;
}

std::string Plugin::Abrir(Modulo& m, const TUID cid, int taxaDoAparelho, bool semPressa) {
    taxa = taxaDoAparelho; modo = semPressa ? kOffline : kRealtime;
    for (auto& x : mapa) x = SemParametro;
    if (auto f3 = Ref<IPluginFactory3>(); m.Fabrica()->queryInterface(IPluginFactory3_iid, f3.Lugar()) == kResultOk && f3) f3->setHostContext(&casa);
    if (m.Fabrica()->createInstance(cid, IComponent_iid, som.Lugar()) != kResultOk || !som) return "o plugin não criou o instrumento";
    if (som->initialize(&casa) != kResultOk) return "o plugin não iniciou";
    processo = som.Como<IAudioProcessor>(IAudioProcessor_iid);
    if (!processo) return "o plugin não gera som";

    // os controles podem ser o mesmo objeto do som ou outro, que conversa com ele por mensagens
    controle = som.Como<IEditController>(IEditController_iid);
    TUID outro;
    if (!controle && som->getControllerClassId(outro) == kResultOk && m.Fabrica()->createInstance(outro, IEditController_iid, controle.Lugar()) == kResultOk && controle) {
        controleAParte = true;
        if (controle->initialize(&casa) != kResultOk) controle.Soltar(), controleAParte = false;
    }
    if (controle) {
        controle->setComponentHandler(this);
        auto a = som.Como<IConnectionPoint>(IConnectionPoint_iid); auto b = controle.Como<IConnectionPoint>(IConnectionPoint_iid);
        if (controleAParte && a && b) { a->connect(b.get()); b->connect(a.get()); }
        Ref<Fluxo> f(new Fluxo());
        if (som->getState(f.get()) == kResultOk) { f->DoComeco(); controle->setComponentState(f.get()); }
    }
    LerMapa();
    return Ligar();
}

void Plugin::Montar(Barramentos& b, BusDirection d) {
    int32 n = som->getBusCount(kAudio, d);
    b.b.assign(n, AudioBusBuffers()); b.dados.assign(n, {}); b.canais.assign(n, {});
    for (int32 i = 0; i < n; i++) {
        BusInfo info; memset((void*)&info, 0, sizeof info);
        som->getBusInfo(kAudio, d, i, info);
        int32 c = std::max<int32>(0, std::min<int32>(info.channelCount, 64));
        b.dados[i].assign((size_t)c * Troca::MaxQuadros, 0.f);
        for (int32 k = 0; k < c; k++) b.canais[i].push_back(b.dados[i].data() + (size_t)k * Troca::MaxQuadros);
        b.b[i].numChannels = c; b.b[i].channelBuffers32 = b.canais[i].data();
        som->activateBus(kAudio, d, i, d == kOutput && i == 0);
    }
}

std::string Plugin::Ligar() {
    if (processo->canProcessSampleSize(kSample32) != kResultOk) return "o plugin não trabalha com som de 32 bits";
    // pede estéreo em tudo; quem não aceita diz o que usa
    int32 ne = som->getBusCount(kAudio, kInput), ns = som->getBusCount(kAudio, kOutput);
    if (ns < 1) return "o plugin não tem saída de som";
    std::vector<SpeakerArrangement> e(ne, SpeakerArr::kStereo), s(ns, SpeakerArr::kStereo);
    processo->setBusArrangements(e.data(), ne, s.data(), ns);
    ProcessSetup p{modo, kSample32, Troca::MaxQuadros, (double)taxa};
    if (processo->setupProcessing(p) != kResultOk) return "o plugin não aceitou a taxa de " + std::to_string(taxa) + " Hz";
    Montar(entradas, kInput); Montar(saidas, kOutput);
    if (saidas.b[0].numChannels < 1) return "o plugin não tem saída de som";
    if (som->getBusCount(kEvent, kInput) < 1) return "o plugin não recebe notas";
    som->activateBus(kEvent, kInput, 0, true);
    if (som->setActive(true) != kResultOk) return "o plugin não ligou";
    processo->setProcessing(true);
    memset((void*)&contexto, 0, sizeof contexto);
    contexto.state = ProcessContext::kTempoValid | ProcessContext::kTimeSigValid | ProcessContext::kProjectTimeMusicValid | ProcessContext::kContTimeValid;
    contexto.sampleRate = taxa; contexto.tempo = 120; contexto.timeSigNumerator = contexto.timeSigDenominator = 4;
    ligado = true;
    return "";
}

void Plugin::Desligar() {
    if (!ligado) return;
    ligado = false;
    processo->setProcessing(false); som->setActive(false);
}

/// O plugin mudou de saídas ou de atraso: desliga e liga de novo, com a linha do áudio dando silêncio enquanto isso.
void Plugin::Refazer() {
    AcquireSRWLockExclusive(&trava);
    Desligar(); std::string erro = Ligar();
    ReleaseSRWLockExclusive(&trava);
    if (!erro.empty()) Dizer("erro\t" + erro);
}

void Plugin::Fechar() {
    Mostrar(false, false);
    AcquireSRWLockExclusive(&trava);
    Desligar();
    ReleaseSRWLockExclusive(&trava);
    if (controle) {
        auto a = som.Como<IConnectionPoint>(IConnectionPoint_iid); auto b = controle.Como<IConnectionPoint>(IConnectionPoint_iid);
        if (controleAParte && a && b) { a->disconnect(b.get()); b->disconnect(a.get()); }
        controle->setComponentHandler(nullptr);
        if (controleAParte) controle->terminate();
    }
    controle.Soltar(); processo.Soltar();
    if (som) som->terminate();
    som.Soltar();
}

/// Que parâmetro cada controle MIDI (pedal, modulação, pitch bend...) move neste plugin.
void Plugin::LerMapa() {
    auto m = controle ? controle.Como<IMidiMapping>(IMidiMapping_iid) : Ref<IMidiMapping>();
    for (int i = 0; i < kCountCtrlNumber; i++) {
        ParamID id = SemParametro;
        if (!m || m->getMidiControllerAssignment(0, 0, (CtrlNumber)i, id) != kResultOk) id = SemParametro;
        mapa[i] = id;
    }
}

void Plugin::AcertarTela() {
    ParamID id; ParamValue v;
    while (praTela.Tirar(id, v)) if (controle) controle->setParamNormalized(id, v);
}

tresult PLUGIN_API Plugin::restartComponent(int32 o) {
    if (o & (kReloadComponent | kIoChanged | kLatencyChanged)) PostMessageW(tela, WM_REFAZER, 0, 0);
    if (o & kMidiCCAssignmentChanged) PostMessageW(tela, WM_MAPA, 0, 0);
    if (o & (kReloadComponent | kParamTitlesChanged)) PostMessageW(tela, WM_PROGRAMAS, 0, 0);
    PostMessageW(tela, WM_CONTAR, 0, 0);
    return kResultOk;
}

// ---------------- o que fica guardado ----------------

static void Bloco(std::vector<char>& r, const std::vector<char>& d) {
    uint32 n = (uint32)d.size(); r.insert(r.end(), (char*)&n, (char*)&n + 4); r.insert(r.end(), d.begin(), d.end());
}

std::vector<char> Plugin::Guardar() {
    PorAjustes(true);
    std::vector<char> r = {'U', 'S', 'Y', '1'};
    Ref<Fluxo> a(new Fluxo()), b(new Fluxo());
    if (som->getState(a.get()) != kResultOk) a->dados.clear();
    if (!controle || controle->getState(b.get()) != kResultOk) b->dados.clear();
    if (a->dados.empty() && b->dados.empty()) return {};
    Bloco(r, a->dados); Bloco(r, b->dados);
    return r;
}

void Plugin::Devolver(const std::vector<char>& d) {
    if (d.size() < 12 || memcmp(d.data(), "USY1", 4)) return;
    std::vector<char> parte[2]; size_t p = 4;
    for (auto& x : parte) {
        uint32 n; if (p + 4 > d.size()) return;
        memcpy(&n, d.data() + p, 4); p += 4;
        if (n > d.size() - p) return;
        x.assign(d.begin() + p, d.begin() + p + n); p += n;
    }
    if (!parte[0].empty()) {
        Ref<Fluxo> f(new Fluxo(parte[0]));
        som->setState(f.get());
        if (controle) { f->DoComeco(); controle->setComponentState(f.get()); }
    }
    if (controle && !parte[1].empty()) { Ref<Fluxo> f(new Fluxo(parte[1])); controle->setState(f.get()); }
}

// ---------------- que som está em uso ----------------

static std::string Limpo(const TChar* t) {
    std::string s = Utf8((const wchar_t*)t);
    for (auto& c : s) if ((unsigned char)c < 32) c = ' ';
    size_t a = s.find_first_not_of(' '), b = s.find_last_not_of(' ');
    return a == std::string::npos ? "" : s.substr(a, b - a + 1);
}

static std::string Numero(double v) { char s[32]; snprintf(s, sizeof s, "%.5f", v); return s; }

void Plugin::LerProgramas() {
    static const int32 Maximo = 1024;
    programa = kNoParamId; programas = 0; programaDito = -1; controles.clear();
    if (!controle) return;
    // plugins grandes têm milhares de parâmetros: só vão para a tela os de tocar, reconhecidos pelo nome, nesta ordem (a dinâmica é a primeira e a
    // reverberação, a terceira: é por esses lugares que o resto desta função as acha)
    static const char* const nomes[] = {"dynamics", "global gain", "reverb", "global pan", "global tune"};
    static const int Nomes = sizeof nomes / sizeof *nomes;
    std::vector<Controle> achados[Nomes];
    for (int32 i = 0, n = std::min<int32>(controle->getParameterCount(), 4096); i < n; i++) {
        ParameterInfo p; memset((void*)&p, 0, sizeof p);
        if (controle->getParameterInfo(i, p) != kResultOk) continue;
        if (p.flags & ParameterInfo::kIsProgramChange) { if (programa == kNoParamId && p.stepCount > 0) { programa = p.id; programas = std::min(p.stepCount + 1, Maximo); } continue; }
        if (i >= 512 || (p.flags & (ParameterInfo::kIsHidden | ParameterInfo::kIsReadOnly | ParameterInfo::kIsBypass))) continue;
        std::string t = Limpo(p.title), m = t; for (auto& c : m) c = (char)tolower((unsigned char)c);
        for (int k = 0; k < Nomes; k++) {
            size_t c = strlen(nomes[k]);
            // "Reverb" e "Reverb Amount", mas não "Reverberate"
            if (m.compare(0, c, nomes[k]) || (m.size() > c && isalpha((unsigned char)m[c]))) continue;
            if (achados[k].empty()) { double v = controle->getParamNormalized(p.id); achados[k].push_back({p.id, t, Limpo(p.units), p.stepCount, p.defaultNormalizedValue, v, TextoDe(p.id, v)}); }
            break;
        }
    }
    // som sem o controle da dinâmica, mas que conta os ajustes no estado: a dinâmica e a reverberação são mudadas lá (PorAjustes)
    SomDoPlugin s; Ref<Fluxo> e(new Fluxo());
    pelosAjustes = contaOSom && som->getState(e.get()) == kResultOk && LerSom(e->dados, s) && s.dinamica >= 0 && s.reverb >= 0;
    if (!pelosAjustes || !achados[0].empty()) espera.clear();
    else {
        achados[0].push_back({SoNoEstado, "Dynamics", "", 0, 0, s.dinamica, Numero(s.dinamica), "i_dynamics", s.dinamica});
        if (achados[2].empty()) achados[2].push_back({SoNoEstado + 1, "Reverb", "", 0, 0, s.reverb, Numero(s.reverb), "i_reverb", s.reverb});
        else {
            // os dois lados do mesmo controle: vale o do plugin, a não ser que ele esteja como veio de fábrica
            auto& c = achados[2][0]; c.ajuste = "i_reverb"; c.guardado = s.reverb;
            if (!espera.count(c.ajuste) && fabs(c.valor - s.reverb) > 0.005) {
                if (fabs(c.valor - c.padrao) > 0.005) Esperar(c, c.valor, 1500);
                else { controle->setParamNormalized(c.id, s.reverb); praOSom.Por(c.id, s.reverb); c.valor = s.reverb; c.texto = TextoDe(c.id, s.reverb); }
            }
        }
        for (int k : {0, 2}) for (auto& c : achados[k]) if (auto p = espera.find(c.ajuste); c.id >= SoNoEstado && p != espera.end()) c.valor = p->second, c.texto = Numero(c.valor);
    }
    for (auto& l : achados) for (auto& c : l) controles.push_back(c);
    std::vector<std::string> l; bool algum = false;
    for (int32 i = 0; i < programas; i++) {
        String128 t = {}; if (controle->getParamStringByValue(programa, programas > 1 ? (double)i / (programas - 1) : 0, t) != kResultOk) t[0] = 0;
        l.push_back(Limpo(t)); if (!l.back().empty()) algum = true;
    }
    if (!algum) { programa = kNoParamId; programas = 0; l.clear(); }
    Dizer("programas\t" + std::to_string(l.size()));
    for (size_t i = 0; i < l.size(); i++) Dizer("programa\t" + l[i]);
    Dizer("controles\t" + std::to_string(controles.size()));
    for (auto& c : controles) Dizer("controle\t" + std::to_string(c.id) + "\t" + c.titulo + "\t" + c.unidade + "\t" + std::to_string(c.passos) + "\t" + Numero(c.padrao) + "\t" + Numero(c.valor) + "\t" + c.texto);
}

std::string Plugin::TextoDe(ParamID id, double v) {
    String128 t = {};
    return controle->getParamStringByValue(id, v, t) == kResultOk ? Limpo(t) : "";
}

void Plugin::ContarValores() {
    if (!controle) return;
    for (auto& c : controles) {
        if (c.id >= SoNoEstado) continue;
        double v = controle->getParamNormalized(c.id);
        if (v == c.valor) continue;
        DizerValor(c, v, TextoDe(c.id, v));
        // mexido na janela do plugin; a diferença pequena é só o arredondamento do que acabou de ser guardado
        if (!c.ajuste.empty() && fabs(v - c.guardado) > 0.005) Esperar(c, v, 120);
    }
}

void Plugin::DizerValor(Controle& c, double v, const std::string& texto) {
    c.valor = v; c.texto = texto;
    Dizer("valor\t" + std::to_string(c.id) + "\t" + Numero(v) + "\t" + texto);
}

void Plugin::Esperar(Controle& c, double v, DWORD quanto) { espera[c.ajuste] = v; mexeu = GetTickCount(); calma = quanto; }

void Plugin::PorAjustes(bool ja) {
    if (espera.empty()) return;
    DWORD faz = GetTickCount() - mexeu;
    if (!ja) {
        if (faz < calma || (Mostrando() && GetAsyncKeyState(VK_LBUTTON) < 0)) return;
        if (faz < calma + 600) for (bool t : tocando) if (t) return;
    }
    Ref<Fluxo> e(new Fluxo()); auto vao = espera; espera.clear();
    if (som->getState(e.get()) != kResultOk) return;
    auto novo = e->dados;
    for (auto& a : vao) {
        for (auto& c : controles) if (c.ajuste == a.first) c.guardado = a.second;
        auto d = ComAjuste(novo, a.first, a.second); if (!d.empty()) novo.swap(d);
    }
    TrocarEstado(novo);
}

void Plugin::TrocarEstado(const std::vector<char>& novo) {
    Ref<Fluxo> f(new Fluxo(novo));
    som->setState(f.get());
    if (controle) { f->DoComeco(); controle->setComponentState(f.get()); }
    // o som recomeça sem saber do pedal, que o teclado só conta quando ele se mexe
    if (pedalNoPlugin && mapa[kCtrlSustainOnOff] != SemParametro) praOSom.Por(mapa[kCtrlSustainOnOff], 1);
}

/// O mesmo que a janela do plugin faz: muda o controle e põe o valor novo no próximo bloco de som.
void Plugin::Ajustar(ParamID id, double v) {
    v = v < 0 ? 0 : v > 1 ? 1 : v;
    for (auto& c : controles) if (c.id == id) {
        if (!c.ajuste.empty()) Esperar(c, v, 120);
        if (id >= SoNoEstado) { DizerValor(c, v, Numero(v)); return; }
        controle->setParamNormalized(id, v); praOSom.Por(id, v); ContarValores(); return;
    }
}

double Plugin::Contar() {
    LARGE_INTEGER a, b, f; QueryPerformanceFrequency(&f); QueryPerformanceCounter(&a);
    if (programa != kNoParamId && controle) {
        int32 i = (int32)(controle->getParamNormalized(programa) * (programas - 1) + 0.5);
        if (i != programaDito) { programaDito = i; Dizer("atual\t" + std::to_string(i)); }
    }
    // o estado de alguns plugins tem centenas de MB: só volta a ser pedido a quem conta o nome do som
    // nele, e uma vez a cada fechada da tela (a pessoa pode ter escolhido o primeiro som ali)
    if (perguntar || contaOSom) {
        perguntar = false;
        Ref<Fluxo> e(new Fluxo()); SomDoPlugin s;
        contaOSom = som->getState(e.get()) == kResultOk && LerSom(e->dados, s);
        if (contaOSom && !(s == somDito)) { somDito = s; char v[64]; snprintf(v, sizeof v, "\t%.3f\t%.3f", s.dinamica, s.reverb); Dizer("som\t" + s.nome + "\t" + s.arquivo + v); }
        if ((contaOSom && s.dinamica >= 0 && s.reverb >= 0) != pelosAjustes) PostMessageW(tela, WM_PROGRAMAS, 0, 0);
        else if (contaOSom && espera.empty()) for (auto& c : controles) if (!c.ajuste.empty()) {
            c.guardado = c.ajuste == "i_reverb" ? s.reverb : s.dinamica;
            if (c.id >= SoNoEstado && fabs(c.valor - c.guardado) > 0.0005) DizerValor(c, c.guardado, Numero(c.guardado));
        }
    }
    QueryPerformanceCounter(&b);
    return (b.QuadPart - a.QuadPart) * 1000.0 / f.QuadPart;
}

void Plugin::Programa(int qual) {
    if (programa == kNoParamId || qual < 0 || qual >= programas || programas < 2) return;
    double v = (double)qual / (programas - 1);
    controle->setParamNormalized(programa, v); praOSom.Por(programa, v);
}

void Plugin::OutroSom(const std::string& patches, const std::string& versao, const std::string& nome) {
    Ref<Fluxo> e(new Fluxo());
    if (!contaOSom || som->getState(e.get()) != kResultOk) return;
    std::vector<std::string> dele; std::stringstream lista(patches);
    for (std::string um; std::getline(lista, um, '|');) if (!um.empty() && dele.size() < 2) dele.push_back(um);
    auto novo = ComOutroSom(e->dados, dele, versao, nome);
    if (novo.empty()) return;
    espera.clear();
    TrocarEstado(novo);
}

// ---------------- a linha do áudio ----------------

void Plugin::Nota(int n, float forca) {
    Event e; memset((void*)&e, 0, sizeof e);
    e.flags = Event::kIsLive;
    if (forca > 0) { e.type = Event::kNoteOnEvent; e.noteOn.pitch = (int16)n; e.noteOn.velocity = forca; e.noteOn.noteId = -1; }
    else { e.type = Event::kNoteOffEvent; e.noteOff.pitch = (int16)n; e.noteOff.noteId = -1; }
    notas.addEvent(e);
    tocando[n] = forca > 0;
}

void Plugin::Controlar(int qual, double v) { ParamID id = mapa[qual]; if (id != SemParametro) vao.Por(id, 0, v); }

void Plugin::Midi(uint32 m) {
    int tipo = m & 0xF0, a = m >> 8 & 0x7F, b = m >> 16 & 0x7F;
    if (tipo == 0x90 && b > 0) { presas[a] = false; if (tocando[a]) Nota(a, 0); Nota(a, b / 127.f); return; }
    if (tipo == 0x80 || tipo == 0x90) {
        if (pedal && tocando[a]) presas[a] = true; else if (tocando[a]) Nota(a, 0);
        return;
    }
    if (tipo == 0xE0) { Controlar(kPitchBend, (a | b << 7) / 16383.0); return; }
    if (tipo == 0xD0) { Controlar(kAfterTouch, a / 127.0); return; }
    if (tipo != 0xB0) return;
    if (a == kCtrlAllNotesOff || a == kCtrlAllSoundsOff) {
        pedal = pedalNoPlugin = false; Controlar(kCtrlSustainOnOff, 0);
        for (int i = 0; i < 128; i++) { presas[i] = false; if (tocando[i]) Nota(i, 0); }
        return;
    }
    if (a == kCtrlSustainOnOff && mapa[a] == SemParametro) {
        // plugin que não conhece o pedal: as notas soltas com ele apertado esperam aqui
        pedal = b >= 64;
        if (!pedal) for (int i = 0; i < 128; i++) if (presas[i]) { presas[i] = false; Nota(i, 0); }
        return;
    }
    if (a == kCtrlSustainOnOff) pedalNoPlugin = b >= 64;
    Controlar(a, b / 127.0);
}

void Plugin::Tocar(Troca& t) {
    int n = t.quadros; if (n < 0) n = 0; if (n > Troca::MaxQuadros) n = Troca::MaxQuadros;
    if (!TryAcquireSRWLockExclusive(&trava)) { memset(t.esquerda, 0, n * 4); memset(t.direita, 0, n * 4); return; }
    if (!ligado || n == 0) { memset(t.esquerda, 0, n * 4); memset(t.direita, 0, n * 4); ReleaseSRWLockExclusive(&trava); return; }
    notas.Limpar(); vao.Limpar(); vem.Limpar();
    ParamID id; ParamValue v;
    while (praOSom.Tirar(id, v)) vao.Por(id, 0, v);
    int m = t.eventos; if (m > Troca::MaxEventos) m = Troca::MaxEventos;
    for (int i = 0; i < m; i++) Midi(t.midi[i]);
    for (auto& b : saidas.b) b.silenceFlags = 0;
    for (auto& b : entradas.b) b.silenceFlags = b.numChannels >= 64 ? ~0ull : (1ull << b.numChannels) - 1;

    ProcessData d;
    d.processMode = modo; d.symbolicSampleSize = kSample32; d.numSamples = n;
    d.numInputs = (int32)entradas.b.size(); d.inputs = entradas.b.empty() ? nullptr : entradas.b.data();
    d.numOutputs = (int32)saidas.b.size(); d.outputs = saidas.b.data();
    d.inputEvents = &notas; d.inputParameterChanges = &vao; d.outputParameterChanges = &vem; d.processContext = &contexto;
    bool foi = processo->process(d) == kResultOk;
    contexto.projectTimeSamples += n; contexto.continousTimeSamples += n;
    contexto.projectTimeMusic = contexto.projectTimeSamples / (double)taxa * 2;

    auto& s = saidas.b[0];
    int esq = 0, dir = s.numChannels > 1 ? 1 : 0;
    if (!foi) { memset(t.esquerda, 0, n * 4); memset(t.direita, 0, n * 4); }
    else { memcpy(t.esquerda, s.channelBuffers32[esq], n * 4); memcpy(t.direita, s.channelBuffers32[dir], n * 4); }
    for (int32 i = 0, k = vem.getParameterCount(); i < k; i++) {
        auto f = vem.getParameterData(i); int32 q; ParamValue x; int32 u = f->getPointCount();
        if (u > 0 && f->getPoint(u - 1, q, x) == kResultOk) praTela.Por(f->getParameterId(), x);
    }
    ReleaseSRWLockExclusive(&trava);
}
