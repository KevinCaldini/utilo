// UtiloShell.dll: item "Quem está usando?" no menu de clique direito novo do Windows 11.
// É registrado pelo pacote de identidade (AppxManifest.xml) e só abre o Utilo.exe com os itens escolhidos.
#include <windows.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <string>
#include <vector>

// {9FE3A781-A4A3-402E-8C2D-19DFE829D426}
static const CLSID CLSID_UtiloCommand = {0x9fe3a781, 0xa4a3, 0x402e, {0x8c, 0x2d, 0x19, 0xdf, 0xe8, 0x29, 0xd4, 0x26}};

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
        auto* c = new (std::nothrow) UtiloCommand();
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
    if (clsid != CLSID_UtiloCommand) return CLASS_E_CLASSNOTAVAILABLE;
    auto* f = new (std::nothrow) Factory();
    if (!f) return E_OUTOFMEMORY;
    HRESULT hr = f->QueryInterface(riid, ppv);
    f->Release();
    return hr;
}

extern "C" HRESULT __stdcall DllCanUnloadNow()
{
    return (g_objects == 0 && g_locks == 0) ? S_OK : S_FALSE;
}
