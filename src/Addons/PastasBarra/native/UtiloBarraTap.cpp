// Parte das "Pastas na barra de tarefas" que roda dentro do Explorer.
//
// O Utilo carrega esta DLL com InitializeXamlDiagnosticsEx (a mesma porta usada pelas ferramentas de depuração de
// XAML). Ela só faz uma coisa: abre um espaço do tamanho pedido junto dos ícones da barra de tarefas principal (logo
// antes do primeiro app), com uma animação curta, e conta ao Utilo onde esse espaço ficou na tela. Todo o desenho das
// pastas fica no Utilo.
//
// Regras para nunca derrubar o Explorer:
//  - nenhuma exceção sai daqui (todo ponto de entrada tem try/catch);
//  - só desloca o desenho dos ícones (RenderTransform), nunca o layout; volta a 0 quando o Utilo pede 0 ou some;
//  - se a estrutura da barra não for a esperada, não faz nada.

#include <windows.h>
#include <ocidl.h>
#undef GetCurrentTime
#include <xamlOM.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.UI.Core.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Media.h>
#include <winrt/Windows.UI.Xaml.Automation.h>
#include <string>
#include <vector>
#include <cmath>
#include "Shared.h"

// o MinGW não lê o __declspec(uuid) dos cabeçalhos do SDK: os IIDs vão aqui
__CRT_UUID_DECL(IXamlDiagnostics, 0x18C9E2B6, 0x3F43, 0x4116, 0x9F, 0x2B, 0xFF, 0x93, 0x5D, 0x77, 0x70, 0xD2)
__CRT_UUID_DECL(IVisualTreeService3, 0x0E79C6E0, 0x85A0, 0x4BE8, 0xB4, 0x1A, 0x65, 0x5C, 0xF1, 0xFD, 0x19, 0xBD)
__CRT_UUID_DECL(IVisualTreeServiceCallback, 0xAA7A8931, 0x80E4, 0x4FEC, 0x8F, 0x3B, 0x55, 0x3F, 0x87, 0xB4, 0x96, 0x6E)
__CRT_UUID_DECL(IVisualTreeServiceCallback2, 0xBAD9EB88, 0xAE77, 0x4397, 0xB9, 0x48, 0x5F, 0xA2, 0xDB, 0x0A, 0x19, 0xEA)

using namespace winrt;
using namespace winrt::Windows::UI::Xaml;
using namespace winrt::Windows::UI::Xaml::Media;

// {6B1F3C52-7E1A-4C0B-9C3E-2F7A51D0B7A4}
static const CLSID CLSID_UtiloBarraTap = { 0x6b1f3c52, 0x7e1a, 0x4c0b, { 0x9c, 0x3e, 0x2f, 0x7a, 0x51, 0xd0, 0xb7, 0xa4 } };

namespace
{
    HMODULE g_module;
    HANDLE g_map;
    BarraShared* g_shared;
    UINT g_msg;
    LONG g_started;

    struct Row
    {
        weak_ref<FrameworkElement> el;
        InstanceHandle handle = 0;
        double current = 0;           // espaço aplicado agora (DIPs)
        double from = 0, to = 0;
        ULONGLONG start = 0;
        LONG duration = 0;
        DispatcherTimer timer{ nullptr };
        event_token sizeToken{}, layoutToken{};
        LONG lastLeft = 0, lastTop = 0, lastWidth = -1, lastHeight = 0;
        bool infoDone = false;
    };

    SRWLOCK g_lock = SRWLOCK_INIT;
    Row* g_row;                      // fileira da barra principal (só uma por enquanto)
    winrt::Windows::UI::Core::CoreDispatcher g_dispatcher{ nullptr };
    bool g_centered = true;
    bool g_applying;

    void SetError(HRESULT hr) { if (g_shared) InterlockedExchange(&g_shared->error, hr); }

    bool OpenShared()
    {
        if (g_shared) return true;
        g_map = OpenFileMappingW(FILE_MAP_ALL_ACCESS, FALSE, UTILO_BARRA_MAP);
        if (!g_map) return false;
        g_shared = (BarraShared*)MapViewOfFile(g_map, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(BarraShared));
        if (!g_shared) { CloseHandle(g_map); g_map = nullptr; return false; }
        g_msg = RegisterWindowMessageW(UTILO_BARRA_MSG);
        return true;
    }

