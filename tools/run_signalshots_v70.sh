#!/bin/bash
# v70 號誌近景自測：signal_vehicle/signal_ped1/signal_ped2（Linux player + Xvfb）
OUT=~/workspace/unity-kaohsiung-sim/Builds/signalshots-v70
mkdir -p "$OUT"
rm -f "$OUT"/*.ready "$OUT"/done.txt
Xvfb :99 -screen 0 960x540x24 & XVFB=$!
sleep 2
export DISPLAY=:99 LIBGL_ALWAYS_SOFTWARE=1
cd ~/unity-build/Builds/Linux
./KaohsiungSim.x86_64 -screen-width 960 -screen-height 540 -screen-fullscreen 0 -force-glcore -logFile "$OUT/player.log" -signalshots "$OUT" & GAME=$!
for shot in signal_vehicle signal_ped1 signal_ped2; do
  for i in $(seq 1 150); do [ -f "$OUT/$shot.ready" ] && break; sleep 1; done
  ffmpeg -y -loglevel error -draw_mouse 0 -f x11grab -video_size 960x540 -i :99 -frames:v 1 "$OUT/$shot-v70.png"
  echo "$shot-shot"
done
for i in $(seq 1 30); do [ -f "$OUT/done.txt" ] && break; sleep 1; done
sleep 1; kill $GAME 2>/dev/null; kill $XVFB 2>/dev/null
grep -E "\[SignalShots\]|\[Signal\]|Exception" "$OUT/player.log"
cat "$OUT/done.txt"; ls -lh "$OUT"/*v70.png
