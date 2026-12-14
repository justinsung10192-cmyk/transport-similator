#!/bin/bash
OUT=~/workspace/unity-kaohsiung-sim/Builds/selftest
rm -f "$OUT"/*.ready "$OUT"/done.txt
Xvfb :99 -screen 0 960x540x24 & XVFB=$!
sleep 2
export DISPLAY=:99 LIBGL_ALWAYS_SOFTWARE=1
cd ~/unity-build/Builds/Linux
./KaohsiungSim.x86_64 -screen-width 960 -screen-height 540 -screen-fullscreen 0 -force-glcore -logFile "$OUT/player.log" -selftest "$OUT" & GAME=$!
for i in $(seq 1 90); do [ -f "$OUT/menu.ready" ] && break; sleep 1; done
ffmpeg -y -loglevel error -f x11grab -video_size 960x540 -i :99 -frames:v 1 "$OUT/menu-v11.png"; echo menu-shot
for i in $(seq 1 90); do [ -f "$OUT/driving.ready" ] && break; sleep 1; done
ffmpeg -y -loglevel error -f x11grab -video_size 960x540 -i :99 -frames:v 1 "$OUT/driving-v11.png"; echo driving-shot
for i in $(seq 1 90); do [ -f "$OUT/metro.ready" ] && break; sleep 1; done
ffmpeg -y -loglevel error -f x11grab -video_size 960x540 -i :99 -frames:v 1 "$OUT/metro-v11.png"; echo metro-shot
for i in $(seq 1 30); do [ -f "$OUT/done.txt" ] && break; sleep 1; done
sleep 1; kill $GAME 2>/dev/null; kill $XVFB 2>/dev/null
grep -E "\[SelfTest\]|\[Audio\]|Exception|\[Materials\]|\[Map\]" "$OUT/player.log"; cat "$OUT/done.txt"; ls -lh "$OUT"/*v11.png
