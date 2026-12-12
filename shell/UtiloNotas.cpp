// UtiloNotas.dll: carregada pelo Explorador para mostrar as notas do Utilo.
//  - quadradinho de nota no canto do ícone de quem tem nota (IShellIconOverlayIdentifier)
//  - a nota no começo da dica que aparece ao passar o mouse (IQueryInfo)
// Registrada pelo instalador (HKLM). Só faz algo quando o complemento Notas está ligado.
#define _WIN32_WINNT 0x0A00
#include <windows.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <propsys.h>
#include <propkey.h>
#include <propvarutil.h>
#include <string>
#include <vector>
#include "NoteCommon.h"

// {8619B7CA-5F3D-4B42-9BD2-6564EC540FA5}
static const CLSID CLSID_NotaOverlay = {0x8619b7ca, 0x5f3d, 0x4b42, {0x9b, 0xd2, 0x65, 0x64, 0xec, 0x54, 0x0f, 0xa5}};
// {F957CC66-1A09-4BA3-BEC6-DC2423FEC2B6} selo azul
static const CLSID CLSID_NotaOverlay_azul = {0xf957cc66, 0x1a09, 0x4ba3, {0xbe, 0xc6, 0xdc, 0x24, 0x23, 0xfe, 0xc2, 0xb6}};
// {59335119-D349-4BD5-9214-51C4D6120E42} selo verde
static const CLSID CLSID_NotaOverlay_verde = {0x59335119, 0xd349, 0x4bd5, {0x92, 0x14, 0x51, 0xc4, 0xd6, 0x12, 0x0e, 0x42}};
// {5726E06A-9DE9-4E2F-BE29-821D91C70AFC} selo vermelho
static const CLSID CLSID_NotaOverlay_vermelho = {0x5726e06a, 0x9de9, 0x4e2f, {0xbe, 0x29, 0x82, 0x1d, 0x91, 0xc7, 0x0a, 0xfc}};
// {FC77CB5B-F823-4296-94FC-7CE0D5FF36D7} selo roxo
static const CLSID CLSID_NotaOverlay_roxo = {0xfc77cb5b, 0xf823, 0x4296, {0x94, 0xfc, 0x7c, 0xe0, 0xd5, 0xff, 0x36, 0xd7}};
// {48B07F02-68C8-4479-A016-D3BBD5A8059A}
static const CLSID CLSID_NotaInfoTip = {0x48b07f02, 0x68c8, 0x4479, {0xa0, 0x16, 0xd3, 0xbb, 0xd5, 0xa8, 0x05, 0x9a}};

static HMODULE g_module = nullptr;
static LONG g_objects = 0;
static LONG g_locks = 0;

static std::wstring ModuleDir()
{
    wchar_t buf[MAX_PATH * 2];
    DWORD n = GetModuleFileNameW(g_module, buf, ARRAYSIZE(buf));
    std::wstring p(buf, n);
    size_t s = p.find_last_of(L'\\');
    return s == std::wstring::npos ? p : p.substr(0, s);
}

// discos locais e pendrives; rede e CD ficam de fora (lentos)
static bool FastDrive(const wchar_t* path)
{
    if (!IsLocalPath(path)) return false;
    static UINT types[26] = {};
    static ULONGLONG checked[26] = {};
    wchar_t c = path[0];
    if (c >= L'a' && c <= L'z') c = (wchar_t)(c - 32);
    if (c < L'A' || c > L'Z') return false;
    int i = c - L'A';
    ULONGLONG now = GetTickCount64();
    if (checked[i] == 0 || now - checked[i] > 30000)
    {
        wchar_t root[4] = {c, L':', L'\\', 0};
        types[i] = GetDriveTypeW(root);
        checked[i] = now;
    }
    return types[i] == DRIVE_FIXED || types[i] == DRIVE_REMOVABLE;
}

// ---------------- quadradinho no ícone ----------------

// cor da nota: a 1ª linha do fluxo (amarelo, azul, verde, vermelho, roxo)
static const wchar_t* kColors[] = {L"amarelo", L"azul", L"verde", L"vermelho", L"roxo"};

