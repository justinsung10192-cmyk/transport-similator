#!/bin/bash
# v72 撞擊自測：crash_vehicle/crash_pedestrian（Linux player + Xvfb）
OUT=~/workspace/unity-kaohsiung-sim/Builds/crashtest-v72
mkdir -p "$OUT"
rm -f "$OUT"/*.ready "$OUT"/done.txt
Xvfb :99 -screen 0 960x540x24 & XVFB=$!
sleep 2
export DISPLAY=:99 LIBGL_ALWAYS_SOFTWARE=1
cd ~/unity-build/Builds/Linux
./KaohsiungSim.x86_64 -screen-width 960 -screen-height 540 -screen-fullscreen 0 -force-glcore -logFile "$OUT/player.log" -crashtest "$OUT" & GAME=$!
for shot in crash_vehicle crash_pedestrian; do
  for i in $(seq 1 150); do [ -f "$OUT/$shot.ready" ] && break; sleep 1; done
  ffmpeg -y -loglevel error -draw_mouse 0 -f x11grab -video_size 960x540 -i :99 -frames:v 1 "$OUT/$shot-v72.png"
  echo "$shot-shot"
done
for i in $(seq 1 30); do [ -f "$OUT/done.txt" ] && break; sleep 1; done
sleep 1; kill $GAME 2>/dev/null; kill $XVFB 2>/dev/null
grep -E "\[CrashTest\]|\[Collision\]|被撞|Exception" "$OUT/player.log"
cat "$OUT/done.txt"; ls -lh "$OUT"/*v72.png
