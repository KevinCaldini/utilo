#!/usr/bin/env bash
# Gera o instalador do Utilo: installer/Utilo-Instalador-X.Y.Z.exe
# Requer: .NET SDK 10, NSIS (makensis), MinGW-w64 (x86_64-w64-mingw32-g++), osslsigncode e python3.
# UTILO_CERT aponta para o .pfx que assina o pacote do menu do Windows 11 (senha em UTILO_CERT_PASS).
# Use ./build.sh --teste [nome.exe] para incluir as extensões (e o catálogo) dentro do instalador.
set -euo pipefail
cd "$(dirname "$0")"
VERSION=$(grep -oP '(?<=<Version>)[^<]+' src/Utilo/Utilo.csproj)
CERT=${UTILO_CERT:-cert/utilo.pfx}
PASS=${UTILO_CERT_PASS:-utilo}
rm -rf publish && mkdir -p publish/complementos publish/extensoes

# cada extensão tem a própria versão (<Version> do .csproj dela); o catálogo é acertado antes de entrar no Utilo
EXTS=$(python3 tools/catalogo.py)

# publish/complementos: vão dentro do instalador de teste
# publish/extensoes: Utilo-<id>-<versao>.zip, para o lançamento "extensoes" no GitHub
while read -r id dir ver; do
  out=$(mktemp -d)
  dotnet publish "src/Addons/$dir/Utilo.$dir.csproj" -c Release -o "$out"
  rm -f "$out"/*.xml "$out"/*.WinForms.dll; rm -rf "$out/runtimes"
  (cd "$out" && zip -qr "$OLDPWD/publish/complementos/Utilo-$id.zip" .)
  cp "publish/complementos/Utilo-$id.zip" "publish/extensoes/Utilo-$id-$ver.zip"
  rm -rf "$out"
done <<< "$EXTS"
# o peso de cada extensão entra no catálogo antes de ele ir para dentro do Utilo
python3 tools/catalogo.py --tamanhos publish/complementos
cp extensoes/catalogo.json publish/complementos/catalogo.json

./shell/build.sh
dotnet publish src/Utilo/Utilo.csproj -c Release -o publish

pkg=$(mktemp -d)
cp -r package/Assets "$pkg/"
sed "s/@VERSION@/$VERSION/" package/AppxManifest.xml > "$pkg/AppxManifest.xml"
python3 tools/makemsix.py "$pkg" publish/Utilo-unsigned.msix
osslsigncode sign -pkcs12 "$CERT" -pass "$PASS" -in publish/Utilo-unsigned.msix -out publish/Utilo.msix
rm -rf "$pkg" publish/Utilo-unsigned.msix

if [ "${1:-}" = "--teste" ]; then
  NAME=${2:-Utilo-Instalador-$VERSION-teste.exe}
  (cd installer && makensis -V2 -DVERSION="$VERSION" -DWITH_ADDONS -DOUTNAME="$NAME" utilo.nsi)
  echo "Pronto: installer/$NAME"
else
  (cd installer && makensis -V2 -DVERSION="$VERSION" utilo.nsi)
  echo "Pronto: installer/Utilo-Instalador-$VERSION.exe"
fi