static int NoteColorIndex(const wchar_t* path)
{
    std::wstring s(path);
    if (s.size() > 3 && s.back() == L'\\') s.pop_back();
    s += kNoteStream;
    HANDLE h = CreateFileW(s.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, nullptr);
    if (h == INVALID_HANDLE_VALUE) return -1;
    char buf[32] = {};
    DWORD got = 0;
    ReadFile(h, buf, sizeof(buf) - 1, &got, nullptr);
    CloseHandle(h);
    std::string first(buf, got);
    if (first.size() >= 3 && (unsigned char)first[0] == 0xEF) first.erase(0, 3);
    size_t nl = first.find_first_of("\r\n");
    if (nl != std::string::npos) first.resize(nl);
    for (int i = 0; i < 5; i++) if (Utf8ToWide(first) == kColors[i]) return i;
    return 0; // cor desconhecida: amarelo
}

// Um selo por cor (o Windows só deixa um ícone por identificador). Cada um responde só pelas notas da sua cor.
class Overlay : public IShellIconOverlayIdentifier
{
    LONG _ref = 1;
    int _color;
public:
    explicit Overlay(int color) : _color(color) { InterlockedIncrement(&g_objects); }
    virtual ~Overlay() { InterlockedDecrement(&g_objects); }

    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == IID_IShellIconOverlayIdentifier) { *ppv = static_cast<IShellIconOverlayIdentifier*>(this); AddRef(); return S_OK; }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    IFACEMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&_ref); }
    IFACEMETHODIMP_(ULONG) Release() override { LONG r = InterlockedDecrement(&_ref); if (r == 0) delete this; return r; }

    IFACEMETHODIMP IsMemberOf(LPCWSTR path, DWORD) override
    {
        if (!NotesEnabled() || !FastDrive(path)) return S_FALSE;
        if (!HasNote(path)) return S_FALSE;
        return NoteColorIndex(path) == _color ? S_OK : S_FALSE;
    }
    IFACEMETHODIMP GetOverlayInfo(LPWSTR iconFile, int cch, int* index, DWORD* flags) override
    {
        std::wstring f = ModuleDir() + L"\\nota-overlay-" + kColors[_color] + L".ico";
        if (GetFileAttributesW(f.c_str()) == INVALID_FILE_ATTRIBUTES) f = ModuleDir() + L"\\nota-overlay.ico";
        if ((int)f.size() + 1 > cch) return E_FAIL;
        wcscpy_s(iconFile, cch, f.c_str());
        *index = 0;
        *flags = ISIOI_ICONFILE | ISIOI_ICONINDEX;
        return S_OK;
    }
    IFACEMETHODIMP GetPriority(int* priority) override { *priority = 0; return S_OK; }
};

template <int N> class OverlayOf : public Overlay { public: OverlayOf() : Overlay(N) {} };

// ---------------- dica ao passar o mouse ----------------

static std::wstring FormatProps(IPropertyStore* store, const wchar_t* list)
{
    std::wstring out;
    IPropertyDescriptionList* pdl = nullptr;
    if (FAILED(PSGetPropertyDescriptionListFromString(list, IID_PPV_ARGS(&pdl)))) return out;
    UINT n = 0;
    pdl->GetCount(&n);
    for (UINT i = 0; i < n; i++)
    {
        IPropertyDescription* pd = nullptr;
        if (FAILED(pdl->GetAt(i, IID_PPV_ARGS(&pd)))) continue;
        PROPERTYKEY key;
        if (SUCCEEDED(pd->GetPropertyKey(&key)))
        {
            PROPVARIANT pv;
            PropVariantInit(&pv);
            if (SUCCEEDED(store->GetValue(key, &pv)) && pv.vt != VT_EMPTY)
            {
                PWSTR label = nullptr, value = nullptr;
                if (SUCCEEDED(pd->GetDisplayName(&label)) && SUCCEEDED(pd->FormatForDisplay(pv, PDFF_DEFAULT, &value)) && value && *value)
                {
                    if (!out.empty()) out += L"\r\n";
                    out += label;
                    out += L": ";
                    out += value;
                }
                if (label) CoTaskMemFree(label);
                if (value) CoTaskMemFree(value);
            }
            PropVariantClear(&pv);
        }
        pd->Release();
    }
    pdl->Release();
    return out;
}

