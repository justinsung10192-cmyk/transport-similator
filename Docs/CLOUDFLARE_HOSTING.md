# Cloudflare 託管（2026-12-15 使用者決定）

## 現況（地圖/音檔包已上線，2026-12-15 驗證）
- Worker：`kaohsiung-sim-update`，KV namespace 同名（免費額度，未花錢、未綁付費）
- Base URL：https://kaohsiung-sim-update.justinsung1019-2.workers.dev/
- 已上線並驗證 HTTP 200、內容與本機一致：
  - `/update/version.json`（v63，apkUrl 已指向 GitHub Release v63 穩定連結）
  - `/update/catalog.json`
- 地圖包 `/packs/map-v1.zip` 已上線，sha256 da5790a314d86af249563365b663bc4943d44ebb8771a7a65a62b278eb400151（下載驗證一致）。
- 廣播片段包 `/packs/audio-v1.zip` 依使用者 2026-12-15 明確決定公開託管（僅44段遊戲片段，非原始72分鐘檔），sha256 00ef32ba3ddc56cbdf805d7bff1916fcc2f9cee91c35b656a0e9ad19f6559dca（下載驗證一致）。版權風險已提醒使用者。
- APK 改放 GitHub Releases（使用者決定不用卡、不啟用R2）；v63 Release 已建立，apkUrl=https://github.com/justinsung10192-cmyk/transport-similator/releases/download/v63/KaohsiungSim-universal-v63.apk（sha256 2499a660a90417d66e7f4b8b19a820b1ebdf975c8fa1b73a788813a78bdd81ac），Cloudflare 與 GitHub 兩邊 manifest 已同步。

## 為什麼不用 Pages / R2
- Pages 單檔上限約 25MiB，79MB APK 放不下；地圖包雖可放，但經連接器
  API 上傳受單一參數長度限制，改 Workers+KV 分塊（60KB/塊）可腳本化重跑。
- R2 尚未在帳號啟用（API 回 10042 Please enable R2 through the Dashboard），
  啟用可能需付款方式；使用者 2026-12-15 決定不綁卡、不用 R2，
  APK 改放 GitHub Releases，v63 起 apkUrl 為 Release 穩定連結，不再到期。

## 發布流程
1. 更新本機 `update/version.json`、`update/catalog.json`、資料包。
2. `python3 tools/publish_cloudflare.py [--packs-only|--manifests-only]`
   （獨占鎖 + probe 等傳播 + curl PUT 直傳，伺服器 sha256 不符即失敗；
   廣播片段包依使用者決定可上傳，原始錄音檔永不上傳）。
3. curl 下載驗證每個 URL 200 並比對 sha256。
4. 同步 GitHub manifest（v62 遊戲讀 GitHub raw；v63 起 Cloudflare 主、
   GitHub 備援，兩邊都要同批更新）。

## 2026-12-15 07:03 輪補記
- publish_cloudflare.py 已改為 Worker token-gated PUT 直傳（上傳後自動
  重部署唯讀版），不需 120 塊分塊；但該輪與分塊上傳輪次並行、Worker
  互覆蓋導致 PUT 連續 403，地圖包仍 404。續傳須單輪獨占執行。
