#!/bin/bash
set -e
SDK=~/Unity/Hub/Editor/6000.3.30f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK
BT=$SDK/build-tools/36.0.0
JDK=~/Unity/Hub/Editor/6000.3.30f1/Editor/Data/PlaybackEngines/AndroidPlayer/OpenJDK
export JAVA_HOME=$JDK PATH=$JDK/bin:$PATH
G=~/unity-build/Builds/Android/GradleExport
W=~/unity-build/manual-apk-universal
OUT=~/workspace/unity-kaohsiung-sim/Builds/Android/KaohsiungSim-universal-v7.apk
rm -rf $W; mkdir -p $W/res-compiled $W/classes $W/dex $(dirname $OUT)
python3 - <<'PY'
import pathlib
g=pathlib.Path.home()/"unity-build/Builds/Android/GradleExport"
m=(g/"unityLibrary/src/main/AndroidManifest.xml").read_text()
m=m.replace('<manifest xmlns:android="http://schemas.android.com/apk/res/android" xmlns:tools="http://schemas.android.com/tools">',
 '<manifest xmlns:android="http://schemas.android.com/apk/res/android" package="com.kaohsiungsim.app" android:versionCode="7" android:versionName="1.6">\n  <uses-sdk android:minSdkVersion="25" android:targetSdkVersion="34" />')
m=m.replace('<application android:appCategory="game"','<application android:label="高雄交通模擬器" android:icon="@mipmap/app_icon" android:appCategory="game"')
m=m.replace('<uses-permission android:name="android.permission.INTERNET" />',
 '<uses-permission android:name="android.permission.INTERNET" />\n  <permission android:name="com.kaohsiungsim.app.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION" android:protectionLevel="signature" />\n  <uses-permission android:name="com.kaohsiungsim.app.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION" />')
provider='''    <provider android:name="androidx.startup.InitializationProvider" android:authorities="com.kaohsiungsim.app.androidx-startup" android:exported="false">
      <meta-data android:name="androidx.emoji2.text.EmojiCompatInitializer" android:value="androidx.startup" />
      <meta-data android:name="androidx.lifecycle.ProcessLifecycleInitializer" android:value="androidx.startup" />
      <meta-data android:name="androidx.profileinstaller.ProfileInstallerInitializer" android:value="androidx.startup" />
    </provider>
    <receiver android:name="androidx.profileinstaller.ProfileInstallReceiver" android:directBootAware="false" android:enabled="true" android:exported="true" android:permission="android.permission.DUMP">
      <intent-filter><action android:name="androidx.profileinstaller.action.INSTALL_PROFILE" /></intent-filter>
      <intent-filter><action android:name="androidx.profileinstaller.action.SKIP_FILE" /></intent-filter>
      <intent-filter><action android:name="androidx.profileinstaller.action.SAVE_PROFILE" /></intent-filter>
      <intent-filter><action android:name="androidx.profileinstaller.action.BENCHMARK_OPERATION" /></intent-filter>
    </receiver>
  </application>'''
