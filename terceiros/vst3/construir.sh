#!/usr/bin/env bash
# Compila o Utilo.Synth.Vst.exe (src/Addons/Synth/Vst), o programa que abre os plugins VST3 do Utilo Synth, com o MinGW-w64.
# Aqui ficam só os cabeçalhos da interface pública do VST3 que ele usa, sem nenhuma alteração: https://github.com/steinbergmedia/vst3_pluginterfaces
# (4f547e8e102b47de4a8b8aaf343c73b700786372, licença MIT, em LICENCA.txt). Só refaz quando a fonte ou este script mudam.
set -euo pipefail
cd "$(dirname "$0")"
FONTE=../../src/Addons/Synth/Vst
SAIDA=Utilo.Synth.Vst.exe
if [ -f "$SAIDA" ] && [ -z "$(find "$FONTE" pluginterfaces construir.sh -newer "$SAIDA" -print -quit)" ]; then exit 0; fi
t=$(mktemp -d); trap 'rm -rf "$t"' EXIT
CC="x86_64-w64-mingw32-g++ -std=c++17 -O2 -Wall -Wno-non-virtual-dtor -Wno-overloaded-virtual -Wno-multichar -DUNICODE -D_UNICODE -DNDEBUG -DWINVER=0x0A00 -D_WIN32_WINNT=0x0A00 -I. -c"
for c in Modulo Sons Plugin Janela Principal; do $CC "$FONTE/$c.cpp" -o "$t/$c.o" & done
for p in $(jobs -p); do wait "$p"; done
x86_64-w64-mingw32-windres "$FONTE/versao.rc" -O coff -o "$t/versao.o"
x86_64-w64-mingw32-g++ -municode -mwindows -static -static-libgcc -static-libstdc++ -s -o "$SAIDA" "$t"/*.o -lole32 -loleaut32 -lshell32 -luuid -ldwmapi
