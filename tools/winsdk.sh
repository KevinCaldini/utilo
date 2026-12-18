#!/usr/bin/env bash
# Baixa os cabeçalhos do SDK do Windows (C++/WinRT e xamlOM.h) usados pela parte das Pastas na barra que roda no
# Explorer, e cria os nomes com maiúsculas que os cabeçalhos esperam (o Linux diferencia maiúsculas).
set -euo pipefail
VER=${1:-10.0.26100.9457}
DEST=${2:-/tmp/sdk}
mkdir -p "$DEST" && cd "$DEST"
[ -f sdk.nupkg ] || curl -sL -o sdk.nupkg "https://api.nuget.org/v3-flatcontainer/microsoft.windows.sdk.cpp/$VER/microsoft.windows.sdk.cpp.$VER.nupkg"
unzip -q -o sdk.nupkg 'c/Include/*/cppwinrt/*' 'c/Include/*/um/xamlOM.h'
cd c/Include/*/cppwinrt
grep -rhoE '#include "winrt/[^"]+"' winrt | sort -u | sed 's/#include "//; s/"$//' | while read -r f; do
  [ -e "$f" ] && continue
  l=$(echo "$f" | tr 'A-Z' 'a-z'); [ -e "$l" ] && ln -s "$(basename "$l")" "$f"
done
for h in Windows.Foundation.h Windows.UI.Core.h Windows.UI.Xaml.h Windows.UI.Xaml.Media.h; do
  [ -e "winrt/$h" ] || ln -s "$(echo "$h" | tr 'A-Z' 'a-z')" "winrt/$h"
done
echo "WINSDK_INCLUDE=$(cd .. && pwd)"
