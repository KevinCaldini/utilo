#include "Modulo.h"

std::string Utf8(const wchar_t* s, int n) {
    int k = WideCharToMultiByte(CP_UTF8, 0, s, n, nullptr, 0, nullptr, nullptr);
    std::string r(k > 0 ? k : 0, 0);
    if (k > 0) WideCharToMultiByte(CP_UTF8, 0, s, n, &r[0], k, nullptr, nullptr);
    if (n < 0 && !r.empty()) r.pop_back();
    return r;
}

std::string Hex(const TUID id) {
    static const char* d = "0123456789ABCDEF";
    std::string r;
    for (int i = 0; i < 16; i++) { r += d[(uint8)id[i] >> 4]; r += d[(uint8)id[i] & 15]; }
    return r;
}

bool DeHex(const std::wstring& s, TUID id) {
    if (s.size() != 32) return false;
    auto v = [](wchar_t c) { return c >= '0' && c <= '9' ? c - '0' : c >= 'A' && c <= 'F' ? c - 'A' + 10 : c >= 'a' && c <= 'f' ? c - 'a' + 10 : -1; };
    for (int i = 0; i < 16; i++) {
        int a = v(s[i * 2]), b = v(s[i * 2 + 1]);
        if (a < 0 || b < 0) return false;
        id[i] = (int8)(a << 4 | b);
    }
    return true;
}

/// Um .vst3 pode ser um arquivo só ou uma pasta com o arquivo dentro.
static std::wstring ArquivoDe(const std::wstring& caminho) {
    DWORD a = GetFileAttributesW(caminho.c_str());
    if (a == INVALID_FILE_ATTRIBUTES || !(a & FILE_ATTRIBUTE_DIRECTORY)) return caminho;
    size_t b = caminho.find_last_of(L"\\/");
    return caminho + L"\\Contents\\x86_64-win\\" + (b == std::wstring::npos ? caminho : caminho.substr(b + 1));
}

std::string Modulo::Abrir(const std::wstring& caminho) {
    auto arquivo = ArquivoDe(caminho);
    h = LoadLibraryExW(arquivo.c_str(), nullptr, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (!h) return "o Windows não abriu o arquivo (" + std::to_string(GetLastError()) + ")";
    typedef bool(PLUGIN_API * Init)();
    if (auto init = (Init)(void*)GetProcAddress(h, "InitDll")) if (!init()) return "o plugin recusou a abertura";
    auto pega = (GetFactoryProc)(void*)GetProcAddress(h, "GetPluginFactory");
    if (!pega) return "não é um plugin VST3";
    fabrica = Ref<IPluginFactory>(pega());
    return fabrica ? "" : "o plugin não respondeu";
}

Modulo::~Modulo() {
    fabrica.Soltar();
    if (!h) return;
    typedef bool(PLUGIN_API * Sair)();
    if (auto sair = (Sair)(void*)GetProcAddress(h, "ExitDll")) sair();
    FreeLibrary(h);
}

std::vector<Classe> Modulo::Classes() const {
    std::vector<Classe> r;
    PFactoryInfo f; memset((void*)&f, 0, sizeof f); fabrica->getFactoryInfo(&f);
    auto f2 = fabrica.Como<IPluginFactory2>(IPluginFactory2_iid);
    for (int32 i = 0, n = fabrica->countClasses(); i < n; i++) {
        Classe c; memset(c.cid, 0, sizeof(TUID));
        PClassInfo2 b;
        if (f2 && f2->getClassInfo2(i, &b) == kResultOk) {
            if (strcmp(b.category, kVstAudioEffectClass)) continue;
            memcpy(c.cid, b.cid, sizeof(TUID)); c.nome = b.name; c.marca = b.vendor; c.tipos = b.subCategories; c.versao = b.version;
        } else {
            PClassInfo a;
            if (fabrica->getClassInfo(i, &a) != kResultOk || strcmp(a.category, kVstAudioEffectClass)) continue;
            memcpy(c.cid, a.cid, sizeof(TUID)); c.nome = a.name;
        }
        if (c.marca.empty()) c.marca = f.vendor;
        r.push_back(c);
    }
    return r;
}

/// Uma linha para o Utilo. Tabulações e quebras dentro de um nome virariam outra coluna.
void Dizer(const std::string& linha) {
    static SRWLOCK trava = SRWLOCK_INIT;
    std::string s = linha; for (auto& c : s) if (c == '\n' || c == '\r') c = ' ';
    s += '\n';
    AcquireSRWLockExclusive(&trava);
    DWORD n; WriteFile(GetStdHandle(STD_OUTPUT_HANDLE), s.data(), (DWORD)s.size(), &n, nullptr);
    ReleaseSRWLockExclusive(&trava);
}
