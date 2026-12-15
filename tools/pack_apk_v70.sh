# v70 過渡包: 雙架構瘦身（>50MiB 供舊版 UpdateIntegrity 下限放行） + 移除內建 MapTiles/廣播/舊站 GLB（改資料包）
# 前置: UpdateChecker.CurrentVersionCode=70/7.9、雙架構（arm64+x86_64，勿設
#       KSIM_ANDROID_ARM64_ONLY）Android 匯出完成、
#       建置副本已移除 Resources/Audio 與 StreamingAssets/Data/MapTiles、StreamingAssets/Models、
#       map/audio/models 包已上 Cloudflare
set -e
# 打包前置閘門：版本常數/資產常數/閘門一致性（fail-closed，見 tools/pack_preflight.py）
python3 ~/workspace/unity-kaohsiung-sim/tools/update_installer_static_test.py
python3 ~/workspace/unity-kaohsiung-sim/tools/pack_preflight.py \
  --version-code 70 --version-name 7.9 --exclude-maptiles --exclude-models --audio-removed
SDK=~/Unity/Hub/Editor/6000.3.30f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK
BT=$SDK/build-tools/36.0.0
JDK=~/Unity/Hub/Editor/6000.3.30f1/Editor/Data/PlaybackEngines/AndroidPlayer/OpenJDK
export JAVA_HOME=$JDK PATH=$JDK/bin:$PATH
unset http_proxy https_proxy HTTP_PROXY HTTPS_PROXY all_proxy ALL_PROXY
G=~/unity-build/Builds/Android/GradleExport
W=~/unity-build/manual-apk-v70
OUT=~/workspace/unity-kaohsiung-sim/Builds/Android/KaohsiungSim-universal-v70.apk
rm -rf $W; mkdir -p $W/res-compiled $W/classes $W/dex $(dirname $OUT)
python3 - <<'PY'
import pathlib
g=pathlib.Path.home()/"unity-build/Builds/Android/GradleExport"
m=(g/"unityLibrary/src/main/AndroidManifest.xml").read_text()
assert "UnityPlayerActivity" in m and "GameActivity" not in m, m
m=m.replace('<manifest xmlns:android="http://schemas.android.com/apk/res/android" xmlns:tools="http://schemas.android.com/tools">',
 '<manifest xmlns:android="http://schemas.android.com/apk/res/android" package="com.kaohsiungsim.app" android:versionCode=\"70\" android:versionName=\"7.9\" android:installLocation="auto">\n  <uses-sdk android:minSdkVersion="25" android:targetSdkVersion="34" />\n  <supports-screens android:smallScreens="true" android:normalScreens="true" android:largeScreens="true" android:xlargeScreens="true" android:anyDensity="true" />')
m=m.replace('<application android:appCategory="game"',
 '<application android:largeHeap="true" android:label="@string/app_name" android:icon="@mipmap/app_icon" android:appCategory="game"')
m=m.replace('<uses-permission android:name="android.permission.INTERNET" />',
 '<uses-permission android:name="android.permission.INTERNET" />\n  <uses-permission android:name="android.permission.REQUEST_INSTALL_PACKAGES" />')
assert 'REQUEST_INSTALL_PACKAGES' in m
m=m.replace('</application>',
 '  <provider android:name="com.kaohsiungsim.app.UpdateApkProvider" android:authorities="com.kaohsiungsim.app.updateprovider" android:exported="false" android:grantUriPermissions="true" />\n</application>')
assert 'UpdateApkProvider' in m
pathlib.Path.home().joinpath("unity-build/manual-apk-v70/AndroidManifest.xml").write_text(m)
print("manifest ok: UnityPlayerActivity, no AndroidX")
PY
$BT/aapt2 compile --dir $G/unityLibrary/src/main/res -o $W/res-compiled/res.zip
$BT/aapt2 compile --dir $G/launcher/src/main/res -o $W/res-compiled/res2.zip
mkdir -p $W/assets-staged
rsync -a --exclude 'Data/MapTiles/' --exclude 'Models/' $G/unityLibrary/src/main/assets/ $W/assets-staged/
test ! -d $W/assets-staged/Data/MapTiles
test ! -d $W/assets-staged/Models
# Resources 廣播編入 Unity data，無法以路徑排除；匯出前必須已移除，
# 以代表性片段名稱字串檢查 data 檔，殘留即 fail-closed。
if grep -R -a -q 'r04_next' $W/assets-staged/bin/Data; then
  echo 'FAIL: Unity data 仍含 Resources/Audio 廣播片段' >&2; exit 1; fi
