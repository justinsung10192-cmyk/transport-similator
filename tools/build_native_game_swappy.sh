#!/bin/bash
set -e
NDK=~/Unity/Hub/Editor/6000.3.30f1/Editor/Data/PlaybackEngines/AndroidPlayer/NDK
BIN=$NDK/toolchains/llvm/prebuilt/linux-x86_64/bin
G=~/unity-build/Builds/Android/GradleExport/unityLibrary/src/main/cpp
W=~/unity-build/manual-apk-universal/native
rm -rf $W; mkdir -p $W/prefab $W/out/arm64-v8a $W/out/x86_64
cd $W/prefab
unzip -q -o ~/unity-build/manual-apk/aar/games-activity-4.4.0.aar 'prefab/*'
unzip -q -o ~/unity-build/manual-apk/aar/games-frame-pacing-2.1.2.aar 'prefab/*'
build_abi() {
  ABI=$1; TRIPLE=$2
  CXX=$BIN/${TRIPLE}25-clang++
  echo "=== $ABI libgame.so ==="
  $CXX -shared -fPIC -O2 -std=c++17 -DEXTERNAL_GAME_ACTIVITY_CODE \
    -I$G/GameActivity -I$W/prefab/prefab/modules/game-activity/include \
    $G/GameActivity/*.cpp \
    $W/prefab/prefab/modules/game-activity_static/libs/android.$ABI/libgame-activity_static.a \
    -landroid -llog -static-libstdc++ \
    -Wl,-z,max-page-size=16384 -Wl,-z,common-page-size=16384 \
    -Wl,--no-undefined -o $W/out/$ABI/libgame.so
  echo "=== $ABI libswappywrapper.so ==="
  $CXX -shared -fPIC -O2 -std=c++17 -DEXTERNAL_FRAME_PACING_CODE \
    -I$G/FramePacing -I$W/prefab/prefab/modules/swappy/include \
    $G/FramePacing/*.cpp \
    $W/prefab/prefab/modules/swappy_static/libs/android.$ABI/libswappy_static.a \
    -landroid -llog -lEGL -static-libstdc++ \
    -Wl,--wrap=__android_log_print \
    -Wl,-z,max-page-size=16384 -Wl,-z,common-page-size=16384 \
    -o $W/out/$ABI/libswappywrapper.so
}
build_abi arm64-v8a aarch64-linux-android
build_abi x86_64 x86_64-linux-android
ls -lh $W/out/*/*
for f in $W/out/*/*.so; do echo "== $f"; $BIN/llvm-readelf -d $f | grep NEEDED; $BIN/llvm-readelf -h $f | grep -E 'Class|Machine'; done
