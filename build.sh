#!/usr/bin/env bash
# Gera o instalador do Utilo: installer/Utilo-Instalador-X.Y.Z.exe
# Requer: .NET SDK 10, NSIS (makensis), MinGW-w64 (x86_64-w64-mingw32-g++), openssl, osslsigncode e python3.
# Assinatura do pacote do menu do Windows 11 (obrigatória, sem valor padrão):
#   UTILO_CERT       caminho do .pfx, guardado fora da pasta do projeto
#   UTILO_CERT_PASS  senha do .pfx
# Use ./build.sh --teste [nome.exe] para incluir as extensões (e o catálogo) dentro do instalador.
# Use --leve junto com --teste para o instalador de teste sem as extensões (menos de 20 MB): para quem já tem todas no PC.
# Use --com <id>[,<id>…] junto com --teste --leve para levar também as extensões novas ou mexidas, que ainda não foram publicadas: só elas são compiladas.
# Use --so-utilo quando nenhuma extensão mudou: aproveita os pacotes já publicados (lancamento/extensoes), com os mesmos
# hashes do catálogo. Empacotar de novo a mesma versão daria outro hash, e o Utilo recusaria o pacote.
# Use --sem-assinatura só para testar no próprio PC: o Windows recusa o pacote sem assinatura, então o Utilo fica apenas
# em "Mostrar mais opções". Só funciona junto com --teste.
set -euo pipefail
TESTE=; NAME=; ASSINAR=1; SO_UTILO=; LEVE=; COM=
while [ $# -gt 0 ]; do
  case "$1" in
    --teste) TESTE=1; case "${2:-}" in ""|--*) ;; *) NAME=$2; shift ;; esac ;;
    --sem-assinatura) ASSINAR= ;;
    --so-utilo) SO_UTILO=1 ;;
    --leve) LEVE=1 ;;
    --com) COM=${2:?--com pede o id da extensão}; shift ;;
    *) echo "Opção desconhecida: $1" >&2; exit 2 ;;
  esac
  shift
done
if [ -z "$ASSINAR" ] && [ -z "$TESTE" ]; then
  echo "--sem-assinatura só vale com --teste: o instalador publicado precisa ser assinado." >&2; exit 2
fi
if [ -n "$COM" ] && [ -z "$LEVE" ]; then echo "--com só vale com --teste --leve." >&2; exit 2; fi
if [ -n "$LEVE" ] && [ -z "$TESTE" ]; then echo "--leve só vale com --teste: o instalador publicado já é leve." >&2; exit 2; fi
if [ -n "$ASSINAR" ]; then
  if [ -z "${UTILO_CERT:-}" ] || [ -z "${UTILO_CERT_PASS:-}" ]; then
    cat >&2 <<'AJUDA'
Falta o certificado que assina o pacote do menu do Windows 11. Defina as duas variáveis e rode de novo:
  export UTILO_CERT=/caminho/fora/do/projeto/utilo.pfx
  read -rs UTILO_CERT_PASS && export UTILO_CERT_PASS
Como criar um certificado: anotação "certificado-do-utilo.md", guardada fora do repositório.
Para só testar no seu PC, sem assinar: ./build.sh --teste --sem-assinatura
AJUDA
    exit 1
  fi
  [ -r "$UTILO_CERT" ] || { echo "Não consigo ler o certificado em UTILO_CERT: $UTILO_CERT" >&2; exit 1; }
  CERT=$(realpath "$UTILO_CERT")
fi
cd "$(dirname "$0")"
if [ -n "$ASSINAR" ]; then
  # o instalador leva installer/utilo.cer para o Windows confiar no pacote: tem de ser o par deste .pfx
  FP=$(openssl pkcs12 -in "$CERT" -passin env:UTILO_CERT_PASS -clcerts -nokeys | openssl x509 -noout -fingerprint -sha256) ||
    { echo "Não consegui abrir o .pfx: confira UTILO_CERT e UTILO_CERT_PASS." >&2; exit 1; }
  [ "$FP" = "$(openssl x509 -inform der -in installer/utilo.cer -noout -fingerprint -sha256)" ] ||
    { echo "O .pfx de UTILO_CERT não é o par de installer/utilo.cer. Exporte o .cer dele antes." >&2; exit 1; }
