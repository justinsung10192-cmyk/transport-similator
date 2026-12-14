# v46 效能預算守門（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 新增 `Content/PerformanceBudget.cs` 純邏輯（v45 明示的下一階段候選之一）：
  以品質級預算（同屏總面數 + 單資產上限）評估已註冊資產集，
  超支回傳逐筆違規與「降到哪一級 LOD 可回預算內」建議
  （裝置預算不變、只降資產 LOD；降到底仍超支回 -1）。
- fail-closed：面數未知（管線未填 LodTriangles）或無可用 LOD 檔一律違規，
  預算無法證明成立時不宣稱通過；空資產集視為通過不誤報。
  違規輸出確定性排序（id 序 + 面數序），不依 Dictionary 迭代序。
- 預設預算（初始估計，待真機 profiling 校準）：Low 35萬/單2萬、
  Medium 70萬/單5萬、High 150萬/單12萬、Ultra 300萬/單30萬。
- 接線：`ContentRegistry.EvaluateBudget()`（超支逐筆 log 警告）+
  `GameRoot` 啟動時把裝置分級對應內容品質級
  （MobileSafe→Low、MobileHigh→Medium、Desktop→High）後評估；
  此前 CurrentTier 固定 Medium、與裝置能力脫節。
- 版號 bump 46 / 5.5（UpdateChecker、pack/run_selftest 腳本由 v45 複製，
  diff 僅版號、bash -n 通過）。

## 驗證證據
- performance_budget_test ALL PASS 8 項（預算內/總量超支建議降級/
  單資產超限/降到底仍超支/fail-closed/空集合/預設單調/確定性）。
- 回歸：catalog_logic_test ALL PASS 18 項、content_planner_test ALL PASS、
  datapack_logic_test ALL PASS、check_csharp PASS（53 檔、
  資料契約 83 去46/返45、紅線25/25）。

## 卡住（沿用 v42–v45，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測截圖、Android 匯出、
  pack_apk_v46 待授權恢復。GameRoot/ContentRegistry 接線僅經靜態自檢，
  未經 Unity 編譯/player 流程。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約 2026-12-16 22:32 CST
  到期，距今逾 24 小時，未達換連結門檻；夜間不做授權上傳）。
  發布時直接發最新版（略過 v39–v45），含 v40 卡 0% 修復、v41 資料包、
  v42 原子安裝、v43 規劃硬化、v44 catalog 接線、v45 DLC 下載執行、
  v46 效能預算守門；上傳 APK + map/audio 資料包後
  publish_update.sh 46 5.5 <apkUrl> <notes>（MAP_PACK_URL/AUDIO_PACK_URL 注入）。

## 誠實標註 / 未驗證
- v46 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播發聲皆未驗證。
- 目前尚無資產註冊進 ContentRegistry（RegisterAsset 無呼叫端），
  守門在啟動時評估空集必通過——要等建築模板庫/資產管線把
  AssetEntry 註冊進來才有實際攔截效果；預算數字未經真機校準。
- 下一階段候選：建築模板庫（註冊 AssetEntry 讓守門生效）、
  Platform 商店權益來源。
