# v66 站前淨空 + APK 全瘦身（2026-12-15，APK 已打包，manifest 未發布）

## 內容
- 站前固定建模道路淨空修復（128 個固定足跡地面侵入 0，稽核
  `tools/audit_station_front_clearance.py`）。
- APK 瘦身四項全做：arm64 單架構（`KSIM_ANDROID_ARM64_ONLY=1`）、
  移除內建 MapTiles、移除 Resources 廣播、移除內建舊站 GLB；
  三者改走 Cloudflare 資料包（map v3 / audio v1 / models v1）。
- 必要包閘門：無可用地圖不得駕駛；下載中等待、離線與失敗顯示
  「重新下載地圖資料包」重試鈕（fail-closed）。
- 首開修正：預期缺 manifest 不再觸發 BootDiagnostics 啟動錯誤
  全屏遮罩；主選單可見（含閘門等待）即退場，真錯誤仍保留。

## APK
- `Builds/Android/KaohsiungSim-arm64-v66.apk`
- 32,102,812 bytes（30.62 MiB；v65 為 81,983,104 bytes）
- sha256 `8cfe1633700432ca569c94d2a5d61e16b03aa3230ec17742ad4c957436c59cbe`
- versionCode 66 / versionName 7.5；arm64-v8a only；v2+v3 簽名驗證通過；
  內容斷言無 x86_64、無 MapTiles、無 Models、無廣播殘留。
- Android 匯出 Succeeded errors=0；libil2cpp 已重編（pack 腳本）。

## 資料包（Cloudflare 已上傳並 HEAD 複驗 sha/大小一致）
- map-v3.zip 7,212,959B sha256 404ed609…12dd4
- audio-v1.zip 15,167,674B sha256 00ef32ba…9dca（44 段廣播）
- models-v1.zip 3,676,385B sha256 077d8ccc…ffc（舊站 GLB）
- Base: https://kaohsiung-sim-update.justinsung1019-2.workers.dev/packs/

## 驗證（Linux 瘦身 player + 本機 manifest 伺服器）
- 首開下載成功：空 persistent 下載安裝三包、manifest 就緒
  2,031 分塊、閘門放行、83/捷運可進、廣播 r04_next 從資料包播放；
  截圖 menu/driving/interior/metro-v66.png。
- 重啟：三包 SKIP up-to-date，舊站 GLB 從 models 包載入
  （instantiate=True）；車站 13 景截圖 *-v66.png，站前道路淨空親檢。
- 離線：空 persistent + 不可達 manifest，主選單顯示離線訊息與
  重試鈕、不放行；截圖 gate-offline-v66.png。
- 失敗重試：map 包 404 三次失敗、audio/models 照常安裝、閘門
  不放行（gate-fail-v66.png）；修復後同一 persistent 重啟只補
  map 包並放行（gate-retry-v66.png）。同 session 點重試鈕未實測
  （無 xdotool），重試邏輯有純邏輯測試覆蓋。
- 純邏輯測試：required_pack_gate / model_pack_logic /
  audio_pack_logic / pack_preflight / verify_data_packs /
  audit_audio_pack（44/44）/ check_csharp 全 PASS。

## 發布狀態（重要）
- manifest **尚未發布**：線上 version.json 仍 v65（map v3 + audio v1）。
- 等 GitHub Release v66 建立後，manifest 應更新為：
  versionCode 66、versionName 7.5、
  apkUrl https://github.com/justinsung10192-cmyk/transport-similator/releases/download/v66/KaohsiungSim-arm64-v66.apk、
  apkSha256 上列雜湊、apkSizeBytes 32102812、
  dataPacks = map v3 + audio v1 + models v1（Cloudflare URL）。
- models 走 version.json dataPacks 通用路徑，不要設 catalog DLC。

## 未驗證
- 真機安裝/覆蓋更新、首次下載、離線 UI、觸控、幀率、廣播發聲、
  arm64 單架構相容性（x86_64 裝置將無法安裝，屬預期取捨）。
- 舊站 GLB 首開當次用程序版，下次啟動才換 GLB（設計如此）。
