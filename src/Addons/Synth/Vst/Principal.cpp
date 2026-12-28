// Utilo.Synth.Vst.exe: abre um plugin VST3 fora do Utilo. Se o plugin travar ou cair, só este programa cai; o Utilo continua tocando.
//
//   --listar <arquivo.vst3>                              diz o que há dentro e sai
//   --tocar  <arquivo.vst3> <classe> <nome> <estado>     toca; as notas e o som passam pela memória dividida "Local\<nome>"
//
// Ordens pela entrada, uma por linha: "janela 0|1" (1: por cima das outras), "fechar", "guardar" e "sair". Entrada fechada: o Utilo se
// foi, e este programa vai junto.
// os do Windows primeiro: há nomes iguais (IConnectionPoint) nos dois lados
#include <windows.h>
#include <objbase.h>
#include <ole2.h>
#include <shellapi.h>
#include <shobjidl.h>
#include <xmmintrin.h>
#include "Plugin.h"

static const UINT WM_ORDEM = WM_APP + 10;
static HANDLE pede, pronto, fim;
static Troca* troca;
static Plugin* plugin;
static HWND ordens;             // janela sem tela que recebe as ordens: elas não se perdem com um menu ou aviso do plugin aberto
static std::wstring guardado;   // o arquivo com o estado do plugin

static DWORD WINAPI Audio(void*) {
    CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    // números minúsculos demais no fim de uma nota deixariam a conta dezenas de vezes mais lenta
    _MM_SET_FLUSH_ZERO_MODE(_MM_FLUSH_ZERO_ON); _mm_setcsr(_mm_getcsr() | 0x0040);
    if (auto avrt = LoadLibraryW(L"avrt.dll")) {
        typedef HANDLE(WINAPI * F)(LPCWSTR, LPDWORD);
        DWORD i = 0; auto f = (F)(void*)GetProcAddress(avrt, "AvSetMmThreadCharacteristicsW");
        if (!f || !f(L"Pro Audio", &i)) SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_TIME_CRITICAL);
    }
    HANDLE e[] = {fim, pede};
    while (WaitForMultipleObjects(2, e, FALSE, INFINITE) == WAIT_OBJECT_0 + 1) {
        int volta = troca->pedido;
        plugin->Tocar(*troca);
        troca->resposta = volta; MemoryBarrier();
        SetEvent(pronto);
    }
    CoUninitialize();
    return 0;
}

/// As ordens do Utilo, linha por linha, passadas à linha da tela.
static DWORD WINAPI Ordens(void*) {
    HANDLE h = GetStdHandle(STD_INPUT_HANDLE); std::string s; char b[256]; DWORD n;
    while (ReadFile(h, b, sizeof b, &n, nullptr) && n > 0)
        for (DWORD i = 0; i < n; i++) {
            if (b[i] != '\n') { if (b[i] != '\r') s += b[i]; continue; }
            WPARAM o = s == "janela 0" ? 1 : s == "janela 1" ? 2 : s == "fechar" ? 3 : s == "guardar" ? 4 : s == "sair" ? 5 : 0;
            if (o) PostMessageW(ordens, WM_ORDEM, o, 0);
            s.clear();
        }
    PostMessageW(ordens, WM_ORDEM, 5, 0);
    // o plugin que não deixa sair não fica preso na memória
    Sleep(6000); TerminateProcess(GetCurrentProcess(), 3);
    return 0;
}

