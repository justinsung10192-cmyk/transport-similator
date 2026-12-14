# v44 catalog/權益接線（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 新增 `Content/CatalogLogic.cs`（純邏輯、無 UnityEngine 依賴）：
  - `ParseCatalog`：壞條目逐筆記錄問題並跳過（非物件/無 id），整份壞 JSON
    回空清單；catalogVersion 高於支援版（1）警告但 best-effort 解析。
  - `ParseEntitlements`：`{"entitlements":[...]}` 或裸陣列，去空白/去重/
    忽略非字串；壞 JSON 回空集合（付費包 BLOCKED，寧可不下載不誤放行）。
    商店驗證（Platform 層）之後寫入 persistentDataPath/entitlements.json 同格式。
  - `CatalogUrlFor`：由 version.json 端點推導同目錄 catalog.json
    （含 query 保留；KSIM_VERSION_URL 自測覆寫時自動跟隨）。
  - `BuiltInPacks`：內建五包（與 update/catalog.json 一致），規劃器才知道
    DLC 的內建依賴已滿足。
- 接線（啟動流程）：`DataPackManager.CheckCatalog` 於資料包檢查前抓
  catalog、註冊內建包、讀本機權益、`ContentRegistry.PlanUpdate` 規劃並
  log 每包判定（[Catalog] PLAN/DONE）；離線/失敗靜默跳過。
  下載執行尚未接線——map/audio 仍走 dataPacks 路徑，避免雙路徑重複下載；
  DLC 包下載執行（複用 v42 原子安裝）屬下一階段。
  appVersionCode 由 GameRoot 傳入（Content 不反向依賴 UI）。
- `ContentRegistry.ParseCatalog` 改委派 CatalogLogic（問題寫 log），
  新增 `RegisterBuiltIns`。
- 版號 bump 44 / 5.3（UpdateChecker、pack/run_selftest 腳本由 v43 複製，
  diff 僅版號、bash -n 通過）。

## 驗證證據
- 新增 `tools/catalog_logic_test.py`（Mono mcs，免 Editor 授權）ALL PASS 14 項：
  正常/壞條目/未來版/壞 JSON 解析、權益三形、URL 推導三例、內建五包、
  付費 DLC 無權益 BLOCKED／有權益排下載（與 ContentPlanner 整合）。
- 回歸：content_planner_test、datapack_logic_test 皆 ALL PASS。
- check_csharp PASS（括號/asmdef/禁用 API/資料契約）。

## 卡住（沿用 v42–v43，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測截圖、Android 匯出、
  pack_apk_v44 待授權恢復。DataPackManager/GameRoot 接線僅經靜態自檢，
  未經 Unity 編譯/player 流程——授權恢復後優先驗證。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約 2026-12-16 22:32 CST
  到期，未達 24 小時換連結門檻；夜間不做授權上傳）。發布時直接發最新版
  （略過 v39–v43），含 v40 卡 0% 修復、v41 資料包、v42 原子安裝、
  v43 規劃硬化、v44 catalog 接線；上傳 APK + map/audio 資料包後
  publish_update.sh 44 5.3 <apkUrl> <notes>（MAP_PACK_URL/AUDIO_PACK_URL 注入）。

## 誠實標註 / 未驗證
- v44 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播發聲皆未驗證。
- catalog 規劃目前只 log 不下載；權益檔無商店來源（手動放置才有效）。
