#!/bin/bash
# v35 沿83地標/補房自測截圖：中崙/鳳翔/一心/自強/八五大樓/高雄車站
OUT=~/workspace/unity-kaohsiung-sim/Builds/selftest
rm -f "$OUT"/*.ready "$OUT"/done.txt
Xvfb :99 -screen 0 960x540x24 & XVFB=$!
sleep 2
export DISPLAY=:99 LIBGL_ALWAYS_SOFTWARE=1
cd ~/unity-build/Builds/Linux
./KaohsiungSim.x86_64 -screen-width 960 -screen-height 540 -screen-fullscreen 0 -force-glcore -logFile "$OUT/player-landmark-v35.log" -landmarkshots "$OUT" & GAME=$!
for shot in zhonglun fengxiang yixin ziqiang tower85 station fed honglou girls market glory; do
  for i in $(seq 1 180); do [ -f "$OUT/$shot.ready" ] && break; sleep 1; done
  ffmpeg -y -loglevel error -draw_mouse 0 -f x11grab -video_size 960x540 -i :99 -frames:v 1 "$OUT/$shot-v35.png"
  echo "$shot-shot"
done
for i in $(seq 1 30); do [ -f "$OUT/done.txt" ] && break; sleep 1; done
sleep 1; kill $GAME 2>/dev/null; kill $XVFB 2>/dev/null
grep -E "\[LandmarkShots\]|Exception|\[Map\].*(補房|地標)" "$OUT/player-landmark-v35.log" | head -n 60
cat "$OUT/done.txt"; ls -lh "$OUT"/*-v35.png
