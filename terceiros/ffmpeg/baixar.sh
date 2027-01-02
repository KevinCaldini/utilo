#!/usr/bin/env bash
# As DLLs do FFmpeg que o Utilo Record usa, para o pacote da extensão. Só a versão LGPL (sem x264 nem x265), sempre a mesma e conferida por SHA-256.
# Não vão para o Git: o build.sh chama este arquivo, e com elas já na pasta não baixa nada.
# Mudou a versão: troque a etiqueta, o nome e o SHA-256 aqui, os do pacote GPL em src/Addons/UtiloRecord/X264Pack.cs e a do FFmpeg.AutoGen no Motor.
set -euo pipefail
cd "$(dirname "$0")"
ETIQUETA=autobuild-2026-11-30-12-45
NOME=ffmpeg-n8.1.3-1018-g945159fc5b-win64-lgpl-shared-8.1
SHA=ee25bbe9f737686b2184ff119cada3f3db3371e73d9a5839c63feaee84537d4e
[ -f dll/LICENCA.txt ] && [ "$(cat dll/versao.txt 2>/dev/null)" = "$NOME" ] && exit 0
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
curl -fsSL --retry 3 -o "$tmp/f.zip" "https://github.com/BtbN/FFmpeg-Builds/releases/download/$ETIQUETA/$NOME.zip"
echo "$SHA  $tmp/f.zip" | sha256sum -c --quiet
unzip -q -j "$tmp/f.zip" "$NOME/bin/*.dll" "$NOME/LICENSE.txt" -d "$tmp/d"
rm -rf dll; mkdir dll; mv "$tmp"/d/*.dll dll/; mv "$tmp/d/LICENSE.txt" dll/LICENCA.txt; echo "$NOME" > dll/versao.txt
echo "FFmpeg pronto: terceiros/ffmpeg/dll"
