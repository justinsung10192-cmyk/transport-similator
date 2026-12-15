#!/bin/bash
# 由雙架構 universal APK 產生 arm64-only slim variant（apkVariants 用，見 Docs/V68_NOTES.md）。
# 原理：slim 與 universal 程式/資產完全相同，只剝除 lib/x86_64 原生庫後
# 重新 zipalign + 以同一 keystore 簽名，避免第二次 Unity 匯出與 libil2cpp 重編，
# 保證兩包同版號、同程式碼。fail-closed：輸入須雙架構、輸出須無 x86_64
# 且通過 verify_apk_package arm64 閘門、versionCode 與輸入一致、大小 < 輸入。
# 用法: make_slim_apk.sh <universal.apk> <slim-out.apk>
set -euo pipefail
IN=${1:?usage: make_slim_apk.sh <universal.apk> <slim-out.apk>}
OUT=${2:?usage: make_slim_apk.sh <universal.apk> <slim-out.apk>}
ROOT=~/workspace/unity-kaohsiung-sim
SDK=~/Unity/Hub/Editor/6000.3.30f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK
BT=$SDK/build-tools/36.0.0
JDK=~/Unity/Hub/Editor/6000.3.30f1/Editor/Data/PlaybackEngines/AndroidPlayer/OpenJDK
export JAVA_HOME=$JDK PATH=$JDK/bin:$PATH
KS=~/unity-build/manual-apk/debug.keystore
test -f "$IN"; test -f "$KS"
# 輸入必須是雙架構過渡包（同時含 arm64 與 x86_64 libil2cpp）
unzip -l "$IN" | grep -q 'lib/arm64-v8a/libil2cpp.so'
unzip -l "$IN" | grep -q 'lib/x86_64/libil2cpp.so'
python3 "$ROOT/tools/verify_apk_package.py" "$IN" --allow-x86-64
VER_IN=$("$BT/aapt2" dump badging "$IN" | sed -n '1p')
W=$(mktemp -d /tmp/ksim-slim.XXXXXX)
trap 'rm -rf "$W"' EXIT
cp "$IN" "$W/stripped.apk"
# 剝除 x86_64 原生庫與舊簽名（重簽前必須移除 META-INF 簽名檔）
zip -q -d "$W/stripped.apk" 'lib/x86_64/*' 'META-INF/*.SF' 'META-INF/*.RSA' 'META-INF/*.MF' || true
if unzip -l "$W/stripped.apk" | grep -q 'lib/x86_64/'; then
  echo 'FAIL: slim 仍含 x86_64 原生庫' >&2; exit 1; fi
"$BT/zipalign" -f -p 4 "$W/stripped.apk" "$W/aligned.apk"
mkdir -p "$(dirname "$OUT")"
"$BT/apksigner" sign --ks "$KS" --ks-pass pass:android --key-pass pass:android \
  --out "$OUT" "$W/aligned.apk"
"$BT/apksigner" verify --verbose "$OUT" >/dev/null
VER_OUT=$("$BT/aapt2" dump badging "$OUT" | sed -n '1p')
if [ "$VER_IN" != "$VER_OUT" ]; then
  echo "FAIL: version 不一致 in=[$VER_IN] out=[$VER_OUT]" >&2; exit 1; fi
SIZE_IN=$(stat -c%s "$IN"); SIZE_OUT=$(stat -c%s "$OUT")
if [ "$SIZE_OUT" -ge "$SIZE_IN" ]; then
  echo "FAIL: slim ($SIZE_OUT) 未小於 universal ($SIZE_IN)" >&2; exit 1; fi
# arm64 閘門（預設禁止 x86_64、必要條目、無禁止內建資產）
python3 "$ROOT/tools/verify_apk_package.py" "$OUT"
echo "slim ok: $OUT $SIZE_OUT bytes (universal $SIZE_IN), $VER_OUT"
sha256sum "$OUT"
