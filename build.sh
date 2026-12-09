#!/usr/bin/env bash
# Gera o instalador do Utilo: installer/Utilo-Instalador-X.Y.Z.exe
# Requer: .NET SDK 10, NSIS (makensis), MinGW-w64 (x86_64-w64-mingw32-g++), osslsigncode e python3.
# UTILO_CERT aponta para o .pfx que assina o pacote do menu do Windows 11 (senha em UTILO_CERT_PASS).
# Use ./build.sh --teste para incluir os complementos dentro do instalador.
set -euo pipefail
cd "$(dirname "$0")"
VERSION=$(grep -oP '(?<=<Version>)[^<]+' src/Utilo/Utilo.csproj)
CERT=${UTILO_CERT:-cert/utilo.pfx}
PASS=${UTILO_CERT_PASS:-utilo}
rm -rf publish && mkdir -p publish/complementos

./shell/build.sh
dotnet publish src/Utilo/Utilo.csproj -c Release -o publish

for a in Historico HistoricoPC Prateleira Atalhos Notas Cartao Espiar Colar Copia Microfone; do
  id=$(echo "$a" | tr 'A-Z' 'a-z')
  out=$(mktemp -d)
  dotnet publish "src/Addons/$a/Utilo.$a.csproj" -c Release -o "$out"
  rm -f "$out"/*.xml "$out"/*.WinForms.dll; rm -rf "$out/runtimes"
  (cd "$out" && zip -qr "$OLDPWD/publish/complementos/Utilo-$id.zip" .)
  rm -rf "$out"
done

pkg=$(mktemp -d)
cp -r package/Assets "$pkg/"
sed "s/@VERSION@/$VERSION/" package/AppxManifest.xml > "$pkg/AppxManifest.xml"
python3 tools/makemsix.py "$pkg" publish/Utilo-unsigned.msix
osslsigncode sign -pkcs12 "$CERT" -pass "$PASS" -in publish/Utilo-unsigned.msix -out publish/Utilo.msix
rm -rf "$pkg" publish/Utilo-unsigned.msix

if [ "${1:-}" = "--teste" ]; then
  (cd installer && makensis -V2 -DVERSION="$VERSION" -DWITH_ADDONS -DOUTNAME="Utilo-Instalador-$VERSION-teste.exe" utilo.nsi)
  echo "Pronto: installer/Utilo-Instalador-$VERSION-teste.exe"
else
  (cd installer && makensis -V2 -DVERSION="$VERSION" utilo.nsi)
  echo "Pronto: installer/Utilo-Instalador-$VERSION.exe"
fi
