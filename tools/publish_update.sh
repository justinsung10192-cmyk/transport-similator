#!/bin/bash
# 發布流程（v34 起遊戲內自動更新）：
#   1. Bump UpdateChecker.CurrentVersionCode/Name 與 pack_apk_vN.sh versionCode
#   2. Linux 自測 → Android 匯出 → pack_apk_vN.sh（重編 libil2cpp，簽名固定 debug.keystore）
#   3. 上傳 APK 取得下載連結
#   4. bash tools/publish_update.sh <versionCode> <versionName> <apkUrl> <notes>
#      產生 update/version.json，推到 GitHub transport-similator（main/update/version.json）
#      遊戲啟動即讀 raw 端點比對，較新就提示遊戲內下載安裝。
# 注意：APK 連結若用 Muse 儲存約 2 天到期，過期後舊版玩家下載會失敗，
#       每版發布都要更新 version.json；長期應改穩定主機（GitHub Release/自有網域）。
set -e
VC=$1; VN=$2; URL=$3; NOTES=${4:-}
cd ~/workspace/unity-kaohsiung-sim
mkdir -p update
python3 - "$VC" "$VN" "$URL" "$NOTES" <<'PY'
import json, sys, datetime
vc, vn, url, notes = sys.argv[1:5]
data = {"versionCode": int(vc), "versionName": vn, "apkUrl": url,
        "notes": notes, "publishedAt": datetime.datetime.now().astimezone().isoformat()}
open("update/version.json", "w").write(json.dumps(data, ensure_ascii=False, indent=2) + "\n")
print(open("update/version.json").read())
PY
echo "下一步：把 update/version.json 推到 GitHub transport-similator main（音檔不推）"
