#!/usr/bin/env bash
# Compila o RNNoise 0.2 (supressor de ruído do Utilo Sound) em rnnoise.dll, com o MinGW-w64.
# A fonte é o pacote oficial, sem nenhuma alteração: https://github.com/xiph/rnnoise/releases/tag/v0.2 (BSD de 3 cláusulas, em
# LICENCA.txt). Só refaz quando este script ou o pacote mudam.
set -euo pipefail
cd "$(dirname "$0")"
PACOTE=rnnoise-0.2.tar.gz
SHA=90fce4b00b9ff24c08dbfe31b82ffd43bae383d85c5535676d28b0a2b11c0d37
if [ -f rnnoise.dll ] && [ rnnoise.dll -nt "$PACOTE" ] && [ rnnoise.dll -nt construir.sh ]; then exit 0; fi
echo "$SHA  $PACOTE" | sha256sum -c --quiet
t=$(mktemp -d); trap 'rm -rf "$t"' EXIT
tar xzf "$PACOTE" -C "$t"
f="$t/rnnoise-0.2"
# o processador é escolhido na hora: AVX2, SSE4.1 ou SSE2, que todo x64 tem
CC="x86_64-w64-mingw32-gcc -O3 -ffp-contract=off -DNDEBUG -DRNNOISE_BUILD -DDLL_EXPORT -DRNN_ENABLE_X86_RTCD -DCPU_INFO_BY_ASM -I$f/include -I$f/src -c"
for c in denoise rnn pitch kiss_fft celt_lpc nnet nnet_default parse_lpcnet_weights rnnoise_data rnnoise_tables x86/x86_dnn_map x86/x86cpu; do
  $CC "$f/src/$c.c" -o "$t/$(basename "$c").o" &
done
$CC -msse4.1 "$f/src/x86/nnet_sse4_1.c" -o "$t/nnet_sse4_1.o" &
# no Windows o GCC não alinha a pilha em 32 bytes: sem esta opção do montador, o AVX derrubaria o programa
$CC -mavx -mfma -mavx2 -Wa,-muse-unaligned-vector-move "$f/src/x86/nnet_avx2.c" -o "$t/nnet_avx2.o" &
for p in $(jobs -p); do wait "$p"; done
x86_64-w64-mingw32-gcc -shared -static -static-libgcc -s -o rnnoise.dll "$t"/*.o -lm
