#!/bin/bash
set -e
W=$HOME/unity-build/Builds/Android/GradleExport/unityLibrary
SDK=$HOME/Unity/Hub/Editor/6000.3.30f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK
NDK=$HOME/Unity/Hub/Editor/6000.3.30f1/Editor/Data/PlaybackEngines/AndroidPlayer/NDK
export ANDROID_SDK_ROOT=$SDK ANDROID_NDK_ROOT=$NDK NDK_ROOT=$NDK ANDROID_NDK_HOME=$NDK
unset http_proxy https_proxy HTTP_PROXY HTTPS_PROXY all_proxy ALL_PROXY
# arm64 沿用既有 libil2cpp.so（遊戲程式未變，僅 Editor 設定變更）；只編 x64
ONLY_ABI=${1:-}
for pair in "ARM64 arm64-v8a" "x64 x86_64"; do
  if [ -n "$ONLY_ABI" ] && [ "${pair##* }" != "$ONLY_ABI" ]; then continue; fi
  set -- $pair; ARCH=$1; ABI=$2
  echo "=== $ARCH $ABI $(date) ==="
  mkdir -p $W/build/il2cpp_${ABI}_Release $W/symbols/$ABI
  $W/src/main/Il2CppOutputProject/IL2CPP/build/deploy/il2cpp \
    --compile-cpp --platform=Android --architecture=$ARCH \
    --outputpath=$W/src/main/jniLibs/$ABI/libil2cpp.so \
    --baselib-directory=$W/src/main/jniStaticLibs/$ABI \
    --incremental-g-c-time-slice=3 --configuration=Release \
    --dotnetprofile=unityaot-linux \
    --usymtool-path=$W/src/main/Il2CppOutputProject/usymtool \
    --profiler-report \
    --profiler-output-file=$W/build/il2cpp_${ABI}_Release/il2cpp_conv.traceevents \
    --static-lib-il2-cpp \
    --data-folder=$W/src/main/Il2CppOutputProject/Source/il2cppOutput/data \
    --generatedcppdir=$W/src/main/Il2CppOutputProject/Source/il2cppOutput \
    --cachedirectory=$W/build/il2cpp_${ABI}_Release/il2cpp_cache \
    --tool-chain-path=$NDK
  rm -f $W/src/main/jniLibs/$ABI/libil2cpp.dbg.so
  if [ -f $W/src/main/jniLibs/$ABI/libil2cpp.sym.so ]; then mv $W/src/main/jniLibs/$ABI/libil2cpp.sym.so $W/symbols/$ABI/libil2cpp.so; fi
  ls -lh $W/src/main/jniLibs/$ABI/
done
echo IL2CPP_DONE
