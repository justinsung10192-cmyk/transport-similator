# v40 修復遊戲內更新卡 0%（2026-12-14 建置，發布待核准）

## 根因
- APK 託管在 muse.ai/files 連結，經轉址且可能無 Content-Length，
  UnityWebRequest.downloadProgress 長時間停在 0%，舊邏輯只顯示百分比，
  無停滯偵測/重試/檔案驗證，使用者實測卡 0% 無法分辨下載中還是卡死。
- 修復原寫入 UpdateChecker.cs 時 v39 Android 已匯出編譯
  （global-metadata 無「停滯」字串），修復未入 v39，故 bump v40 重出。

## 本版內容
- `UpdateChecker.DownloadAndInstall` 改以 downloadedBytes 顯示
  已下載 MB 與速度（百分比僅在 downloadProgress 有效時顯示，
  否則顯示「連線中」）；30 秒無新資料判定停滯中止；
  自動重試最多 3 次；下載後驗證檔案 >50MB 且 ZIP（PK）開頭，
  避免把錯誤頁當 APK 送安裝器；redirectLimit=10。
- 版本 bump：versionCode 40 / 4.9（UpdateChecker.CurrentVersionCode/Name、
  tools/pack_apk_v40.sh 由 v39 複製改版號/路徑）。

## 驗證（已完成）
- check_csharp PASS（47 檔，資料契約 83 去46/返45、紅線25/25、
  manifest 2031 分塊）。
- Linux 建置 Succeeded errors=0（KSIM_BUILTIN=1）；
  自測截圖 menu/driving/interior/metro-v40.png 完成，
  FareTest PASS、log 無例外、選單截圖親檢正常。
- Android 匯出 Succeeded errors=0；global-metadata 含「停滯」，
  證明修復已入本版（v39 無）。
- pack_apk_v40：重編 libil2cpp 雙架構（arm64-v8a + x86_64，
  增量快取約 3 分鐘）、101MB、versionCode 40/4.9、
  簽名 v2/v3 驗證通過、APK 內 metadata 含「停滯」。
- sha256：a61c23947deca314daa78e8843223c59cd05ef28901be3a4aa2296d1b9555fc3
- APK：Builds/Android/KaohsiungSim-universal-v40.apk

## 發布狀態（未完成，待使用者核准）
- v39 打包完成（15:18 UTC）但上傳核准卡未獲批准，
  version.json 仍為 v38；為不讓修復被卡住，v40 建置在
  無並行建置下先行完成（偏離原「等 v39 發布」順序）。
- v40 APK 上傳（remote-storage）核准逾時（approval_expired，
  約 2026-12-15 00:17 CST），未上傳、無下載連結。
- 尚待：使用者批准上傳 v40 → publish_update.sh 40 4.9 <url>
  → update/version.json 推 GitHub transport-similator main
  → 驗證 raw 端點為 v40。發布前須取消/略過 v39 發布，
  避免 version.json 被回寫為 39。
- 使用者目前舊版下載若真卡死，修復只在 v40 內，
  可能仍需手動下載安裝 v40 一次，之後自動更新才有
  MB/速度顯示、停滯重試與檔案驗證。

## 誠實標註
- 未驗證：真機遊戲內下載/安裝流程、觸控/幀率/廣播發聲。
- APK 連結（Muse 儲存）約 2 天到期，發布後每版須更新 version.json；
  長期應改穩定主機（GitHub Release/自有網域）。