fi
VERSION=$(grep -oP '(?<=<Version>)[^<]+' src/Utilo/Utilo.csproj)
rm -rf publish && mkdir -p publish/complementos publish/extensoes

# cada extensão tem a própria versão (<Version> do .csproj dela); o catálogo é acertado antes de entrar no Utilo
EXTS=$(python3 tools/catalogo.py)
if [ -n "$COM" ]; then
  for id in ${COM//,/ }; do grep -q "^$id " <<< "$EXTS" || { echo "Extensão desconhecida: $id" >&2; exit 2; }; done
  EXTS=$(grep -E "^(${COM//,/|}) " <<< "$EXTS")
fi

if [ -n "$SO_UTILO" ]; then
  python3 tools/catalogo.py --conferir lancamento/extensoes
  while read -r id dir ver; do
    cp "lancamento/extensoes/Utilo-$id-$ver.zip" publish/extensoes/
    cp "lancamento/extensoes/Utilo-$id-$ver.zip" "publish/complementos/Utilo-$id.zip"
  done <<< "$EXTS"
else
# o supressor de ruído do Utilo Sound, que vai no pacote dele
[ -n "$COM" ] || ./terceiros/rnnoise/construir.sh
# o FFmpeg do Utilo Record, que vai no pacote dele
[ -n "$COM" ] || ./terceiros/ffmpeg/baixar.sh
# o programa à parte que abre os plugins VST3 do Utilo Synth, que vai no pacote dele
[ -n "$COM" ] || ./terceiros/vst3/construir.sh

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
fi
# o peso e o SHA-256 de cada pacote entram no catálogo antes de ele ir para dentro do Utilo. O catálogo do repositório é
# o que os Utilos instalados leem do GitHub e só pode ter os hashes do que está publicado: teste não mexe nele. Na versão
# de verdade ele muda, e os pacotes de publish/extensoes vão para lancamento/extensoes no mesmo commit.
[ -n "$TESTE" ] || python3 tools/catalogo.py --pacotes publish/extensoes
python3 tools/catalogo.py --pacotes publish/extensoes --saida publish/complementos/catalogo.json ${COM:+--parcial}

# com --com, o catálogo do instalador só diz o que dá para baixar; o de dentro do Utilo continua com todas, também as que só existem no PC
[ -z "$COM" ] || CATALOGO=extensoes/catalogo.json

./shell/build.sh
dotnet publish src/Utilo/Utilo.csproj -c Release -o publish -p:Catalogo="$PWD/${CATALOGO:-publish/complementos/catalogo.json}"

pkg=$(mktemp -d)
cp -r package/Assets "$pkg/"
sed "s/@VERSION@/$VERSION/" package/AppxManifest.xml > "$pkg/AppxManifest.xml"
python3 tools/makemsix.py "$pkg" publish/Utilo-unsigned.msix
if [ -n "$ASSINAR" ]; then
  # a senha vai por arquivo temporário (só deste usuário): na linha de comando apareceria na lista de processos
  passfile=$(mktemp); trap 'rm -f "$passfile"' EXIT
  printf '%s' "$UTILO_CERT_PASS" > "$passfile"
  osslsigncode sign -pkcs12 "$CERT" -readpass "$passfile" -in publish/Utilo-unsigned.msix -out publish/Utilo.msix
else
  echo "AVISO: pacote do menu do Windows 11 SEM assinatura. Não publique este instalador." >&2
  cp publish/Utilo-unsigned.msix publish/Utilo.msix
fi
rm -rf "$pkg" publish/Utilo-unsigned.msix

if [ -n "$TESTE" ]; then
  NAME=${NAME:-Utilo-Instalador-$VERSION-teste.exe}
  ADDONS=-DWITH_ADDONS; [ -z "$LEVE" ] || ADDONS=${COM:+$ADDONS}
  (cd installer && makensis -V2 -DVERSION="$VERSION" $ADDONS ${LEVE:+-DLEVE} -DOUTNAME="$NAME" utilo.nsi)
  echo "Pronto: installer/$NAME"
else
  (cd installer && makensis -V2 -DVERSION="$VERSION" utilo.nsi)
  echo "Pronto: installer/Utilo-Instalador-$VERSION.exe"
fi