m=m.replace('</application>', provider)
pathlib.Path.home().joinpath("unity-build/manual-apk-universal/AndroidManifest.xml").write_text(m)
print("manifest ok")
PY
$BT/aapt2 compile --dir $G/unityLibrary/src/main/res -o $W/res-compiled/res.zip
$BT/aapt2 compile --dir $G/launcher/src/main/res -o $W/res-compiled/res2.zip
# AndroidX AAR 資源（AppCompat 主題等）與 classes.jar
mkdir -p $W/aar-x $W/aar-jars
i=0
for a in ~/unity-build/manual-apk/aar/*.aar ~/unity-build/manual-apk/aar-extra/*.aar; do
  i=$((i+1)); mkdir -p $W/aar-x/$i
  (cd $W/aar-x/$i && unzip -q -o "$a")
  cp $W/aar-x/$i/classes.jar $W/aar-jars/$(basename $a .aar).jar
  for lj in $W/aar-x/$i/libs/*.jar; do [ -f "$lj" ] && cp "$lj" $W/aar-jars/$(basename $a .aar)-$(basename $lj); done
  if [ -d $W/aar-x/$i/res ]; then $BT/aapt2 compile --dir $W/aar-x/$i/res -o $W/res-compiled/aar$i.zip; fi
done
$BT/aapt2 link -o $W/base.apk -I $SDK/platforms/android-34/android.jar --manifest $W/AndroidManifest.xml -A $G/unityLibrary/src/main/assets $W/res-compiled/*.zip --auto-add-overlay
CP=$SDK/platforms/android-34/android.jar:$G/unityLibrary/libs/unity-classes.jar:$(ls $W/aar-jars/*.jar ~/unity-build/manual-apk/aar/*.jar ~/unity-build/manual-apk/aar-extra/*.jar | tr '\n' ':')
$JDK/bin/javac -source 17 -target 17 -cp "$CP" -d $W/classes $G/unityLibrary/src/main/java/com/unity3d/player/UnityPlayerGameActivity.java
cd $W/classes && $JDK/bin/jar cf $W/activity.jar . && cd ~
$BT/d8 --release --min-api 25 --lib $SDK/platforms/android-34/android.jar --output $W/dex $G/unityLibrary/libs/unity-classes.jar $W/activity.jar $W/aar-jars/*.jar ~/unity-build/manual-apk/aar/*.jar ~/unity-build/manual-apk/aar-extra/*.jar
mkdir -p $W/lib/arm64-v8a $W/lib/x86_64
cp $G/unityLibrary/src/main/jniLibs/arm64-v8a/*.so $W/lib/arm64-v8a/
cp $G/unityLibrary/src/main/jniLibs/x86_64/*.so $W/lib/x86_64/
# GameActivity/Swappy native libs are built by CMake in Gradle flow; manual pack must build them
# (UnityPlayerGameActivity static-loads libgame.so; missing it = instant crash on launch)
bash ~/workspace/unity-kaohsiung-sim/tools/build_native_game_swappy.sh
cp $W/native/out/arm64-v8a/libgame.so $W/native/out/arm64-v8a/libswappywrapper.so $W/lib/arm64-v8a/
cp $W/native/out/x86_64/libgame.so $W/native/out/x86_64/libswappywrapper.so $W/lib/x86_64/
NDK=~/Unity/Hub/Editor/6000.3.30f1/Editor/Data/PlaybackEngines/AndroidPlayer/NDK
cp $NDK/toolchains/llvm/prebuilt/linux-x86_64/sysroot/usr/lib/aarch64-linux-android/libc++_shared.so $W/lib/arm64-v8a/
cp $NDK/toolchains/llvm/prebuilt/linux-x86_64/sysroot/usr/lib/x86_64-linux-android/libc++_shared.so $W/lib/x86_64/
cp $W/base.apk $W/unsigned.apk
# classes.dex 必須在 APK 根目錄（舊版誤放 dex/ 子目錄）
cd $W/dex && zip -q $W/unsigned.apk classes.dex && cd $W && zip -q -r unsigned.apk lib && cd ~
$BT/zipalign -f -p 4 $W/unsigned.apk $W/aligned.apk
KS=~/unity-build/manual-apk/debug.keystore
if [ ! -f $KS ]; then $JDK/bin/keytool -genkeypair -keystore $KS -storepass android -keypass android -alias androiddebugkey -keyalg RSA -keysize 2048 -validity 10000 -dname "CN=Android Debug,O=Android,C=US"; fi
$BT/apksigner sign --ks $KS --ks-pass pass:android --key-pass pass:android --out $OUT $W/aligned.apk
$BT/apksigner verify --verbose $OUT
$BT/aapt2 dump badging $OUT | head -5
unzip -l $OUT | grep -E 'classes.*dex|lib/.*\.so'
ls -lh $OUT; sha256sum $OUT
