// Memória compartilhada entre o Utilo (C#) e a parte que roda dentro do Explorer.
// O layout tem que bater com PastasBarra/Bridge.cs (StructLayout Sequential, Pack 4).
#pragma once
#include <windows.h>

#define UTILO_BARRA_MAP   L"Local\\UtiloPastasBarra2"
#define UTILO_BARRA_WANT  L"Local\\UtiloPastasBarraWant2"
#define UTILO_BARRA_MSG   L"UtiloPastasBarraGap2"

struct BarraShared
{
    // escrito pelo Utilo
    LONG  version;        // 2
    LONG  wantDip;        // largura do espaço pedido na barra (DIPs); 0 = devolve a barra como era
    LONG  animMs;         // duração da animação (0 = na hora)
    LONG  utiloPid;       // quem pediu: se ele sumir, a barra volta ao normal
    LONG  utiloHwnd;      // janela que recebe o aviso do espaço (32 bits bastam para HWND)
    // escrito pelo Explorer
    LONG  tapPid;         // explorer.exe onde a parte está carregada
    LONG  heartbeat;      // sobe a cada segundo enquanto a parte está viva
    LONG  found;          // achou a fileira de ícones da barra principal
    LONG  gapSeq;         // sobe a cada mudança do espaço
    LONG  gapLeft, gapTop, gapWidth, gapHeight; // espaço na tela (pixels)
    LONG  scalePct;       // escala da barra (100 = 96 DPI)
    LONG  error;          // último erro (HRESULT) dentro do Explorer
    WCHAR info[256];      // o que a parte achou na fileira (vai para o registro do Utilo)
};
