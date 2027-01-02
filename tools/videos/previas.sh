#!/bin/bash
# Grava um vídeo curto da Loja (previas.js): ./previas.sh <docs|pdf|fotos|rgb|gamepad|record|synth|brilho|desligar|teletexto|ditado> <pasta das telas> <segundo da capa>
# 960x540, 30 fps, sem som. O último meio segundo se dissolve no primeiro, então a repetição não tem salto. Sai em installer/videos/<id>.mp4 e .jpg.
set -e
cd "$(dirname "$0")"; q=$(mktemp -d); n=2; s=../../installer/videos/$1
trap 'rm -rf "$q"' EXIT
for i in $(seq 0 $((n-1))); do node render-tutorial.js previa_$1 "$2" "$q" 30 $i/$n & done; wait
ffmpeg -y -v error -framerate 30 -start_number 15 -i "$q/%05d.jpg" -framerate 30 -i "$q/%05d.jpg" -filter_complex \
  "[1]trim=end_frame=15[c];[0][c]xfade=duration=0.5:offset=9.5,scale=960:540:flags=lanczos:out_range=tv:out_color_matrix=bt709,format=yuv420p[v]" \
  -map "[v]" -an -c:v libx264 -preset veryslow -crf 28 -color_range tv -colorspace bt709 -movflags +faststart "$s.mp4"
ffmpeg -y -v error -ss "$3" -i "$s.mp4" -frames:v 1 -q:v 4 "$s.jpg"
ls -la "$s.mp4" "$s.jpg"; ffprobe -v error -show_entries stream=codec_type,codec_name,width,height,r_frame_rate,pix_fmt,nb_frames,duration -of csv=p=0 "$s.mp4"
