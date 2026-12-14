# v43 Content/DLC 規劃純邏輯硬化（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 新增 `Content/ContentPlanner.cs`（純邏輯、無 UnityEngine 依賴）：
  取代 `ContentRegistry.PlanUpdate` 舊實作的四個缺口——
  Dictionary 迭代順序不確定、缺依賴靜默忽略、付費包未驗權益就排下載、
  最低程式版/無效包無原因跳過。
  - 確定性拓撲排序（依賴在前，根與依賴皆 id 字典序），與輸入順序無關。
  - 同 id 重複取版本最高者；父包已最新仍補下本機缺失的依賴；
    依賴只存在於本機已安裝時視為已滿足。
  - 循環依賴、缺依賴、付費未授權、程式版過舊、無連結、sha256 格式錯誤、
    大小異常、版本異常：一律 BLOCKED 並記錄原因，被依賴者連帶封鎖，絕不排下載。
  - 每包判定寫入 decisions（DOWNLOAD/SKIP/BLOCKED + 原因），供自測與除錯。
- `ContentRegistry.PlanUpdate` 改委派 ContentPlanner，新增
  entitlements/decisions 多載；BLOCKED 判定以 LogWarning 記錄。
  行為修正：無權益清單時付費包不再排入下載（目前無呼叫端，屬架構先行）。
- `AssetEntry` LOD 選擇修正：`ResolvedTier` 先往低級、再往高級找最近可用級
  （舊版只往低找，只有 Ultra 檔的資產在 Low 裝置會消失）；
  新增 `TrianglesForTier` 供效能預算守門。
- 版號 bump 43 / 5.2（UpdateChecker、`tools/pack_apk_v43.sh`、
  `tools/run_selftest_shots_v43.sh` 由 v42 複製改版號，diff 僅版號、bash -n 通過）。

## 驗證證據
- 新增 `tools/content_planner_test.py`（Unity 內附 Mono mcs 編譯
  JsonMini+ContentPack+ContentPlanner+harness，免 Editor 授權）ALL PASS 16 項：
  拓撲順序/確定性、最新跳過、缺依賴補下與封鎖、本機依賴滿足、循環連帶封鎖、
  付費牆開關、五種無效包封鎖、重複取最高版、內建跳過但依賴照排、LOD 三種選擇。
- check_csharp PASS（51 檔、資料契約 83 去46/返45、紅線25/25、manifest 2031 分塊）。
- datapack_logic_test.py 回歸 ALL PASS 11 項（v42 原子安裝未受影響）。

## 卡住（沿用 v42，夜間禁止授權操作）
- Unity Editor 授權失效未解：本輪未嘗試建置（夜間不做授權操作），
  Linux 自測截圖、Android 匯出、pack_apk_v43 皆待授權恢復後執行。
- 發布仍待核准：update/version.json 仍為 v38（apkUrl 約 2026-12-16 22:32 CST
  到期，距本輪約 45 小時，未達 24 小時換連結門檻；夜間不做授權上傳）。
  發布時直接發最新版（略過 v39–v42，避免版號回寫），
  含 v40 卡 0% 修復、v41 資料包、v42 原子安裝、v43 規劃硬化；
  上傳 APK + map/audio 資料包後 publish_update.sh 43 5.2 <apkUrl> <notes>
  （MAP_PACK_URL/AUDIO_PACK_URL 注入）。

## 誠實標註 / 未驗證
- v43 尚未建置成 APK；ContentPlanner 僅以 Mono 獨立邏輯測試驗證，
  未經 Unity player 流程；ContentRegistry 目前無遊戲內呼叫端
  （catalog 下載/權益來源接線屬後續階段，商店驗證在 Platform 層待辦）。
- 真機下載/更新、觸控/幀率/廣播發聲皆未驗證。
