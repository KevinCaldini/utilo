// A janela com a tela do próprio plugin.
#include <windows.h>
#include <dwmapi.h>
#include "Plugin.h"

static UINT EscalaDe(HWND h) {
    typedef UINT(WINAPI * F)(HWND);
    static F f = (F)(void*)GetProcAddress(GetModuleHandleW(L"user32.dll"), "GetDpiForWindow");
    UINT d = f ? f(h) : 96;
    return d ? d : 96;
}

/// Muda a janela para a parte de dentro ficar com este tamanho, sem sair do monitor.
void Plugin::Caber(int w, int h) {
    RECT r = {0, 0, w, h};
    AdjustWindowRectEx(&r, (DWORD)GetWindowLongPtrW(janela, GWL_STYLE), FALSE, (DWORD)GetWindowLongPtrW(janela, GWL_EXSTYLE));
    SetWindowPos(janela, nullptr, 0, 0, r.right - r.left, r.bottom - r.top, SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
}

tresult PLUGIN_API Plugin::resizeView(IPlugView* v, ViewRect* r) {
    if (!janela || !r) return kResultFalse;
    Caber(r->right - r->left, r->bottom - r->top);
    return v->onSize(r);
}

LRESULT CALLBACK Plugin::Mensagens(HWND h, UINT m, WPARAM w, LPARAM l) {
    auto p = (Plugin*)GetWindowLongPtrW(h, GWLP_USERDATA);
    switch (m) {
        case WM_CLOSE: if (p) p->Mostrar(false, false); return 0;
        case WM_SIZE:
            if (p && p->vista && w != SIZE_MINIMIZED && p->vista->canResize() == kResultTrue) { ViewRect r(0, 0, LOWORD(l), HIWORD(l)); p->vista->onSize(&r); }
            break;
        case WM_SIZING:
            // o plugin pode só aceitar certas proporções
            if (p && p->vista) {
                auto r = (RECT*)l; RECT fora = {0, 0, 0, 0};
                AdjustWindowRectEx(&fora, (DWORD)GetWindowLongPtrW(h, GWL_STYLE), FALSE, (DWORD)GetWindowLongPtrW(h, GWL_EXSTYLE));
                int bw = fora.right - fora.left, bh = fora.bottom - fora.top;
                ViewRect v(0, 0, r->right - r->left - bw, r->bottom - r->top - bh);
                if (p->vista->checkSizeConstraint(&v) == kResultTrue) {
                    if (w == WMSZ_LEFT || w == WMSZ_TOPLEFT || w == WMSZ_BOTTOMLEFT) r->left = r->right - v.getWidth() - bw; else r->right = r->left + v.getWidth() + bw;
                    if (w == WMSZ_TOP || w == WMSZ_TOPLEFT || w == WMSZ_TOPRIGHT) r->top = r->bottom - v.getHeight() - bh; else r->bottom = r->top + v.getHeight() + bh;
                }
                return TRUE;
            }
            break;
        case WM_ERASEBKGND: { RECT r; GetClientRect(h, &r); FillRect((HDC)w, &r, (HBRUSH)GetStockObject(BLACK_BRUSH)); return 1; }
    }
    return DefWindowProcW(h, m, w, l);
}

void Plugin::Mostrar(bool sim, bool porCima) {
    if (sim && janela) {
        SetWindowPos(janela, porCima ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
        if (IsIconic(janela)) ShowWindow(janela, SW_RESTORE);
        SetForegroundWindow(janela);
        return;
    }
    if (!sim) {
        if (!janela) return;
        if (vista) { vista->setFrame(nullptr); vista->removed(); vista.Soltar(); }
        auto h = janela; janela = nullptr;
        SetWindowLongPtrW(h, GWLP_USERDATA, 0); DestroyWindow(h);
        perguntar = true;
        Dizer("janela\t0");
        return;
    }
    if (controle) vista = Ref<IPlugView>(controle->createView(ViewType::kEditor));
    if (!vista || vista->isPlatformTypeSupported(kPlatformTypeHWND) != kResultTrue) { vista.Soltar(); Dizer("semjanela"); return; }

    static ATOM classe = 0;
    if (!classe) {
        WNDCLASSEXW c = {}; c.cbSize = sizeof c; c.lpfnWndProc = Mensagens; c.hInstance = GetModuleHandleW(nullptr); c.hCursor = LoadCursorW(nullptr, IDC_ARROW); c.lpszClassName = L"UtiloSynthPlugin";
        wchar_t ico[MAX_PATH]; DWORD n = ExpandEnvironmentStringsW(L"%LocalAppData%\\Utilo\\assets\\utilo-synth.ico", ico, MAX_PATH);
        if (n && n <= MAX_PATH) {
            c.hIcon = (HICON)LoadImageW(nullptr, ico, IMAGE_ICON, GetSystemMetrics(SM_CXICON), GetSystemMetrics(SM_CYICON), LR_LOADFROMFILE);
            c.hIconSm = (HICON)LoadImageW(nullptr, ico, IMAGE_ICON, GetSystemMetrics(SM_CXSMICON), GetSystemMetrics(SM_CYSMICON), LR_LOADFROMFILE);
        }
        classe = RegisterClassExW(&c);
    }
    wchar_t titulo[256]; if (!GetEnvironmentVariableW(L"UTILO_SYNTH_TITULO", titulo, 256)) wcscpy(titulo, L"Utilo Synth");
    bool cresce = vista->canResize() == kResultTrue;
    DWORD estilo = WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX | WS_CLIPCHILDREN | (cresce ? WS_THICKFRAME | WS_MAXIMIZEBOX : 0);
    // nasce no monitor do mouse, que é onde a pessoa clicou
    POINT p; GetCursorPos(&p); MONITORINFO mi = {}; mi.cbSize = sizeof mi; GetMonitorInfoW(MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST), &mi);
    janela = CreateWindowExW(porCima ? WS_EX_TOPMOST : 0, L"UtiloSynthPlugin", titulo, estilo, mi.rcWork.left, mi.rcWork.top, 640, 480, nullptr, nullptr, GetModuleHandleW(nullptr), nullptr);
    if (!janela) { vista.Soltar(); Dizer("semjanela"); return; }
    BOOL escuro = TRUE; DwmSetWindowAttribute(janela, 20 /*USE_IMMERSIVE_DARK_MODE*/, &escuro, sizeof escuro);
    if (auto e = vista.Como<IPlugViewContentScaleSupport>(IPlugViewContentScaleSupport_iid)) e->setContentScaleFactor(EscalaDe(janela) / 96.f);
    vista->setFrame(static_cast<IPlugFrame*>(this));
    ViewRect r; if (vista->getSize(&r) == kResultOk && r.getWidth() > 0) Caber(r.getWidth(), r.getHeight());
    if (vista->attached(janela, kPlatformTypeHWND) != kResultOk) { vista->setFrame(nullptr); vista.Soltar(); DestroyWindow(janela); janela = nullptr; Dizer("semjanela"); return; }
    SetWindowLongPtrW(janela, GWLP_USERDATA, (LONG_PTR)this);
    // muitos só sabem o tamanho certo depois de presos à janela
    if (vista->getSize(&r) == kResultOk && r.getWidth() > 0) Caber(r.getWidth(), r.getHeight());
    RECT j; GetWindowRect(janela, &j);
    int x = mi.rcWork.left + (mi.rcWork.right - mi.rcWork.left - (j.right - j.left)) / 2, y = mi.rcWork.top + (mi.rcWork.bottom - mi.rcWork.top - (j.bottom - j.top)) / 2;
    SetWindowPos(janela, nullptr, std::max<int>(x, mi.rcWork.left), std::max<int>(y, mi.rcWork.top), 0, 0, SWP_NOSIZE | SWP_NOZORDER);
    ShowWindow(janela, SW_SHOW); SetForegroundWindow(janela);
    Dizer("janela\t1");
}
