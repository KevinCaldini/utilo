#include "Plugin.h"

static const ParamID SemParametro = kNoParamId;

tresult PLUGIN_API Plugin::queryInterface(const TUID iid, void** obj) {
    if (Igual(iid, IPlugFrame_iid)) *obj = static_cast<IPlugFrame*>(this);
    else if (Igual(iid, IComponentHandler_iid) || Igual(iid, FUnknown_iid)) *obj = static_cast<IComponentHandler*>(this);
    else { *obj = nullptr; return kNoInterface; }
    return kResultOk;
}

std::string Plugin::Abrir(Modulo& m, const TUID cid, int taxaDoAparelho) {
    taxa = taxaDoAparelho;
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
    ProcessSetup p{kRealtime, kSample32, Troca::MaxQuadros, (double)taxa};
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
    while (praTela.Tirar(id, v)) if (controle && janela) controle->setParamNormalized(id, v);
}

tresult PLUGIN_API Plugin::restartComponent(int32 o) {
    if (o & (kReloadComponent | kIoChanged | kLatencyChanged)) PostMessageW(tela, WM_REFAZER, 0, 0);
    if (o & kMidiCCAssignmentChanged) PostMessageW(tela, WM_MAPA, 0, 0);
    return kResultOk;
}

// ---------------- o que fica guardado ----------------

static void Bloco(std::vector<char>& r, const std::vector<char>& d) {
    uint32 n = (uint32)d.size(); r.insert(r.end(), (char*)&n, (char*)&n + 4); r.insert(r.end(), d.begin(), d.end());
}

std::vector<char> Plugin::Guardar() {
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
        pedal = false; Controlar(kCtrlSustainOnOff, 0);
        for (int i = 0; i < 128; i++) { presas[i] = false; if (tocando[i]) Nota(i, 0); }
        return;
    }
    if (a == kCtrlSustainOnOff && mapa[a] == SemParametro) {
        // plugin que não conhece o pedal: as notas soltas com ele apertado esperam aqui
        pedal = b >= 64;
        if (!pedal) for (int i = 0; i < 128; i++) if (presas[i]) { presas[i] = false; Nota(i, 0); }
        return;
    }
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
    d.processMode = kRealtime; d.symbolicSampleSize = kSample32; d.numSamples = n;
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
