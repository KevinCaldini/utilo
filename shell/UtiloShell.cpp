// UtiloShell.dll: itens "Quem está usando?" e "Adicionar nota" no menu de clique direito novo do Windows 11.
// É registrado pelo pacote de identidade (AppxManifest.xml) e só passa os itens escolhidos para o Utilo.
#define _WIN32_WINNT 0x0A00
#include <windows.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <string>
#include <vector>
#include <algorithm>
#include "NoteCommon.h"

// {9FE3A781-A4A3-402E-8C2D-19DFE829D426}
static const CLSID CLSID_UtiloCommand = {0x9fe3a781, 0xa4a3, 0x402e, {0x8c, 0x2d, 0x19, 0xdf, 0xe8, 0x29, 0xd4, 0x26}};

// {5DF7C0DE-285B-46F7-B78D-54FA86F3F799}
static const CLSID CLSID_UtiloNota = {0x5df7c0de, 0x285b, 0x46f7, {0xb7, 0x8d, 0x54, 0xfa, 0x86, 0xf3, 0xf7, 0x99}};

// {9A1B3559-B17E-4603-9798-DF627C275A61}: o item "Utilo" que abre o submenu. Antes o próprio Windows montava esse grupo
// (dois verbos do mesmo pacote) e desenhava o ícone a partir dos PNGs do pacote, reduzidos por ele: ficava serrilhado e com
// franjas coloridas. Agora o item é nosso e usa o mesmo ícone do Utilo.exe (todos os tamanhos, 32 bits) do "Quem está usando?".
static const CLSID CLSID_UtiloRaiz = {0x9a1b3559, 0xb17e, 0x4603, {0x97, 0x98, 0xdf, 0x62, 0x7c, 0x27, 0x5a, 0x61}};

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

static std::wstring ExePath() { return ModuleDir() + L"\\Utilo.exe"; }

static std::wstring Quote(const std::wstring& s)
{
    std::wstring q = L"\"" + s;
    if (!s.empty() && s.back() == L'\\') q += L"\\";
    return q + L"\"";
}

class UtiloCommand : public IExplorerCommand
{
    LONG _ref = 1;
public:
    UtiloCommand() { InterlockedIncrement(&g_objects); }
    virtual ~UtiloCommand() { InterlockedDecrement(&g_objects); }

    // IUnknown
    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == __uuidof(IExplorerCommand)) { *ppv = static_cast<IExplorerCommand*>(this); AddRef(); return S_OK; }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    IFACEMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&_ref); }
    IFACEMETHODIMP_(ULONG) Release() override { LONG r = InterlockedDecrement(&_ref); if (r == 0) delete this; return r; }

    // IExplorerCommand
    IFACEMETHODIMP GetTitle(IShellItemArray*, LPWSTR* name) override { return SHStrDupW(L"Quem está usando?", name); }
    IFACEMETHODIMP GetIcon(IShellItemArray*, LPWSTR* icon) override { return SHStrDupW((ExePath() + L",0").c_str(), icon); }
    IFACEMETHODIMP GetToolTip(IShellItemArray*, LPWSTR* tip) override { *tip = nullptr; return E_NOTIMPL; }
    IFACEMETHODIMP GetCanonicalName(GUID* guid) override { *guid = CLSID_UtiloCommand; return S_OK; }
    IFACEMETHODIMP GetState(IShellItemArray*, BOOL, EXPCMDSTATE* state) override { *state = ECS_ENABLED; return S_OK; }
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override { *flags = ECF_DEFAULT; return S_OK; }
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** e) override { *e = nullptr; return E_NOTIMPL; }

    IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override
    {
        if (!items) return S_OK;
        DWORD count = 0;
        if (FAILED(items->GetCount(&count))) return S_OK;
        std::vector<std::wstring> paths;
        for (DWORD i = 0; i < count; i++)
        {
            IShellItem* it = nullptr;
            if (FAILED(items->GetItemAt(i, &it))) continue;
            LPWSTR p = nullptr;
            if (SUCCEEDED(it->GetDisplayName(SIGDN_FILESYSPATH, &p)) && p) { paths.emplace_back(p); CoTaskMemFree(p); }
            it->Release();
        }
        if (paths.empty()) return S_OK;

        std::wstring exe = ExePath();
        std::wstring cmd = Quote(exe);
        size_t total = cmd.size();
        for (auto& p : paths) total += p.size() + 4;

        if (total < 30000)
        {
            for (auto& p : paths) cmd += L" " + Quote(p);
        }
        else
        {
            // muitos itens: passa a lista num arquivo temporário (UTF-16)
            wchar_t tmpDir[MAX_PATH], tmp[MAX_PATH];
            GetTempPathW(MAX_PATH, tmpDir);
            GetTempFileNameW(tmpDir, L"lvr", 0, tmp);
            HANDLE f = CreateFileW(tmp, GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
            if (f != INVALID_HANDLE_VALUE)
            {
                DWORD w;
                WORD bom = 0xFEFF;
                WriteFile(f, &bom, 2, &w, nullptr);
                for (auto& p : paths)
                {
                    std::wstring line = p + L"\r\n";
                    WriteFile(f, line.c_str(), (DWORD)(line.size() * sizeof(wchar_t)), &w, nullptr);
                }
                CloseHandle(f);
            }
            cmd += L" --list " + Quote(tmp);
        }

        STARTUPINFOW si = {sizeof(si)};
        PROCESS_INFORMATION pi = {};
        std::vector<wchar_t> buf(cmd.begin(), cmd.end());
        buf.push_back(0);
        if (CreateProcessW(exe.c_str(), buf.data(), nullptr, nullptr, FALSE, 0, nullptr, ModuleDir().c_str(), &si, &pi))
        {
            AllowSetForegroundWindow(pi.dwProcessId);
            CloseHandle(pi.hThread);
            CloseHandle(pi.hProcess);
        }
        return S_OK;
    }
};

