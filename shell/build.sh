#!/usr/bin/env bash
# Compila as DLLs do Explorador com o MinGW-w64:
#  UtiloShell.dll: menu de clique direito do Windows 11 (Quem está usando? e Adicionar nota)
#  UtiloNotas.dll: quadradinho e dica das notas no Explorador
set -euo pipefail
cd "$(dirname "$0")"
FLAGS="-O2 -shared -std=c++17 -municode -DUNICODE -D_UNICODE -static -static-libgcc -static-libstdc++"
x86_64-w64-mingw32-g++ $FLAGS -o UtiloShell.dll UtiloShell.cpp UtiloShell.def \
  -lole32 -lshlwapi -luuid -lshell32 -ladvapi32 -Wl,--kill-at -s
x86_64-w64-mingw32-g++ $FLAGS -o UtiloNotas.dll UtiloNotas.cpp UtiloNotas.def \
  -lole32 -loleaut32 -lshlwapi -luuid -lshell32 -lpropsys -ladvapi32 -Wl,--kill-at -s
