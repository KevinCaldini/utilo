// Parte das "Pastas na barra de tarefas" que roda dentro do Explorer.
//
// O Utilo carrega esta DLL com InitializeXamlDiagnosticsEx (a mesma porta usada pelas ferramentas de depuração de
// XAML). Ela só faz uma coisa: abre um espaço do tamanho pedido junto dos ícones da barra de tarefas principal (logo
// antes do primeiro app), com uma animação curta, e conta ao Utilo onde esse espaço ficou na tela. Todo o desenho das
// pastas fica no Utilo.
//
// Regras para nunca derrubar o Explorer:
//  - nenhuma exceção sai daqui (todo ponto de entrada tem try/catch);
//  - só mexe na margem de um ícone (guarda a original e devolve quando o Utilo pede 0 ou some);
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
        bool animating = false;
        event_token renderToken{}, sizeToken{}, layoutToken{};
        LONG lastLeft = 0, lastTop = 0, lastWidth = -1, lastHeight = 0;
        bool infoDone = false;
        weak_ref<FrameworkElement> marked{ nullptr };  // o ícone que está com a margem do espaço
        Thickness markedOriginal{};
        bool markedRight = false;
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

    // Abre o espaço com a margem de um ícone só: o primeiro app ganha margem à esquerda (ou o último ícone ganha à
    // direita, se não houver apps). A própria barra refaz o layout: com os ícones centralizados, os da esquerda vão
    // meio espaço para a esquerda e os apps meio para a direita, e as animações e o arrastar da barra continuam sendo
    // só dela (nada de deslocar o desenho dos ícones por fora).
    void Unmark(Row& row)
    {
        if (auto old = row.marked.get())
        {
            try { old.Margin(row.markedOriginal); } catch (...) {}
        }
        row.marked = nullptr;
    }

    void Apply(Row& row, bool force)
    {
        auto rep = row.el.get();
        if (!rep || !g_shared) return;
        if (g_applying) return;
        if (g_shared->freeze && !force) return; // a pessoa está arrastando um ícone da barra: nada se mexe
        g_applying = true;
        try
        {
            auto items = Items(rep);
            double gap = row.current;
            float startX = -1e9f;
            for (auto& it : items) if (it.start) startX = std::max(startX, it.x);
            Item* anchor = nullptr;
            Item* last = nullptr;
            for (auto& it : items)
            {
                if (it.x + 0.5f < startX) continue;
                if (it.task && (!anchor || it.x < anchor->x)) anchor = &it;
                if (!last || it.x > last->x) last = &it;
            }
            Item* target = anchor ? anchor : last;
            bool right = !anchor;
            FrameworkElement fe{ nullptr };
            if (target) fe = target->e.try_as<FrameworkElement>();

            // a margem fica num ícone só: se o primeiro app mudou (abriu, fechou, foi arrastado), troca de ícone
            auto marked = row.marked.get();
            if (marked && (!fe || marked != fe || row.markedRight != right)) { Unmark(row); marked = nullptr; }
            if (gap < 0.01)
            {
                if (marked) Unmark(row);
            }
            else if (fe)
            {
                if (!marked)
                {
                    row.marked = make_weak(fe);
                    row.markedOriginal = fe.Margin();
                    row.markedRight = right;
                }
                auto m = row.markedOriginal;
                if (right) m.Right += gap; else m.Left += gap;
                auto now = fe.Margin();
                if (std::fabs(now.Left - m.Left) > 0.01 || std::fabs(now.Right - m.Right) > 0.01) fe.Margin(m);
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

            // onde o espaço ficou, em pixels da tela (pelo layout já feito: a margem aplicada agora)
            auto root = rep.XamlRoot();
            HWND bridge = PrimaryBridge();
            RECT br{};
            if (root && bridge && GetWindowRect(bridge, &br))
            {
                double scale = root.RasterizationScale();
                auto pt = rep.TransformToVisual(nullptr).TransformPoint({ 0, 0 });
                LONG n = 0;
                for (auto& it : items)
                {
                    if (n >= UTILO_BARRA_ITEMS) break;
                    auto& slot = g_shared->items[n++];
                    slot.left = br.left + (LONG)std::lround((pt.X + it.x) * scale);
                    slot.right = br.left + (LONG)std::lround((pt.X + it.x + it.w) * scale);
                    wcsncpy(slot.id, it.id.c_str(), 123);
                    slot.id[123] = 0;
                }
                g_shared->itemCount = n;

                double applied = 0, gx = 0;
                if (target && fe && row.marked.get() == fe)
                {
                    auto m = fe.Margin();
                    applied = right ? m.Right - row.markedOriginal.Right : m.Left - row.markedOriginal.Left;
                    gx = right ? target->x + target->w : target->x - applied;
                }
                LONG left = br.left + (LONG)std::lround((pt.X + gx) * scale);
                LONG width = (LONG)std::lround(applied * scale);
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

    void StopAnim(Row& row)
    {
        if (!row.animating) return;
        row.animating = false;
        try { CompositionTarget::Rendering(row.renderToken); } catch (...) {}
    }

    // Anda a animação um passo (no fio da barra, a cada quadro da tela).
    void Tick(Row& row)
    {
        ULONGLONG now = GetTickCount64();
        double t = row.duration <= 0 ? 1.0 : std::min(1.0, (double)(now - row.start) / row.duration);
        double e = 1 - std::pow(1 - t, 3); // desacelera no fim, como as animações do Windows 11
        row.current = row.from + (row.to - row.from) * e;
        Apply(row, false);
        if (t >= 1) StopAnim(row);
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
            if (std::fabs(want - row->to) < 0.01 && !row->animating)
            {
                Apply(*row, true);
                return;
            }
            row->from = row->current;
            row->to = want;
            row->start = GetTickCount64();
            row->duration = g_shared->animMs < 0 ? 0 : std::min<LONG>(g_shared->animMs, 600);
            Tick(*row);
            if (std::fabs(row->current - row->to) > 0.01 && !row->animating)
            {
                row->animating = true;
                row->renderToken = CompositionTarget::Rendering([row](auto&&, auto&&)
                {
                    try { Tick(*row); } catch (...) { SetError(E_FAIL); }
                });
            }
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

    // ---------------- "Nova pasta" no menu da área vazia da barra ----------------
    // O menu do botão direito na barra (Gerenciador de Tarefas, Configurações da barra de tarefas) é um menu comum do
    // Windows. A chamada que mostra o menu é desviada para cá: se for esse menu e o Utilo estiver aberto, "Nova pasta"
    // entra no topo; a escolha volta para o Utilo e o resto segue como sempre.

    const UINT CMD_NOVA = 0x7A51;
    using TrackEx = BOOL(WINAPI*)(HMENU, UINT, int, int, HWND, LPTPMPARAMS);
    TrackEx g_trackEx;

    bool UtiloAlive()
    {
        if (!g_shared || !g_shared->utiloPid) return false;
        HANDLE p = OpenProcess(SYNCHRONIZE, FALSE, (DWORD)g_shared->utiloPid);
        if (!p) return false;
        bool alive = WaitForSingleObject(p, 0) == WAIT_TIMEOUT;
        CloseHandle(p);
        return alive;
    }

    bool IsTaskbarMenu(HMENU m, HWND owner)
    {
        HWND root = owner ? GetAncestor(owner, GA_ROOT) : nullptr;
        wchar_t cls[64]{};
        if (!root || !GetClassNameW(root, cls, 64) || wcscmp(cls, L"Shell_TrayWnd") != 0) return false;
        int n = GetMenuItemCount(m);
        if (n <= 0 || n > 12) return false;
        for (int i = 0; i < n; i++)
        {
            wchar_t text[128]{};
            if (GetMenuStringW(m, i, text, 128, MF_BYPOSITION) <= 0) continue;
            _wcslwr(text);
            if (wcsstr(text, L"barra de tarefas") || wcsstr(text, L"taskbar")) return true;
        }
        return false;
    }

    BOOL WINAPI HookTrackEx(HMENU m, UINT flags, int x, int y, HWND owner, LPTPMPARAMS params)
    {
        bool ours = false;
        try { ours = g_trackEx && IsTaskbarMenu(m, owner) && UtiloAlive(); } catch (...) {}
        if (!ours) return g_trackEx(m, flags, x, y, owner, params);
        InsertMenuW(m, 0, MF_BYPOSITION | MF_STRING, CMD_NOVA, L"Nova pasta");
        InsertMenuW(m, 1, MF_BYPOSITION | MF_SEPARATOR, 0, nullptr);
        BOOL r = g_trackEx(m, flags | TPM_RETURNCMD, x, y, owner, params);
        DeleteMenu(m, CMD_NOVA, MF_BYCOMMAND);
        DeleteMenu(m, 0, MF_BYPOSITION); // o separador
        if ((UINT)r == CMD_NOVA)
        {
            HWND to = g_shared ? (HWND)(LONG_PTR)g_shared->utiloHwnd : nullptr;
            if (to && IsWindow(to)) PostMessageW(to, g_msg, 1 /*nova pasta*/, 0);
            return (flags & TPM_RETURNCMD) ? 0 : TRUE;
        }
        if (flags & TPM_RETURNCMD) return r;
        if (r && !(flags & TPM_NONOTIFY)) PostMessageW(owner, WM_COMMAND, (WPARAM)r, 0);
        return r ? TRUE : FALSE;
    }

    BOOL WINAPI HookTrack(HMENU m, UINT flags, int x, int y, int, HWND owner, const RECT*)
    {
        return HookTrackEx(m, flags, x, y, owner, nullptr);
    }

    // troca o endereço de TrackPopupMenu(Ex) na tabela de importação de um módulo (importação normal e atrasada)
    int PatchModule(HMODULE mod)
    {
        int patched = 0;
        if (!mod) return 0;
        auto base = (BYTE*)mod;
        auto dos = (IMAGE_DOS_HEADER*)base;
        if (dos->e_magic != IMAGE_DOS_SIGNATURE) return 0;
        auto nt = (IMAGE_NT_HEADERS*)(base + dos->e_lfanew);
        auto patchThunks = [&](IMAGE_THUNK_DATA* names, IMAGE_THUNK_DATA* iat)
        {
            for (; names->u1.AddressOfData; names++, iat++)
            {
                if (IMAGE_SNAP_BY_ORDINAL(names->u1.Ordinal)) continue;
                auto byName = (IMAGE_IMPORT_BY_NAME*)(base + names->u1.AddressOfData);
                void* hook = nullptr;
                if (strcmp((char*)byName->Name, "TrackPopupMenuEx") == 0) hook = (void*)&HookTrackEx;
                else if (strcmp((char*)byName->Name, "TrackPopupMenu") == 0) hook = (void*)&HookTrack;
                if (!hook) continue;
                DWORD old;
                if (VirtualProtect(&iat->u1.Function, sizeof(void*), PAGE_READWRITE, &old))
                {
                    iat->u1.Function = (ULONG_PTR)hook;
                    VirtualProtect(&iat->u1.Function, sizeof(void*), old, &old);
                    patched++;
                }
            }
        };
        auto& imp = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT];
        if (imp.VirtualAddress)
            for (auto d = (IMAGE_IMPORT_DESCRIPTOR*)(base + imp.VirtualAddress); d->Name; d++)
                if (d->OriginalFirstThunk)
                    patchThunks((IMAGE_THUNK_DATA*)(base + d->OriginalFirstThunk), (IMAGE_THUNK_DATA*)(base + d->FirstThunk));
        auto& dl = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_DELAY_IMPORT];
        if (dl.VirtualAddress)
            for (auto d = (IMAGE_DELAYLOAD_DESCRIPTOR*)(base + dl.VirtualAddress); d->DllNameRVA; d++)
                if (d->ImportNameTableRVA)
                    patchThunks((IMAGE_THUNK_DATA*)(base + d->ImportNameTableRVA), (IMAGE_THUNK_DATA*)(base + d->ImportAddressTableRVA));
        return patched;
    }

    LONG g_menuHooked;

    void HookTaskbarMenu()
    {
        if (InterlockedExchange(&g_menuHooked, 1)) return;
        try
        {
            g_trackEx = (TrackEx)GetProcAddress(GetModuleHandleW(L"user32.dll"), "TrackPopupMenuEx");
            if (!g_trackEx) return;
            int n = 0;
            for (auto name : { (const wchar_t*)nullptr, L"Taskbar.dll", L"Taskbar.View.dll", L"twinui.pcshell.dll" })
                n += PatchModule(name ? GetModuleHandleW(name) : GetModuleHandleW(nullptr));
            if (g_shared) g_shared->menuHooks = n;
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
                HookTaskbarMenu();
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