// ---------------- Adicionar nota / Editar nota ----------------

static std::wstring SinglePath(IShellItemArray* items)
{
    if (!items) return L"";
    DWORD count = 0;
    if (FAILED(items->GetCount(&count)) || count != 1) return L"";
    IShellItem* it = nullptr;
    if (FAILED(items->GetItemAt(0, &it))) return L"";
    std::wstring r;
    LPWSTR p = nullptr;
    if (SUCCEEDED(it->GetDisplayName(SIGDN_FILESYSPATH, &p)) && p) { r = p; CoTaskMemFree(p); }
    it->Release();
    return r;
}

static bool SendToNotes(const std::wstring& path)
{
    HANDLE h = CreateFileW(kNotePipe, GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);
    if (h == INVALID_HANDLE_VALUE)
    {
        if (GetLastError() != ERROR_PIPE_BUSY || !WaitNamedPipeW(kNotePipe, 2000)) return false;
        h = CreateFileW(kNotePipe, GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);
        if (h == INVALID_HANDLE_VALUE) return false;
    }
    ULONG pid = 0;
    if (GetNamedPipeServerProcessId(h, &pid) && pid) AllowSetForegroundWindow(pid);
    std::string data = WideToUtf8(path);
    DWORD w = 0;
    WriteFile(h, data.data(), (DWORD)data.size(), &w, nullptr);
    CloseHandle(h);
    return true;
}

static DWORD WINAPI SendNoteThread(LPVOID param)
{
    std::wstring* path = static_cast<std::wstring*>(param);
    if (!SendToNotes(*path))
    {
        // o Utilo não está aberto: abre na bandeja e espera o complemento ficar pronto
        std::wstring exe = ExePath();
        std::wstring cmd = Quote(exe) + L" --tray";
        STARTUPINFOW si = {sizeof(si)};
        PROCESS_INFORMATION pi = {};
        std::vector<wchar_t> buf(cmd.begin(), cmd.end());
        buf.push_back(0);
        if (CreateProcessW(exe.c_str(), buf.data(), nullptr, nullptr, FALSE, 0, nullptr, ModuleDir().c_str(), &si, &pi))
        {
            AllowSetForegroundWindow(pi.dwProcessId);
            CloseHandle(pi.hThread);
            CloseHandle(pi.hProcess);
        }
        for (int i = 0; i < 60; i++)
        {
            Sleep(250);
            if (SendToNotes(*path)) break;
        }
    }
    delete path;
    InterlockedDecrement(&g_objects);
    return 0;
}

class NoteCommand : public IExplorerCommand
{
    LONG _ref = 1;
public:
    NoteCommand() { InterlockedIncrement(&g_objects); }
    virtual ~NoteCommand() { InterlockedDecrement(&g_objects); }

    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == __uuidof(IExplorerCommand)) { *ppv = static_cast<IExplorerCommand*>(this); AddRef(); return S_OK; }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    IFACEMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&_ref); }
    IFACEMETHODIMP_(ULONG) Release() override { LONG r = InterlockedDecrement(&_ref); if (r == 0) delete this; return r; }

    IFACEMETHODIMP GetTitle(IShellItemArray* items, LPWSTR* name) override
    {
        std::wstring p = SinglePath(items);
        return SHStrDupW(!p.empty() && HasNote(p.c_str()) ? L"Editar nota" : L"Adicionar nota", name);
    }
    IFACEMETHODIMP GetIcon(IShellItemArray*, LPWSTR* icon) override { return SHStrDupW((ModuleDir() + L"\\nota.ico").c_str(), icon); }
    IFACEMETHODIMP GetToolTip(IShellItemArray*, LPWSTR* tip) override { *tip = nullptr; return E_NOTIMPL; }
    IFACEMETHODIMP GetCanonicalName(GUID* guid) override { *guid = CLSID_UtiloNota; return S_OK; }
    IFACEMETHODIMP GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* state) override
    {
        // só com o complemento ligado e um item só
        *state = ECS_HIDDEN;
        if (!NotesEnabled()) return S_OK;
        std::wstring p = SinglePath(items);
        if (!p.empty() && IsLocalPath(p.c_str()) && p.size() > 3) *state = ECS_ENABLED;
        return S_OK;
    }
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override { *flags = ECF_DEFAULT; return S_OK; }
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** e) override { *e = nullptr; return E_NOTIMPL; }

    IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override
    {
        std::wstring p = SinglePath(items);
        if (p.empty()) return S_OK;
        InterlockedIncrement(&g_objects);
        HANDLE t = CreateThread(nullptr, 0, SendNoteThread, new std::wstring(p), 0, nullptr);
        if (t) CloseHandle(t); else InterlockedDecrement(&g_objects);
        return S_OK;
    }
};