// pastas: alguns nomes do que tem dentro, como a dica normal do Windows
static std::wstring FolderSummary(const std::wstring& dir)
{
    std::wstring folders, files;
    int nf = 0, nd = 0;
    WIN32_FIND_DATAW fd;
    std::wstring pat = dir;
    if (!pat.empty() && pat.back() != L'\\') pat += L'\\';
    pat += L'*';
    HANDLE h = FindFirstFileExW(pat.c_str(), FindExInfoBasic, &fd, FindExSearchNameMatch, nullptr, FIND_FIRST_EX_LARGE_FETCH);
    if (h == INVALID_HANDLE_VALUE) return L"";
    int seen = 0;
    do
    {
        if (++seen > 200) break;
        if (fd.cFileName[0] == L'.' && (fd.cFileName[1] == 0 || (fd.cFileName[1] == L'.' && fd.cFileName[2] == 0))) continue;
        if (fd.dwFileAttributes & (FILE_ATTRIBUTE_HIDDEN | FILE_ATTRIBUTE_SYSTEM)) continue;
        bool isDir = (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0;
        std::wstring& target = isDir ? folders : files;
        int& count = isDir ? nd : nf;
        if (count < 4 && target.size() < 60) { if (!target.empty()) target += L", "; target += fd.cFileName; }
        else if (count == 4 || target.size() >= 60) { if (target.find(L"...") == std::wstring::npos) target += L", ..."; }
        count++;
    } while (FindNextFileW(h, &fd));
    FindClose(h);
    std::wstring out;
    if (!folders.empty()) out += L"Pastas: " + folders;
    if (!files.empty()) { if (!out.empty()) out += L"\r\n"; out += L"Arquivos: " + files; }
    if (out.empty()) out = L"Pasta vazia";
    return out;
}

static std::wstring DefaultTip(const std::wstring& path)
{
    std::wstring out;
    DWORD attr = GetFileAttributesW(path.c_str());
    bool dir = attr != INVALID_FILE_ATTRIBUTES && (attr & FILE_ATTRIBUTE_DIRECTORY);
    IPropertyStore* store = nullptr;
    if (SUCCEEDED(SHGetPropertyStoreFromParsingName(path.c_str(), nullptr, GPS_BESTEFFORT, IID_PPV_ARGS(&store))))
    {
        if (dir) out = FormatProps(store, L"prop:System.DateCreated");
        else
        {
            // a mesma lista que o Windows usa para esse tipo de arquivo
            wchar_t list[512] = L"";
            DWORD cch = ARRAYSIZE(list);
            const wchar_t* ext = PathFindExtensionW(path.c_str());
            bool ok = ext && *ext && SUCCEEDED(AssocQueryStringW(ASSOCF_INIT_IGNOREUNKNOWN, ASSOCSTR_INFOTIP, ext, nullptr, list, &cch)) && list[0];
            out = FormatProps(store, ok ? list : L"prop:System.ItemTypeText;System.Size;System.DateModified");
            if (out.empty() && ok) out = FormatProps(store, L"prop:System.ItemTypeText;System.Size;System.DateModified");
        }
        store->Release();
    }
    if (dir)
    {
        std::wstring s = FolderSummary(path);
        if (!s.empty()) { if (!out.empty()) out += L"\r\n"; out += s; }
    }
    return out;
}

static bool SendToCard(const std::wstring& path);

class InfoTip : public IQueryInfo, public IPersistFile
{
    LONG _ref = 1;
    std::wstring _path;
public:
    InfoTip() { InterlockedIncrement(&g_objects); }
    virtual ~InfoTip() { InterlockedDecrement(&g_objects); }

    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == IID_IQueryInfo) { *ppv = static_cast<IQueryInfo*>(this); AddRef(); return S_OK; }
        if (riid == IID_IPersistFile || riid == IID_IPersist) { *ppv = static_cast<IPersistFile*>(this); AddRef(); return S_OK; }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    IFACEMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&_ref); }
    IFACEMETHODIMP_(ULONG) Release() override { LONG r = InterlockedDecrement(&_ref); if (r == 0) delete this; return r; }

    // IPersistFile
    IFACEMETHODIMP GetClassID(CLSID* id) override { *id = CLSID_NotaInfoTip; return S_OK; }
    IFACEMETHODIMP IsDirty() override { return S_FALSE; }
    IFACEMETHODIMP Load(LPCOLESTR file, DWORD) override { _path = file ? file : L""; return S_OK; }
    IFACEMETHODIMP Save(LPCOLESTR, BOOL) override { return E_NOTIMPL; }
    IFACEMETHODIMP SaveCompleted(LPCOLESTR) override { return E_NOTIMPL; }
    IFACEMETHODIMP GetCurFile(LPOLESTR* f) override { *f = nullptr; return E_NOTIMPL; }

    // IQueryInfo
    IFACEMETHODIMP GetInfoTip(DWORD, PWSTR* tip) override
    {
        *tip = nullptr;
        if (_path.empty()) return E_FAIL;
        // o cartão do Utilo aparece no lugar da dica do Windows
        if (CardEnabled() && SendToCard(_path)) return E_FAIL;
        std::wstring note;
        if (NotesEnabled() && FastDrive(_path.c_str())) note = ReadNoteText(_path.c_str());
        std::wstring base = DefaultTip(_path);
        std::wstring all = note.empty() ? base : (base.empty() ? note : note + L"\r\n\r\n" + base);
        if (all.empty()) return E_FAIL;
        return SHStrDupW(all.c_str(), tip);
    }
    IFACEMETHODIMP GetInfoFlags(DWORD* flags) override { *flags = 0; return S_OK; }
};

