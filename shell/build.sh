#!/usr/bin/env bash
# Compila UtiloShell.dll (menu de clique direito do Windows 11) com o MinGW-w64.
set -euo pipefail
cd "$(dirname "$0")"
x86_64-w64-mingw32-g++ -O2 -shared -std=c++17 -municode -DUNICODE -D_UNICODE \
  -static -static-libgcc -static-libstdc++ \
  -o UtiloShell.dll UtiloShell.cpp UtiloShell.def \
  -lole32 -lshlwapi -luuid -lshell32 -Wl,--kill-at -s
