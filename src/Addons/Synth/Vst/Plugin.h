// Um instrumento VST3 aberto: o som, os controles e a janela dele.
#pragma once
#include <map>
#include "Modulo.h"
#include "Sons.h"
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

class Plugin : public IComponentHandler, public IComponentHandler2, public IUnitHandler, public IPlugFrame {
public:
    /// Mensagens que o plugin manda à linha da tela.
    static const UINT WM_REFAZER = WM_APP + 1, WM_MAPA = WM_APP + 2, WM_CONTAR = WM_APP + 3, WM_PROGRAMAS = WM_APP + 4;

    explicit Plugin(HWND ordens) : tela(ordens) {}
    virtual ~Plugin() {}

    // ---- linha da tela ----
    /// "semPressa": o som vai para um arquivo, e o plugin pode levar o tempo que quiser em cada bloco.
    std::string Abrir(Modulo& m, const TUID cid, int taxa, bool semPressa);
    void Fechar();
    void Refazer();
    void LerMapa();
    /// Os valores que o som mudou sozinho (medidores, LFO) chegam aos controles da janela.
    void AcertarTela();
    std::vector<char> Guardar();
    void Devolver(const std::vector<char>& d);

    /// Diz ao Utilo os programas que o plugin tem (nada, quando ele não tem ou não lhes dá nome).
    void LerProgramas();
    /// Diz ao Utilo que som está em uso, se mudou desde a última vez. Volta com o quanto a pergunta demorou, em ms.
    double Contar();
    void Programa(int qual);
    /// Os controles que a tela do Utilo mostra: muda um, e conta os que mudaram (aqui, na janela do plugin ou por um controle do teclado).
    void Ajustar(ParamID id, double v);
    void ContarValores();
    /// Os sons antigos (LABS) mostram o controle da reverberação, mas só obedecem ao ajuste guardado no estado. Trocá-lo leva uns 6 ms e cala o que
    /// está soando, então espera a mão parar e as teclas subirem (no máximo 0,6 s); "ja" não espera.
    void PorAjustes(bool ja);
    bool TemControles() const { return !controles.empty(); }
    /// "patches": os instrumentos do som, separados por "|".
    void OutroSom(const std::string& patches, const std::string& versao, const std::string& nome);

    void Mostrar(bool sim, bool porCima);
    bool Mostrando() const { return janela != nullptr; }
    bool TemJanela() const { return (bool)controle; }

    // ---- linha do áudio ----
    void Tocar(Troca& t);

    // ---- IComponentHandler, IComponentHandler2, IUnitHandler e IPlugFrame ----
    tresult PLUGIN_API queryInterface(const TUID iid, void** obj) override;
    uint32 PLUGIN_API addRef() override { return 1; }
    uint32 PLUGIN_API release() override { return 1; }
    tresult PLUGIN_API beginEdit(ParamID) override { return kResultOk; }
    tresult PLUGIN_API performEdit(ParamID id, ParamValue v) override { praOSom.Por(id, v); return kResultOk; }
    tresult PLUGIN_API endEdit(ParamID) override { return kResultOk; }
    tresult PLUGIN_API restartComponent(int32 o) override;
    tresult PLUGIN_API setDirty(TBool) override { PostMessageW(tela, WM_CONTAR, 0, 0); return kResultOk; }
    tresult PLUGIN_API requestOpenEditor(FIDString) override { return kNotImplemented; }
    tresult PLUGIN_API startGroupEdit() override { return kResultOk; }
    tresult PLUGIN_API finishGroupEdit() override { return kResultOk; }
    tresult PLUGIN_API notifyUnitSelection(UnitID) override { PostMessageW(tela, WM_CONTAR, 0, 0); return kResultOk; }
    tresult PLUGIN_API notifyProgramListChange(ProgramListID, int32) override { PostMessageW(tela, WM_PROGRAMAS, 0, 0); return kResultOk; }
    tresult PLUGIN_API resizeView(IPlugView* v, ViewRect* r) override;

private:
    HWND tela;
    Casa casa;
    Ref<IComponent> som;
    Ref<IAudioProcessor> processo;
    Ref<IEditController> controle;
    bool controleAParte = false, ligado = false;
    int taxa = 48000; int32 modo = kRealtime;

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

    // o que já foi contado ao Utilo
    ParamID programa = kNoParamId; int32 programas = 0, programaDito = -1;
    struct Controle { ParamID id; std::string titulo, unidade; int32 passos; double padrao, valor; std::string texto; std::string ajuste; double guardado = 0; };
    std::vector<Controle> controles;
    std::string TextoDe(ParamID id, double v);
    // os controles que moram no estado (Controle::ajuste): "guardado" é o que está lá, e "espera" o que ainda vai
    static const ParamID SoNoEstado = 0xFFFFFF00;
    bool pelosAjustes = false; std::map<std::string, double> espera; DWORD mexeu = 0, calma = 0;
    void Esperar(Controle& c, double v, DWORD quanto);
    void DizerValor(Controle& c, double v, const std::string& texto);
    void TrocarEstado(const std::vector<char>& novo);
    std::atomic<bool> pedalNoPlugin{false};
    bool contaOSom = false, perguntar = true; SomDoPlugin somDito;

    // a janela do próprio plugin
    HWND janela = nullptr;
    Ref<IPlugView> vista;
    static LRESULT CALLBACK Mensagens(HWND h, UINT m, WPARAM w, LPARAM l);
    void Caber(int w, int h);
};
