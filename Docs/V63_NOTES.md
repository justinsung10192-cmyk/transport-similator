# v63 Cloudflare 主端點＋GitHub 備援（2026-12-15 07:03 輪，未建置/未發布）

## 完成項（程式）
- UpdateChecker（63 / 7.2）：版本檢查改依序試 Cloudflare
  `kaohsiung-sim-update.justinsung1019-2.workers.dev/update/version.json`，
  失敗/解析失敗再試 GitHub raw；任一成功即用。
- DataPackManager：DefaultVersionUrl 改 Cloudflare、FallbackVersionUrl
  為 GitHub raw；catalog 與 version.json 皆雙端點依序嘗試
  （KSIM_VERSION_URL 覆寫時維持單端點自測行為）。
- pack_apk_v63.sh / run_selftest_shots_v63.sh 由 v62 複製並改版號
  （versionName 7.2），bash -n 通過。
- tools/publish_cloudflare.py 改版：大檔改走 Worker 暫時性
  token-gated PUT 直傳存 KV（單值，避開連接器參數長度上限與
  120 塊分塊上傳），上傳後 finally 重部署唯讀 Worker 移除 token；
  audio 仍拒絕上傳。

## 驗證證據
- catalog/datapack/update_integrity/performance_budget/
  content_planner/building_template 純邏輯測試 ALL PASS；
  check_csharp PASS（靜態自檢，非 Unity 編譯）。
- Cloudflare live 實測：/update/version.json 200（909B，v62）、
  /update/catalog.json 200（744B）；/packs/map-v1.zip 404（未完成）。

## 卡住 / 誠實標註
- 地圖包上傳未完成：本輪 PUT 直傳連續 403，且發現有並行輪次同時
  以分塊方式上傳（40/120 時授權被拒，見 Docs/CLOUDFLARE_HOSTING.md），
  兩邊重部署 Worker 互覆蓋。需單一輪次獨占執行續傳，驗證 sha256 後
  才把 manifest map url 指向 Cloudflare（目前維持空白，遊戲用內建）。
- v63 尚未 Unity 建置/截圖自測/打包/發布；現行發布仍 v62
  （apkUrl 為 Muse 連結，約 2026-12-17 到期，未達 24h 換連結門檻）。
- 真機未驗證：v62 自動更新下載安裝、觸控/幀率/廣播、JSON 壓縮讀取。

## 下一階段
- 獨占一輪完成地圖包上傳＋manifest map url 更新（GitHub＋Cloudflare 同批）。
- 建置 v63、Linux 截圖自測、打包發布（APK 連結到期前完成）。

## 07:33 輪補記：資料包託管完成（2026-12-15）
- 使用者 07:40 決定：不綁卡不用 R2，APK 放 GitHub Releases，
  資料包/版本資訊留 Cloudflare；廣播片段包（44 段，非原始 72 分鐘檔）
  也上 Cloudflare 公開託管（版權風險已提醒）。
- publish_cloudflare.py 改版：獨占鎖（防並行輪次互覆蓋 Worker）、
  --packs-only/--manifests-only、小 probe 等傳播完成才傳大檔、
  改 curl PUT（舊 Worker 未讀 body 就回 403 會讓 urllib 中途 SSL EOF，
  本輪首次上傳即因此失敗）、伺服器 sha256/大小不符即失敗。
- map-v1.zip（7,182,448B）與 audio-v1.zip（15,167,674B）已上線，
  下載回來 sha256 與本機一致；version.json dataPacks url 與
  catalog downloadUrl 已指向 Cloudflare，manifest 已發布 Cloudflare
  並讀回驗證。現行發布仍 v62，apkUrl 仍 Muse 連結（約 12-17 到期），
  待 GitHub Release 建立後換穩定連結。
- 回歸：catalog/datapack/update_integrity + check_csharp PASS。
- 未驗證：真機經 Cloudflare 下載資料包、v63 建置/截圖/打包發布。

## 07:48 輪補記：v63 建置＋發布完成（2026-12-15）
- Linux player 建置成功（errors=0），截圖自測 menu/driving 親檢正常；
  player.log：[Update] current=63 latest=62、FareTest PASS、無 Exception；
  DataPack 經 Cloudflare 實際下載安裝 map v1（2036 檔）＋audio v1（45 檔）。
- Android 匯出首次失敗：proxy 環境變數讓 sdkmanager Java tunneling 崩潰
  （Failed to update Android SDK package list）；unset proxy 後匯出成功。
  之後 Unity Android batchmode 一律先 unset proxy（比照 pack 腳本）。
- pack_apk_v63.sh 打包成功：81,950,336 bytes，sha256
  2499a660a90417d66e7f4b8b19a820b1ebdf975c8fa1b73a788813a78bdd81ac，
  雙架構 libil2cpp 重編、簽名 v2/v3 驗證通過、versionCode 63/7.2。
- 發布：APK 上傳 Muse 儲存（2026-12-17 00:05 UTC 到期）；
  GitHub 連接器無 create-release 工具、gh 未登入，GitHub Release
  穩定連結仍待建立（到期前須換連結或完成 Release）。
  version.json v63 已發布 Cloudflare 並讀回驗證，catalog 200；
  GitHub 備援同批同步。
- 未真機驗證：v63 自動更新下載安裝、觸控/幀率/廣播、JSON 壓縮讀取。
  driving 截圖頂部資料包通知與路線標題文字重疊（小瑕疵，待修）。
