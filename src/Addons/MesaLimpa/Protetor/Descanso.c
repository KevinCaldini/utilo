// Protetor de tela do Windows da Tela de Descanso (TelaDeDescanso.scr).
// O Windows abre este arquivo com /s no "tempo para bloquear"; ele só pede ao Utilo para mostrar a Tela de Descanso
// e fica esperando ela fechar. Quando ele termina, o Windows mostra a tela de bloqueio (com "Ao reiniciar, exibir
// tela de logon" ligado). Sem o Utilo aberto, ou se a Tela de Descanso não aparecer, termina na hora: o Windows bloqueia.
#include <windows.h>
#include <wctype.h>

int WINAPI wWinMain(HINSTANCE inst, HINSTANCE prev, PWSTR cmd, int show)
{
    (void)inst; (void)prev; (void)show;
    wchar_t op = 0;
    for (const wchar_t *p = cmd; p && *p; p++)
        if (*p == L'/' || *p == L'-') { op = (wchar_t)towlower(p[1]); break; }
    if (op != L's') return 0; // sem prévia (/p) nem configurações (/c): as opções ficam no Utilo

    HANDLE mostrar = OpenEventW(EVENT_MODIFY_STATE, FALSE, L"Local\\Utilo.Descanso.Mostrar");
    HANDLE ok = OpenEventW(SYNCHRONIZE | EVENT_MODIFY_STATE, FALSE, L"Local\\Utilo.Descanso.Ok");
    HANDLE fechou = OpenEventW(SYNCHRONIZE | EVENT_MODIFY_STATE, FALSE, L"Local\\Utilo.Descanso.Fechou");
    HANDLE vivo = OpenMutexW(SYNCHRONIZE, FALSE, L"Local\\Utilo.Descanso.Vivo");
    if (!mostrar || !ok || !fechou || !vivo) return 0;

    ResetEvent(ok);
    ResetEvent(fechou);
    AllowSetForegroundWindow(ASFW_ANY);
    SetEvent(mostrar);

    // o Utilo confirma que a Tela de Descanso está na tela; sem resposta, termina (e o Windows bloqueia)
    HANDLE a[2] = { ok, vivo };
    if (WaitForMultipleObjects(2, a, FALSE, 6000) != WAIT_OBJECT_0) return 0;

    // espera ela fechar (ou o Utilo terminar: o mutex fica abandonado)
    HANDLE b[2] = { fechou, vivo };
    DWORD r = WaitForMultipleObjects(2, b, FALSE, INFINITE);
    if (r == WAIT_OBJECT_0 + 1 || r == WAIT_ABANDONED_0 + 1) ReleaseMutex(vivo);
    return 0;
}