// cartão único ligado: passa o caminho sob o mouse para o Utilo (sem travar o Explorador)
static bool SendToCard(const std::wstring& path)
{
    static const wchar_t* pipe = L"\\\\.\\pipe\\Utilo.Cartao.7A2D";
    HANDLE h = CreateFileW(pipe, GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);
    if (h == INVALID_HANDLE_VALUE)
    {
        if (GetLastError() != ERROR_PIPE_BUSY || !WaitNamedPipeW(pipe, 150)) return false;
        h = CreateFileW(pipe, GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);
        if (h == INVALID_HANDLE_VALUE) return false;
    }
    std::string data = WideToUtf8(path);
    DWORD w = 0;
    BOOL ok = WriteFile(h, data.data(), (DWORD)data.size(), &w, nullptr);
    CloseHandle(h);
    return ok && w == data.size();
}

// ---------------- COM ----------------

template <class T>
class Factory : public IClassFactory
{
    LONG _ref = 1;
public:
    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == IID_IClassFactory) { *ppv = static_cast<IClassFactory*>(this); AddRef(); return S_OK; }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    IFACEMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&_ref); }
    IFACEMETHODIMP_(ULONG) Release() override { LONG r = InterlockedDecrement(&_ref); if (r == 0) delete this; return r; }
    IFACEMETHODIMP CreateInstance(IUnknown* outer, REFIID riid, void** ppv) override
    {
        if (outer) return CLASS_E_NOAGGREGATION;
        auto* c = new (std::nothrow) T();
        if (!c) return E_OUTOFMEMORY;
        HRESULT hr = c->QueryInterface(riid, ppv);
        c->Release();
        return hr;
    }
    IFACEMETHODIMP LockServer(BOOL lock) override { if (lock) InterlockedIncrement(&g_locks); else InterlockedDecrement(&g_locks); return S_OK; }
};

extern "C" BOOL WINAPI DllMain(HINSTANCE h, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH) { g_module = h; DisableThreadLibraryCalls(h); }
    return TRUE;
}

extern "C" HRESULT __stdcall DllGetClassObject(REFCLSID clsid, REFIID riid, void** ppv)
{
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    IClassFactory* f = nullptr;
    if (clsid == CLSID_NotaOverlay) f = new (std::nothrow) Factory<OverlayOf<0>>();
    else if (clsid == CLSID_NotaOverlay_azul) f = new (std::nothrow) Factory<OverlayOf<1>>();
    else if (clsid == CLSID_NotaOverlay_verde) f = new (std::nothrow) Factory<OverlayOf<2>>();
    else if (clsid == CLSID_NotaOverlay_vermelho) f = new (std::nothrow) Factory<OverlayOf<3>>();
    else if (clsid == CLSID_NotaOverlay_roxo) f = new (std::nothrow) Factory<OverlayOf<4>>();
    else if (clsid == CLSID_NotaInfoTip) f = new (std::nothrow) Factory<InfoTip>();
    else return CLASS_E_CLASSNOTAVAILABLE;
    if (!f) return E_OUTOFMEMORY;
    HRESULT hr = f->QueryInterface(riid, ppv);
    f->Release();
    return hr;
}

extern "C" HRESULT __stdcall DllCanUnloadNow()
{
    return (g_objects == 0 && g_locks == 0) ? S_OK : S_FALSE;
}
