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