// ---------------- "Utilo" (submenu com os dois itens) ----------------

class SubCommands : public IEnumExplorerCommand
{
    LONG _ref = 1;
    std::vector<IExplorerCommand*> _items;
    ULONG _pos = 0;
public:
    explicit SubCommands(std::vector<IExplorerCommand*> items) : _items(std::move(items)) { InterlockedIncrement(&g_objects); }
    virtual ~SubCommands() { for (auto* c : _items) c->Release(); InterlockedDecrement(&g_objects); }

    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == __uuidof(IEnumExplorerCommand)) { *ppv = static_cast<IEnumExplorerCommand*>(this); AddRef(); return S_OK; }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    IFACEMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&_ref); }
    IFACEMETHODIMP_(ULONG) Release() override { LONG r = InterlockedDecrement(&_ref); if (r == 0) delete this; return r; }

    IFACEMETHODIMP Next(ULONG count, IExplorerCommand** out, ULONG* fetched) override
    {
        if (!out) return E_POINTER;
        ULONG n = 0;
        while (n < count && _pos < _items.size()) { out[n] = _items[_pos++]; out[n]->AddRef(); n++; }
        if (fetched) *fetched = n;
        return n == count ? S_OK : S_FALSE;
    }
    IFACEMETHODIMP Skip(ULONG count) override { _pos = (ULONG)std::min<size_t>(_items.size(), _pos + count); return _pos < _items.size() ? S_OK : S_FALSE; }
    IFACEMETHODIMP Reset() override { _pos = 0; return S_OK; }
    IFACEMETHODIMP Clone(IEnumExplorerCommand** out) override { if (out) *out = nullptr; return E_NOTIMPL; }
};

class RootCommand : public IExplorerCommand
{
    LONG _ref = 1;
public:
    RootCommand() { InterlockedIncrement(&g_objects); }
    virtual ~RootCommand() { InterlockedDecrement(&g_objects); }

    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == __uuidof(IExplorerCommand)) { *ppv = static_cast<IExplorerCommand*>(this); AddRef(); return S_OK; }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    IFACEMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&_ref); }
    IFACEMETHODIMP_(ULONG) Release() override { LONG r = InterlockedDecrement(&_ref); if (r == 0) delete this; return r; }

    IFACEMETHODIMP GetTitle(IShellItemArray*, LPWSTR* name) override { return SHStrDupW(L"Utilo", name); }
    // o mesmo ícone (recurso do Utilo.exe, índice 0) que já aparece nítido no "Quem está usando?"
    IFACEMETHODIMP GetIcon(IShellItemArray*, LPWSTR* icon) override { return SHStrDupW((ExePath() + L",0").c_str(), icon); }
    IFACEMETHODIMP GetToolTip(IShellItemArray*, LPWSTR* tip) override { *tip = nullptr; return E_NOTIMPL; }
    IFACEMETHODIMP GetCanonicalName(GUID* guid) override { *guid = CLSID_UtiloRaiz; return S_OK; }
    IFACEMETHODIMP GetState(IShellItemArray*, BOOL, EXPCMDSTATE* state) override { *state = ECS_ENABLED; return S_OK; }
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override { *flags = ECF_HASSUBCOMMANDS; return S_OK; }
    IFACEMETHODIMP Invoke(IShellItemArray*, IBindCtx*) override { return E_NOTIMPL; }
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** e) override
    {
        if (!e) return E_POINTER;
        *e = nullptr;
        auto* nota = new (std::nothrow) NoteCommand();
        auto* quem = new (std::nothrow) UtiloCommand();
        if (!nota || !quem) { if (nota) nota->Release(); if (quem) quem->Release(); return E_OUTOFMEMORY; }
        auto* en = new (std::nothrow) SubCommands({nota, quem});
        if (!en) { nota->Release(); quem->Release(); return E_OUTOFMEMORY; }
        *e = en;
        return S_OK;
    }
};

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
    if (clsid == CLSID_UtiloRaiz) f = new (std::nothrow) Factory<RootCommand>();
    else if (clsid == CLSID_UtiloCommand) f = new (std::nothrow) Factory<UtiloCommand>();
    else if (clsid == CLSID_UtiloNota) f = new (std::nothrow) Factory<NoteCommand>();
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