$BT/aapt2 link -o $W/base.apk -I $SDK/platforms/android-34/android.jar \
  --manifest $W/AndroidManifest.xml -A $W/assets-staged \
  $W/res-compiled/res.zip $W/res-compiled/res2.zip \
  --output-text-symbols $W/R.txt --auto-add-overlay
CP=$SDK/platforms/android-34/android.jar:$G/unityLibrary/libs/unity-classes.jar
$JDK/bin/javac -encoding UTF-8 -source 17 -target 17 -cp "$CP" -d $W/classes \
  $G/unityLibrary/src/main/java/com/unity3d/player/UnityPlayerActivity.java \
  ~/workspace/unity-kaohsiung-sim/tools/android-update/com/kaohsiungsim/app/UpdateApkProvider.java
cd $W/classes && $JDK/bin/jar cf $W/activity.jar . && cd ~
$BT/d8 --release --min-api 25 --lib $SDK/platforms/android-34/android.jar \
  --output $W/dex $G/unityLibrary/libs/unity-classes.jar $W/activity.jar
# CRITICAL FIX (tablet instant crash): GradleExport does NOT compile libil2cpp.so;
# stale v8 .so + new global-metadata.dat mismatch = crash on launch. Recompile both ABIs.
bash ~/workspace/unity-kaohsiung-sim/tools/build_il2cpp_universal.sh
mkdir -p $W/lib/arm64-v8a $W/lib/x86_64
cp $G/unityLibrary/src/main/jniLibs/arm64-v8a/*.so $W/lib/arm64-v8a/
cp $G/unityLibrary/src/main/jniLibs/x86_64/*.so $W/lib/x86_64/
NDK=~/Unity/Hub/Editor/6000.3.30f1/Editor/Data/PlaybackEngines/AndroidPlayer/NDK
cp $NDK/toolchains/llvm/prebuilt/linux-x86_64/sysroot/usr/lib/aarch64-linux-android/libc++_shared.so $W/lib/arm64-v8a/
cp $NDK/toolchains/llvm/prebuilt/linux-x86_64/sysroot/usr/lib/x86_64-linux-android/libc++_shared.so $W/lib/x86_64/
cp $W/base.apk $W/unsigned.apk
cd $W/dex && zip -q -9 $W/unsigned.apk classes.dex && cd $W && zip -q -9 -r unsigned.apk lib && cd ~
$BT/zipalign -f -p 4 $W/unsigned.apk $W/aligned.apk
KS=~/unity-build/manual-apk/debug.keystore
$BT/apksigner sign --ks $KS --ks-pass pass:android --key-pass pass:android --out $OUT $W/aligned.apk
$BT/apksigner verify --verbose $OUT
$BT/aapt2 dump badging $OUT | head -8
unzip -l $OUT | grep -E 'classes.*dex|lib/.*\.so'
# 瘦身斷言：不得含內建 MapTiles 或舊站 GLB（x86_64 為過渡包刻意保留）
if unzip -l $OUT | grep -qE 'assets/Data/MapTiles/|assets/Models/|old_station_meshy\.glb'; then
  echo 'FAIL: APK 仍含內建 MapTiles 或舊站 GLB' >&2; exit 1; fi
echo 'slim assert ok: dual-arch, no built-in MapTiles/Models/audio'
SIZE=$(stat -c%s $OUT)
if [ "$SIZE" -le 52428800 ]; then echo "FAIL: v70 過渡包須 >50MiB，實際 $SIZE" >&2; exit 1; fi
echo "transition size ok: $SIZE > 50MiB"
# 最終封裝閘門：雙架構齊全 + >50MiB + 無內建資產（fail-closed）
python3 ~/workspace/unity-kaohsiung-sim/tools/verify_apk_package.py "$OUT" \
  --allow-x86-64 --min-size-bytes 52428800
ls -lh $OUT; sha256sum $OUT
