# v45 DLC 下載執行接線（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- `DataPackManager.CheckCatalog` 由「只規劃 log」升級為實際執行（v44 明示的下一階段）：
  規劃後依拓撲序逐包下載至 `ContentPacks`，複用 v41 下載紀律（停滯中止/3 次重試/
  sha256）與 v42 原子安裝；成功逐包寫 `installed.json` 並 `ContentRegistry.MarkInstalled`。
  map/audio 仍走 dataPacks 路徑，包 id 不重疊、不重複下載。
- 執行期依賴失敗傳播：依賴包下載失敗/被跳過，被依賴者連帶 SKIP
  （`CatalogLogic.FailedDependency`，跳過者加入 failed 集遞移傳播）。
- 修正重複下載缺口：`ContentRegistry.PlanUpdate` 已安裝版本改為註冊表（內建）
  與 `ContentPacks/installed.json`（已下載 DLC）合併取最高版
  （`CatalogLogic.MergeInstalled`）；此前已下載 DLC 每次啟動都會被誤判缺失重下。
- DLC zip 契約強制化：manifest 每檔路徑須在 `<packId>/` 前綴下
  （`InstallPack` 新增 `requiredPrefix` 參數，動既有安裝前檢查、無檔案清單拒裝），
  安裝後 `ContentRegistry.ResolveFile(packId, rel)` 才找得到；map/audio 不受影響。
- `ContentRegistry.DownloadedRoot` 補 `KSIM_PERSISTENT_DIR` 自測覆寫（與 DataPackPaths 一致）。
- catalog 階段已裝 DLC 時，dataPacks 無下載的路徑不再清掉「資料包已更新」狀態文字。
- 版號 bump 45 / 5.4（UpdateChecker、pack/run_selftest 腳本由 v44 複製，diff 僅版號、bash -n 通過）。

## 驗證證據
- catalog_logic_test ALL PASS 18 項（新增 to-remote-pack / merge-installed /
  installed-dlc-not-redownloaded / failed-dependency）。
- datapack_logic_test ALL PASS 14 項（新增 DLC 前綴安裝/錯誤前綴拒裝/舊包保留）。
- 回歸：content_planner_test ALL PASS、check_csharp PASS（52 檔、資料契約 83 去46/返45、紅線25/25）。

## 卡住（沿用 v42–v44，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測截圖、Android 匯出、
  pack_apk_v45 待授權恢復。DataPackManager 執行路徑僅經靜態自檢+純邏輯測試，
  未經 Unity 編譯/player 流程——授權恢復後優先以本機 catalog 自測
  （KSIM_VERSION_URL 指向含付費/免費 DLC 的測試 catalog）驗證下載執行。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約 2026-12-16 22:32 CST
  到期，未達 24 小時換連結門檻；夜間不做授權上傳）。發布時直接發最新版
  （略過 v39–v44），含 v40 卡 0% 修復、v41 資料包、v42 原子安裝、
  v43 規劃硬化、v44 catalog 接線、v45 DLC 下載執行；上傳 APK + map/audio
  資料包後 publish_update.sh 45 5.4 <apkUrl> <notes>（MAP_PACK_URL/AUDIO_PACK_URL 注入）。

## 誠實標註 / 未驗證
- v45 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播發聲皆未驗證。
- 目前 catalog 只有內建五包（無 downloadUrl），DLC 執行路徑尚無真實遠端包可下；
  權益檔無商店來源（手動放置才有效），商店驗證屬 Platform 層待辦。
- 下一階段候選：Platform 商店權益來源、建築模板庫、效能預算守門。