static std::vector<char> Ler(const wchar_t* arquivo) {
    std::vector<char> r;
    HANDLE h = CreateFileW(arquivo, GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
    if (h == INVALID_HANDLE_VALUE) return r;
    LARGE_INTEGER t; DWORD n = 0;
    if (GetFileSizeEx(h, &t) && t.QuadPart < 256 << 20) { r.resize((size_t)t.QuadPart); if (!ReadFile(h, r.data(), (DWORD)r.size(), &n, nullptr) || n != r.size()) r.clear(); }
    CloseHandle(h);
    return r;
}

static void Gravar(const std::wstring& arquivo, const std::vector<char>& d) {
    if (d.empty()) return;
    auto novo = arquivo + L".tmp";
    HANDLE h = CreateFileW(novo.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, 0, nullptr);
    if (h == INVALID_HANDLE_VALUE) return;
    DWORD n = 0; bool foi = WriteFile(h, d.data(), (DWORD)d.size(), &n, nullptr) && n == d.size() && FlushFileBuffers(h);
    CloseHandle(h);
    if (foi) MoveFileExW(novo.c_str(), arquivo.c_str(), MOVEFILE_REPLACE_EXISTING); else DeleteFileW(novo.c_str());
}

static int Listar(const wchar_t* caminho) {
    Modulo m; auto erro = m.Abrir(caminho);
    if (!erro.empty()) { Dizer("erro\t" + erro); return 1; }
    for (auto& c : m.Classes()) {
        for (auto s : {&c.nome, &c.marca, &c.tipos, &c.versao}) for (auto& x : *s) if (x == '\t') x = ' ';
        Dizer("classe\t" + Hex(c.cid) + "\t" + c.nome + "\t" + c.marca + "\t" + c.tipos + "\t" + c.versao);
    }
    Dizer("fim");
    // alguns plugins travam ao sair da memória, e o que interessa já foi dito
    TerminateProcess(GetCurrentProcess(), 0);
    return 0;
}

static bool aberto;             // o plugin já responde

static LRESULT CALLBACK Receber(HWND h, UINT m, WPARAM w, LPARAM l) {
    if (m == WM_ORDEM && w == 5) { if (aberto) PostQuitMessage(0); else TerminateProcess(GetCurrentProcess(), 0); return 0; }
    if (!aberto) return DefWindowProcW(h, m, w, l);
    switch (m) {
        case Plugin::WM_REFAZER: plugin->Refazer(); return 0;
        case Plugin::WM_MAPA: plugin->LerMapa(); return 0;
        case WM_TIMER: if (plugin->Mostrando()) plugin->AcertarTela(); else KillTimer(h, 1); return 0;
        case WM_ORDEM:
            if (w == 1 || w == 2) plugin->Mostrar(true, w == 2);
            else if (w == 3) plugin->Mostrar(false, false);
            else if (w == 4) { Gravar(guardado, plugin->Guardar()); Dizer("guardado"); }
            // o relógio dos controles só existe com a janela aberta
            if (plugin->Mostrando()) SetTimer(h, 1, 33, nullptr);
            return 0;
    }
    return DefWindowProcW(h, m, w, l);
}

static int Tocar(const wchar_t* caminho, const wchar_t* classe, const std::wstring& nome, const wchar_t* estado) {
    TUID cid; if (!DeHex(classe, cid)) { Dizer("erro\tclasse inválida"); return 2; }
    HANDLE mapa = OpenFileMappingW(FILE_MAP_ALL_ACCESS, FALSE, (L"Local\\" + nome).c_str());
    troca = mapa ? (Troca*)MapViewOfFile(mapa, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(Troca)) : nullptr;
    pede = OpenEventW(EVENT_ALL_ACCESS, FALSE, (L"Local\\" + nome + L".pede").c_str());
    pronto = OpenEventW(EVENT_ALL_ACCESS, FALSE, (L"Local\\" + nome + L".pronto").c_str());
    fim = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (!troca || troca->versao != Troca::VersaoAtual || !pede || !pronto) { Dizer("erro\to Utilo não respondeu"); return 2; }

    guardado = estado;
    WNDCLASSEXW c = {}; c.cbSize = sizeof c; c.lpfnWndProc = Receber; c.hInstance = GetModuleHandleW(nullptr); c.lpszClassName = L"UtiloSynthOrdens"; RegisterClassExW(&c);
    ordens = CreateWindowExW(0, c.lpszClassName, L"", 0, 0, 0, 0, 0, HWND_MESSAGE, nullptr, c.hInstance, nullptr);
    CloseHandle(CreateThread(nullptr, 0, Ordens, nullptr, 0, nullptr));

    Modulo mod; auto erro = mod.Abrir(caminho);
    if (!erro.empty()) { Dizer("erro\t" + erro); return 1; }
    Plugin p(ordens); plugin = &p;
    erro = p.Abrir(mod, cid, troca->taxa);
    if (!erro.empty()) { Dizer("erro\t" + erro); TerminateProcess(GetCurrentProcess(), 1); }
    p.Devolver(Ler(estado)); aberto = true;
    HANDLE audio = CreateThread(nullptr, 0, Audio, nullptr, 0, nullptr);
    Dizer(p.TemJanela() ? "pronto\t1" : "pronto\t0");

    MSG m;
    while (GetMessageW(&m, nullptr, 0, 0) > 0) { TranslateMessage(&m); DispatchMessageW(&m); }
    Gravar(estado, p.Guardar());
    Dizer("guardado");
    SetEvent(fim); WaitForSingleObject(audio, 1000);
    p.Fechar();
    Dizer("fim");
    TerminateProcess(GetCurrentProcess(), 0);
    return 0;
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int) {
    // falha dentro de um plugin não abre a caixa de erro do Windows: o Utilo é que avisa
    SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX | SEM_NOOPENFILEERRORBOX);
    typedef BOOL(WINAPI * Dpi)(HANDLE);
    if (auto f = (Dpi)(void*)GetProcAddress(GetModuleHandleW(L"user32.dll"), "SetProcessDpiAwarenessContext")) f((HANDLE)-4 /*PER_MONITOR_AWARE_V2*/);
    SetCurrentProcessExplicitAppUserModelID(L"Utilo.Synth");
    OleInitialize(nullptr);
    int n = 0; auto a = CommandLineToArgvW(GetCommandLineW(), &n);
    if (n == 3 && !wcscmp(a[1], L"--listar")) return Listar(a[2]);
    if (n == 6 && !wcscmp(a[1], L"--tocar")) return Tocar(a[2], a[3], a[4], a[5]);
    return 2;
}
