#!/bin/bash
# 發布流程（v34 起遊戲內自動更新）：
#   1. Bump UpdateChecker.CurrentVersionCode/Name 與 pack_apk_vN.sh versionCode
#   2. Linux 自測 → Android 匯出 → pack_apk_vN.sh（重編 libil2cpp，簽名固定 debug.keystore）
#   3. 上傳 APK 取得下載連結
#   4. bash tools/publish_update.sh <versionCode> <versionName> <apkUrl> <notes>
#      產生 update/version.json，推到 GitHub transport-similator（main/update/version.json）
#      遊戲啟動即讀 raw 端點比對，較新就提示遊戲內下載安裝。
# v41 增量資料包：先 python3 tools/build_data_packs.py 產包並上傳託管，
#   再以環境變數帶入連結（未帶入則該包 url 為空、遊戲端跳過下載）：
#   MAP_PACK_URL=<map-vN.zip 連結> AUDIO_PACK_URL=<audio-vN.zip 連結> \
#     bash tools/publish_update.sh ...
#   音檔包含真人廣播錄音，不得託管於公開 GitHub；連結到期須換新並重推 version.json。
# v55 完整性：自動偵測 Builds/Android/KaohsiungSim-universal-v<VC>.apk
#   （或 APK_FILE=<路徑> 指定），計算 apkSha256/apkSizeBytes 寫入
#   version.json，遊戲端下載後逐位元組驗證才安裝。APK_FILE 指定但
#   不存在時直接失敗（不發布無雜湊的 manifest 誤導完整性）；
#   未指定且自動偵測不到時警告並照舊發布（舊版遊戲相容放行）。
# v62 發布守門：update/catalog.json 必須存在且可解析（遊戲端抓
#   raw .../main/update/catalog.json，2026-12-15 自測實測 404——
#   catalog 只在本機未推 GitHub）；缺失/壞掉直接失敗不發布，
#   推送時 version.json 與 catalog.json 必須同批上 GitHub。
# 注意：APK 連結若用 Muse 儲存約 2 天到期，過期後舊版玩家下載會失敗，
#       每版發布都要更新 version.json；長期應改穩定主機（GitHub Release/自有網域）。
set -e
VC=$1; VN=$2; URL=$3; NOTES=${4:-}
cd "${KSIM_ROOT:-$HOME/workspace/unity-kaohsiung-sim}"
mkdir -p update
python3 - "$VC" "$VN" "$URL" "$NOTES" <<'PY'
import hashlib, json, os, sys, datetime, pathlib
vc, vn, url, notes = sys.argv[1:5]
catalog_path = pathlib.Path("update/catalog.json")
if not catalog_path.is_file():
    sys.exit("update/catalog.json 不存在（不發布：遊戲端 catalog 檢查會 404）")
try:
    catalog = json.loads(catalog_path.read_text())
except Exception as e:
    sys.exit(f"update/catalog.json 無法解析（不發布）：{e}")
packs_meta = catalog.get("packs") if isinstance(catalog, dict) else None
if not isinstance(packs_meta, list) or not packs_meta or \
        any(not isinstance(p, dict) or not p.get("id") for p in packs_meta):
    sys.exit("update/catalog.json packs 缺失或條目無 id（不發布）")
print(f"catalog 守門：{len(packs_meta)} 包（"
      + ", ".join(p["id"] for p in packs_meta) + "），須與 version.json 同批推送")
data = {"versionCode": int(vc), "versionName": vn, "apkUrl": url,
        "notes": notes, "publishedAt": datetime.datetime.now().astimezone().isoformat()}
apk_env = os.environ.get("APK_FILE", "")
apk = pathlib.Path(apk_env) if apk_env else pathlib.Path(
    f"Builds/Android/KaohsiungSim-universal-v{vc}.apk")
if apk_env and not apk.is_file():
    sys.exit(f"APK_FILE 不存在：{apk}（不發布，避免 manifest 無雜湊）")
if apk.is_file():
    h = hashlib.sha256()
    with apk.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    data["apkSha256"] = h.hexdigest()
    data["apkSizeBytes"] = apk.stat().st_size
    print(f"完整性：{apk} sha256={data['apkSha256']} "
          f"size={data['apkSizeBytes']}")
else:
    print(f"警告：找不到 {apk}，version.json 不帶 apkSha256，"
          "遊戲端僅做舊版基本檢查", file=sys.stderr)
frag = pathlib.Path("update/data-packs.json")
if frag.exists():
    packs = json.loads(frag.read_text()).get("dataPacks", [])
    urls = {"map": os.environ.get("MAP_PACK_URL", ""),
            "audio": os.environ.get("AUDIO_PACK_URL", "")}
    for p in packs:
        p["url"] = urls.get(p["id"], p.get("url", ""))
        if not p["url"]:
            print(f"警告：資料包 {p['id']} url 為空（未帶 "
                  f"{p['id'].upper()}_PACK_URL），遊戲端將跳過該包下載、"
                  "沿用內建資料", file=sys.stderr)
        p.pop("file", None)
        p.pop("fileCount", None)
    if packs:
        data["dataPacks"] = packs
open("update/version.json", "w").write(json.dumps(data, ensure_ascii=False, indent=2) + "\n")
print(open("update/version.json").read())
PY
echo "下一步：把 update/version.json 與 update/catalog.json 同批推到 GitHub transport-similator main（音檔不推；只推 version.json 會讓 catalog 檢查 404）"
