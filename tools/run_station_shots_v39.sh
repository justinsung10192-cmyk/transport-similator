#!/bin/bash
# v39 高雄車站特區多角度自測截圖
OUT=~/workspace/unity-kaohsiung-sim/Builds/selftest
rm -f "$OUT"/*.ready "$OUT"/done.txt
Xvfb :99 -screen 0 960x540x24 & XVFB=$!
sleep 2
export DISPLAY=:99 LIBGL_ALWAYS_SOFTWARE=1
cd ~/unity-build/Builds/Linux
./KaohsiungSim.x86_64 -screen-width 960 -screen-height 540 -screen-fullscreen 0 -force-glcore -logFile "$OUT/player-station-v39.log" -stationshots "$OUT" & GAME=$!
for shot in st_aerial_south st_plaza_ground st_oldstation st_under_canopy st_greenhill st_bus_zhongshan st_jianguo_east st_north st_aerial_east khs_gate khs_honglou khs_track khs_aerial; do
  for i in $(seq 1 180); do [ -f "$OUT/$shot.ready" ] && break; sleep 1; done
  ffmpeg -y -loglevel error -draw_mouse 0 -f x11grab -video_size 960x540 -i :99 -frames:v 1 "$OUT/$shot-v39.png"
  echo "$shot-shot"
done
for i in $(seq 1 30); do [ -f "$OUT/done.txt" ] && break; sleep 1; done
sleep 1; kill $GAME 2>/dev/null; kill $XVFB 2>/dev/null
grep -E "\[LandmarkShots\]|\[StationDistrict\]|Exception" "$OUT/player-station-v39.log" | head -n 40
cat "$OUT/done.txt"; ls -lh "$OUT"/st_*-v39.png "$OUT"/khs_*-v39.png
