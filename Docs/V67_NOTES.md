# v67（開發中，未打包）：首開 models 包同 session 換 GLB 舊站

## 背景
v66 瘦身後舊站 GLB 在 models 資料包。首開當次用程序版帝冠舊站，
models 包下載完也要下次啟動才換 GLB（V66_NOTES 已知限制）。

## 內容（2026-12-15 12:03 輪次）
- `ModelPackSession.RefreshGlbExpected`：程序版尚未建入 tile 且
  GLB 來源就緒時，快照升級為有 GLB，之後建的 tile 不建程序版。
  程序版已建則拒絕升級（永不重疊，GLB 下次啟動接手）。
- `ModelPackSession.RevertGlbExpected`：GLB 載入失敗退回程序版
  判斷，之後建/重建的 tile 補建程序版，舊站不消失。
  啟動路徑全失敗（已下載+內建皆失敗）也退回（原行為會缺站）。
- `MeshyOldStation.WatchForDownloadedModel`：啟動時無 GLB 來源
  則每 2 秒輪詢 models 包（最多 15 分鐘）；偵測到且升級成功
  立即同 session 載入；程序版已建或載入失敗即停止輪詢。

## 驗證
- 純邏輯測試 `tools/model_pack_logic_test.py` 全 PASS
  （新增升級/退回/已建拒絕/無來源拒絕/已載入拒絕 9 項）。
- `tools/check_csharp.py` PASS。
- Linux player 建置 Succeeded errors=0
  （logs/linux-build-v67-glb-watch.log）。
- selftest 截圖 menu/driving/interior/metro-v67.png，
  player log 無 Exception（Builds/selftest/player-v67.log）。
- E2E（KSIM_PERSISTENT_DIR 隔離）：啟動後先出現程序版 fallback，
  再放入 models-v1.zip 內容，log 出現「models 包已裝好，同
  session 載入 GLB 舊站」+ instantiate=True，無 Exception
  （Builds/selftest/player-v67-e2e2.log）。

## 未驗證 / 待辦
- 真機首開下載流程未驗證（同 v66 待驗清單）。
- 若玩家在 models 包裝好前已開到車站、程序版已建入 tile，
  本 session 維持程序版（設計如此，避免重疊）。
- 未打包 APK：與下一批變更同批發布 v67（versionCode 67），
  發布時同步 GitHub Release + update/version.json。

## 12:18 輪次：修復瘦身後遊戲內更新必失敗（重大回歸）
- 根因：`UpdateIntegrity.MinApkBytes` 仍為 50MiB，v66 APK 瘦身至
  32,102,812B 後，任何舊版遊戲內下載 v66/v67 都會在驗證階段被
  誤判「下載檔案不完整」重試 3 次後失敗——自動更新實際已斷。
- 修復：manifest 有精確 `apkSizeBytes` 時以大小+SHA-256 為準、
  不套下限；下限只用於無大小資訊的舊 manifest 並降至 10MiB。
  下載畫面總大小/百分比改用 manifest 大小（刪寫死「約 100 MB」，
  無 Content-Length 也能顯示真實百分比）。
- 閘門：`pack_preflight.py` 新增 MinApkBytes <=16MiB 檢查；
  `verify_apk_package.py` 新增 `--min-size-bytes`。
- 驗證：update_integrity_test 全 PASS（新增 slim-v66-size 以
  32,102,812B 精確大小+雜湊通過、manifest-size-authoritative）；
  pack_preflight_test 全 PASS（含 50MiB 回歸案例）；
  verify_apk_package_test 全 PASS；check_csharp PASS。
  v66 APK 以 --min-size-bytes 52428800 驗證正確 FAIL（證明閘門有效）。
- **發布注意（過渡包）**：已安裝的 v65/v66 內含舊 50MiB 下限，
  v67 若維持 ~32MB，舊用戶遊戲內仍裝不進修復版。v67 必須做
  >50MiB 過渡包（例如暫時內建 audio/map 資產，發布前以
  `verify_apk_package.py <apk> --min-size-bytes 52428800` 驗證），
  或請使用者手動下載安裝 v67 一次；v68 起可再瘦身。
  未打包、未發布；真機更新流程未驗證。

## 12:33 輪次：過渡包閘門補強（修正「v68 再瘦身」假設）
- 修正上節假設：跳過 v67 的 v65/v66 用戶會被直接提示最新版，
  若 v68 瘦回 ~32MB，落後用戶仍裝不進去。故 v67 起每一版都須
  >50MiB（雙架構），直到有分段升級機制（依客戶端版號給不同
  manifest）為止；不能只過渡一版。
- `verify_publish_manifest.py` 新增舊版下限閘門：versionCode>=67
  且 apkSizeBytes 缺失或 <=50MiB 即 FAIL（publish_cloudflare
  preflight 已接此 verify，發布路徑自動生效）。測試 18/18 PASS
  （含 v67 瘦身 FAIL、v68 瘦身 FAIL、過渡包 PASS）。
- `verify_apk_package.py` 新增 `--allow-x86-64` 雙架構模式：
  原閘門一律禁止 x86_64，會誤擋刻意雙架構的過渡包；新模式
  允許且要求 x86_64 libil2cpp/libunity 齊全，32 位元 x86 仍
  禁止。測試 17/17 PASS；v66 包以過渡參數驗證正確 FAIL
  （大小不足+缺 x86_64 庫），arm64 預設模式仍 PASS。
- `pack_apk_v67.sh`：修正過時前置註解（67/7.6、雙架構勿設
  arm64-only），結尾接上 verify_apk_package 雙架構+下限閘門。
- 本輪未打包未發布（主對話 Android 匯出進行中）；真機未驗證。
