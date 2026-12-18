#!/usr/bin/env bash
# Compila a parte das Pastas na barra que roda dentro do Explorer (MinGW-w64 + C++/WinRT do SDK do Windows).
# Os cabeçalhos do SDK vêm do pacote NuGet Microsoft.Windows.SDK.CPP (tools/winsdk.sh baixa e prepara).
# A DLL pronta fica no repositório (UtiloBarraTap.dll), então o build normal não precisa disto.
set -euo pipefail
cd "$(dirname "$0")"
SDK=${WINSDK_INCLUDE:-/tmp/sdk/c/Include/10.0.26100.0}
x86_64-w64-mingw32-g++ -O2 -shared -std=c++20 -fcoroutines -municode -DUNICODE -D_UNICODE -DWIN32_LEAN_AND_MEAN \
  -I"$SDK/cppwinrt" -I"$SDK/um" -include windows.h \
  -static -static-libgcc -static-libstdc++ \
  -o UtiloBarraTap.dll UtiloBarraTap.cpp UtiloBarraTap.def \
  -lole32 -loleaut32 -luuid -lruntimeobject -ladvapi32 -Wl,--kill-at -s
