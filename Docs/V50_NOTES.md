# v50 樹冠 LOD 段數分級（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 樹冠段數 tier 化（v49 明示的下一階段）：單一來源
  `BuildingTemplateLibrary.TreeCanopySegmentsFor`——
  Low 5 / Medium 6 / High 7（維持 v49）/ Ultra 9 段；
  樹幹維持 5 段。面數公式 `TreeTrianglesFor` =
  樹穴 2 + 樹幹 15 + 樹冠 10×段數
  （67 / 77 / 87 / 107），`TreeTriangles()` 保留 High 相容。
- 規劃與生成共用同一張表：`PlanningAssets` 的 street.tree
  改逐級 `LodTriangles`（`Procedural` 新增 lodTriangles 參數，
  其餘資產四級相同、行為不變）；`TileMeshBuilder` 經
  `TileBudget.CanopySegments`（Build 時依 CurrentTier 設定）
  實際 `AddCanopy` 減段，不再寫死 7。
- 車站特區（StationDistrictBuilder）的樹/綠丘維持原段數
  （展示區品質優先，未納入本次分級）。
- 版號 bump 50 / 5.9（UpdateChecker、pack/run_selftest 腳本
  由 v49 複製，diff 僅版號、bash -n 通過）。

## 守門結果（規劃上界，非實際同屏面數）— 三級仍超支
- Low（r2）：504,257 > 350,000（v49 的 534,257 省 30,000）。
- Medium（r3）：1,305,952 > 700,000（省 44,100）。
- High（r3）：1,674,771 > 1,500,000（7 段不變）。
- 段數分級只削減一部分；下一步仍是明細實際生成數量測
  （取代 cap×分塊上界）、infill 保留率量測與預算校準，
  不得直接調高預算宣稱通過。

## 驗證證據
- building_template_test ALL PASS 10 項（新增
  tree-canopy-lod-segments：段數/面數公式/規劃條目逐級對照；
  planning-totals 更新為 v50 上界）。
- 回歸：performance_budget_test、catalog_logic_test、
  content_planner_test、datapack_logic_test 皆 ALL PASS；
  check_csharp PASS（靜態自檢）。

## 卡住（沿用 v42–v49，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測截圖、
  Android 匯出、pack_apk_v50 待授權恢復。生成器接線僅經
  靜態自檢，未經 Unity 編譯/player 流程。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約
  2026-12-16 22:32 CST 到期，距今逾 24 小時，未達換連結
  門檻；夜間不做授權上傳）。發布時直接發最新版（略過
  v39–v49），含 v40 卡 0% 修復至 v50 樹冠 LOD；
  上傳 APK + map/audio 資料包後
  publish_update.sh 50 5.9 <apkUrl> <notes>
  （MAP_PACK_URL/AUDIO_PACK_URL 注入）。

## 誠實標註 / 未驗證
- v50 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播發聲
  皆未驗證。低段數樹冠的稜角視覺差異未經截圖/真機驗證。
- 下一階段候選：明細實際生成數量測、infill 保留率量測與
  註冊、Platform 商店權益來源。