    HWND PrimaryBridge()
    {
        HWND tray = FindWindowW(L"Shell_TrayWnd", nullptr);
        if (!tray) return nullptr;
        return FindWindowExW(tray, nullptr, L"Windows.UI.Composition.DesktopWindowContentBridge", nullptr);
    }

    // ícones centralizados (padrão do Windows 11) ou à esquerda
    bool ReadCentered()
    {
        DWORD v = 1, size = sizeof v;
        if (RegGetValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", L"TaskbarAl",
                         RRF_RT_REG_DWORD, nullptr, &v, &size) != ERROR_SUCCESS) return true;
        return v != 0;
    }

    // Desloca um ícone para o lado sem mexer no layout da barra (só no desenho e no clique).
    void Shift(UIElement const& e, double x)
    {
        auto t = e.RenderTransform();
        if (auto tt = t.try_as<TranslateTransform>()) { if (std::fabs(tt.X() - x) > 0.01) tt.X(x); return; }
        if (auto ct = t.try_as<CompositeTransform>()) { if (std::fabs(ct.TranslateX() - x) > 0.01) ct.TranslateX(x); return; }
        if (t)
        {
            // outro tipo de transformação: só troca se for a "nenhuma" (matriz identidade)
            auto mt = t.try_as<MatrixTransform>();
            if (!mt) return;
            auto m = mt.Matrix();
            if (m.M11 != 1 || m.M12 != 0 || m.M21 != 0 || m.M22 != 1 || m.OffsetX != 0 || m.OffsetY != 0) return;
        }
        if (std::fabs(x) < 0.01) return;
        TranslateTransform n;
        n.X(x);
        e.RenderTransform(n);
    }

    struct Item { UIElement e{ nullptr }; float x = 0, w = 0; bool task = false; bool start = false; hstring cls, id; };

    // Os ícones da fileira (botão Iniciar, Pesquisa, apps...) com a posição de layout de cada um.
    std::vector<Item> Items(FrameworkElement const& rep)
    {
        std::vector<Item> items;
        int n = VisualTreeHelper::GetChildrenCount(rep);
        for (int i = 0; i < n; i++)
        {
            auto u = VisualTreeHelper::GetChild(rep, i).try_as<UIElement>();
            if (!u || u.Visibility() != Visibility::Visible) continue;
            auto size = u.ActualSize();
            auto off = u.ActualOffset();
            if (size.x <= 0 || off.x < -1000) continue; // reciclado pela fileira (fica escondido longe)
            Item it;
            it.e = u; it.x = off.x; it.w = size.x;
            it.cls = get_class_name(u);
            if (auto fe = u.try_as<FrameworkElement>()) it.id = Automation::AutomationProperties::GetAutomationId(fe);
            it.task = std::wstring_view(it.cls).find(L"TaskListButton") != std::wstring_view::npos;
            it.start = it.id == L"StartButton";
            items.push_back(std::move(it));
        }
        return items;
    }

    // Abre o espaço: os ícones antes dos apps vão meio espaço para a esquerda e os apps meio para a direita (barra
    // centralizada), ou só os apps vão para a direita (barra à esquerda). O espaço fica logo antes do primeiro app.
    void Apply(Row& row, bool force)
    {
        auto rep = row.el.get();
        if (!rep || !g_shared) return;
        if (g_applying) return;
        g_applying = true;
        try
        {
            auto items = Items(rep);
            double gap = row.current;
            float startX = -1e9f, anchor = 1e9f, end = -1e9f;
            for (auto& it : items) if (it.start) startX = std::max(startX, it.x);
            if (startX < -1e8f) startX = -1e9f;
            for (auto& it : items)
            {
                if (it.x + 0.5f < startX) continue;
                if (it.task) anchor = std::min(anchor, it.x);
                end = std::max(end, it.x + it.w);
            }
            if (anchor > 1e8f) anchor = end > -1e8f ? end : 0; // nenhum app na barra: o espaço vai no fim
            double before = g_centered ? -gap / 2 : 0, after = g_centered ? gap / 2 : gap;
            for (auto& it : items)
            {
                double dx = it.x + 0.5f < startX ? 0 : it.x + 0.5f < anchor ? before : after;
                Shift(it.e, dx);
            }

            if (!row.infoDone && !items.empty())
            {
                row.infoDone = true;
                std::wstring info;
                for (auto& it : items)
                {
                    wchar_t buf[160];
                    swprintf(buf, 160, L"%ls#%ls@%d ", it.cls.c_str(), it.id.c_str(), (int)it.x);
                    info += buf;
                    if (info.size() > 240) break;
                }
                wcsncpy(g_shared->info, info.c_str(), 255);
                g_shared->info[255] = 0;
            }

            // onde o espaço ficou, em pixels da tela
            auto root = rep.XamlRoot();
            HWND bridge = PrimaryBridge();
            RECT br{};
            if (root && bridge && GetWindowRect(bridge, &br))
            {
                double scale = root.RasterizationScale();
                auto pt = rep.TransformToVisual(nullptr).TransformPoint({ 0, 0 });
                LONG left = br.left + (LONG)std::lround((pt.X + anchor + before) * scale);
                LONG width = (LONG)std::lround(gap * scale);
                LONG top = br.top, height = br.bottom - br.top;
                if (force || left != row.lastLeft || width != row.lastWidth || top != row.lastTop || height != row.lastHeight)
                {
                    row.lastLeft = left; row.lastWidth = width; row.lastTop = top; row.lastHeight = height;
                    g_shared->gapLeft = left;
                    g_shared->gapTop = top;
                    g_shared->gapWidth = width;
                    g_shared->gapHeight = height;
                    g_shared->scalePct = (LONG)std::lround(scale * 100);
                    InterlockedIncrement(&g_shared->gapSeq);
                    HWND to = (HWND)(LONG_PTR)g_shared->utiloHwnd;
                    if (to && IsWindow(to)) PostMessageW(to, g_msg, 0, 0);
                }
            }
        }
        catch (...) { SetError(E_FAIL); }
        g_applying = false;
    }

    // Anda a animação um passo (no fio da barra).
    void Tick(Row& row)
    {
        ULONGLONG now = GetTickCount64();
        double t = row.duration <= 0 ? 1.0 : std::min(1.0, (double)(now - row.start) / row.duration);
        double e = 1 - std::pow(1 - t, 3); // desacelera no fim, como as animações do Windows 11
        row.current = row.from + (row.to - row.from) * e;
        Apply(row, false);
        if (t >= 1 && row.timer) row.timer.Stop();
    }

    // Lê o pedido do Utilo e começa a animação (no fio da barra).
    void Retarget()
    {
        try
        {
            AcquireSRWLockExclusive(&g_lock);
            Row* row = g_row;
            ReleaseSRWLockExclusive(&g_lock);
            if (!row || !g_shared) return;
            LONG pid = g_shared->utiloPid;
            double want = g_shared->wantDip;
            // o Utilo sumiu (fechou ou caiu): a barra volta a ser como era
            if (pid)
            {
                HANDLE p = OpenProcess(SYNCHRONIZE, FALSE, (DWORD)pid);
                if (!p || WaitForSingleObject(p, 0) == WAIT_OBJECT_0) want = 0;
                if (p) CloseHandle(p);
            }
            else want = 0;
            if (want < 0) want = 0;
            if (want > 2000) want = 2000;
            g_centered = ReadCentered();
            if (std::fabs(want - row->to) < 0.01 && (!row->timer || !row->timer.IsEnabled()))
            {
                Apply(*row, true);
                return;
            }
            row->from = row->current;
            row->to = want;
            row->start = GetTickCount64();
            row->duration = g_shared->animMs < 0 ? 0 : std::min<LONG>(g_shared->animMs, 600);
            if (!row->timer)
            {
                row->timer = DispatcherTimer();
                row->timer.Interval(std::chrono::milliseconds(16));
                row->timer.Tick([row](auto&&, auto&&) { try { Tick(*row); } catch (...) { SetError(E_FAIL); } });
            }
            Tick(*row);
            if (row->current != row->to) row->timer.Start();
        }
        catch (...) { SetError(E_FAIL); }
    }

    void Post(void (*fn)())
    {
        try
        {
            if (!g_dispatcher) return;
            g_dispatcher.RunAsync(winrt::Windows::UI::Core::CoreDispatcherPriority::Normal, [fn]() { try { fn(); } catch (...) { SetError(E_FAIL); } });
        }
        catch (...) { SetError(E_FAIL); }
    }

    // Fio próprio: espera o Utilo pedir algo, vigia se ele continua vivo e mantém o "estou vivo".
    DWORD WINAPI Watch(void*)
    {
        HANDLE want = OpenEventW(SYNCHRONIZE, FALSE, UTILO_BARRA_WANT);
        LONG lastPid = 0;
        HANDLE utilo = nullptr;
        for (;;)
        {
            if (g_shared)
            {
                InterlockedIncrement(&g_shared->heartbeat);
                g_shared->tapPid = (LONG)GetCurrentProcessId();
                LONG pid = g_shared->utiloPid;
                if (pid != lastPid)
                {
                    if (utilo) CloseHandle(utilo);
                    utilo = pid ? OpenProcess(SYNCHRONIZE, FALSE, (DWORD)pid) : nullptr;
                    lastPid = pid;
                }
            }
            if (!want) want = OpenEventW(SYNCHRONIZE, FALSE, UTILO_BARRA_WANT);
            HANDLE hs[2]; DWORD n = 0;
            if (want) hs[n++] = want;
            if (utilo) hs[n++] = utilo;
            DWORD r = n ? WaitForMultipleObjects(n, hs, FALSE, 1000) : (Sleep(1000), WAIT_TIMEOUT);
            if (r == WAIT_TIMEOUT) continue;
            if (utilo && r == WAIT_OBJECT_0 + (n - 1) && hs[n - 1] == utilo)
            {
                // o Utilo fechou: devolve a barra e espera um novo
                CloseHandle(utilo); utilo = nullptr;
                Post(Retarget);
                continue;
            }
            Post(Retarget);
        }
        return 0;
    }

    void StartWatch()
    {
        if (InterlockedExchange(&g_started, 1)) return;
        HANDLE t = CreateThread(nullptr, 0, Watch, nullptr, 0, nullptr);
        if (t) CloseHandle(t);
    }

    bool IsPrimary(FrameworkElement const& fe)
    {
        // a fileira da barra principal: a área XAML dela tem o tamanho da janela da barra principal
        HWND bridge = PrimaryBridge();
        RECT br{};
        if (!bridge || !GetWindowRect(bridge, &br)) return false;
        auto root = fe.XamlRoot();
        if (!root) return false;
        double s = root.RasterizationScale();
        auto size = root.Size();
        return std::fabs(size.Width * s - (br.right - br.left)) < 2 && std::fabs(size.Height * s - (br.bottom - br.top)) < 2;
    }

    struct Callback : implements<Callback, IVisualTreeServiceCallback2, non_agile>
    {
        com_ptr<IXamlDiagnostics> diag;

        HRESULT STDMETHODCALLTYPE OnVisualTreeChange(ParentChildRelation, VisualElement el, VisualMutationType mutation) noexcept override
        {
            try
            {
                if (!el.Name || wcscmp(el.Name, L"TaskbarFrameRepeater") != 0) return S_OK;
                if (mutation == Remove)
                {
                    AcquireSRWLockExclusive(&g_lock);
                    if (g_row && g_row->handle == el.Handle) { g_row = nullptr; if (g_shared) g_shared->found = 0; }
                    ReleaseSRWLockExclusive(&g_lock);
                    return S_OK;
                }
                if (mutation != Add) return S_OK;
                winrt::Windows::Foundation::IInspectable insp;
                if (FAILED(diag->GetIInspectableFromHandle(el.Handle, reinterpret_cast<::IInspectable**>(put_abi(insp))))) return S_OK;
                auto fe = insp.try_as<FrameworkElement>();
                if (!fe) return S_OK;
                auto row = new Row();
                row->el = make_weak(fe);
                row->handle = el.Handle;
                // a barra principal pode ainda não ter tamanho: confere quando o tamanho chegar
                row->sizeToken = fe.SizeChanged([row](auto&&, auto&&)
                {
                    try
                    {
                        auto f = row->el.get();
                        if (!f) return;
                        AcquireSRWLockExclusive(&g_lock);
                        bool mine = g_row == row;
                        bool claim = !g_row && IsPrimary(f);
                        if (claim) { g_row = row; g_dispatcher = f.Dispatcher(); if (g_shared) g_shared->found = 1; }
                        ReleaseSRWLockExclusive(&g_lock);
                        if (claim) Retarget();
                        else if (mine) Apply(*row, false);
                    }
                    catch (...) { SetError(E_FAIL); }
                });
                // a fileira refez o layout (app abriu ou fechou, ícone mudou): reaplica o deslocamento nos ícones
                row->layoutToken = fe.LayoutUpdated([row](auto&&, auto&&)
                {
                    try { if (g_row == row) Apply(*row, false); }
                    catch (...) { SetError(E_FAIL); }
                });
                if (IsPrimary(fe))
                {
                    AcquireSRWLockExclusive(&g_lock);
                    if (!g_row) { g_row = row; g_dispatcher = fe.Dispatcher(); if (g_shared) g_shared->found = 1; }
                    ReleaseSRWLockExclusive(&g_lock);
                    Retarget();
                }
            }
            catch (...) { SetError(E_FAIL); }
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE OnElementStateChanged(InstanceHandle, VisualElementState, LPCWSTR) noexcept override { return S_OK; }
    };

    struct Tap : implements<Tap, IObjectWithSite>
    {
        com_ptr<IUnknown> site;

        HRESULT STDMETHODCALLTYPE SetSite(IUnknown* s) noexcept override
        {
            try
            {
                site.copy_from(s);
                if (!s) return S_OK;
                if (!OpenShared()) return S_OK; // o Utilo não está esperando: não faz nada
                auto diag = site.try_as<IXamlDiagnostics>();
                if (!diag) return S_OK;
                auto svc = diag.try_as<IVisualTreeService3>();
                if (!svc) return S_OK;
                auto cb = make_self<Callback>();
                cb->diag = diag;
                StartWatch();
                // AdviseVisualTreeChange espera o fio da interface: tem que ser chamado de outro fio
                struct Ctx { com_ptr<IVisualTreeService3> svc; com_ptr<Callback> cb; };
                auto ctx = new Ctx{ svc, cb };
                HANDLE t = CreateThread(nullptr, 0, [](void* p) -> DWORD
                {
                    auto c = static_cast<Ctx*>(p);
                    try
                    {
                        HRESULT hr = c->svc->AdviseVisualTreeChange(c->cb.get());
                        if (FAILED(hr)) SetError(hr);
                    }
                    catch (...) { SetError(E_FAIL); }
                    delete c;
                    return 0;
                }, ctx, 0, nullptr);
                if (t) CloseHandle(t); else delete ctx;
            }
            catch (...) { SetError(E_FAIL); }
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE GetSite(REFIID riid, void** out) noexcept override
        {
            if (!site) { *out = nullptr; return E_FAIL; }
            return site->QueryInterface(riid, out);
        }
    };

    struct Factory : implements<Factory, IClassFactory>
    {
        HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID riid, void** out) noexcept override
        {
            *out = nullptr;
            if (outer) return CLASS_E_NOAGGREGATION;
            try { return make<Tap>().as<IUnknown>()->QueryInterface(riid, out); }
            catch (...) { return E_FAIL; }
        }
        HRESULT STDMETHODCALLTYPE LockServer(BOOL) noexcept override { return S_OK; }
    };
}

extern "C" HRESULT __stdcall DllGetClassObject(REFCLSID clsid, REFIID riid, void** out)
{
    if (!out) return E_POINTER;
    *out = nullptr;
    if (!IsEqualCLSID(clsid, CLSID_UtiloBarraTap)) return CLASS_E_CLASSNOTAVAILABLE;
    try { return make<Factory>().as<IUnknown>()->QueryInterface(riid, out); }
    catch (...) { return E_FAIL; }
}

// fica carregada até o Explorer fechar (descarregar com elementos ainda ligados derrubaria o Explorer)
extern "C" HRESULT __stdcall DllCanUnloadNow() { return S_FALSE; }

BOOL WINAPI DllMain(HINSTANCE h, DWORD reason, void*)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_module = h;
        DisableThreadLibraryCalls(h);
        // trava a DLL na memória: nunca é descarregada enquanto o Explorer estiver aberto
        HMODULE self;
        GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN, (LPCWSTR)&DllMain, &self);
    }
    return TRUE;
}
