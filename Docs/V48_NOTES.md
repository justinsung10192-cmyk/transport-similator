# v48 tier 化明細密度（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 建築明細每 tile 上限依品質級分級（v47 明示的下一階段）：
  `BuildingTemplateLibrary.CapsFor(tier)` 單一來源，規劃與
  `TileMeshBuilder` 實際生成共用同一張表。
  - Low：騎樓32/女兒牆35/水塔22/鐵皮19/樓梯間22
  - Medium：騎樓34/女兒牆42/水塔30/鐵皮27/樓梯間30
  - High/Ultra：維持 v47 全量 36/50/36/32/36
  - 取捨：街景可見的騎樓少砍，地面視角少見的屋頂明細多砍；
    上限仍是先到先得截斷（feature 順序），非均勻稀疏化。
- `AssetEntry.LodInstanceCounts`（v48）：每級規劃實例數，
  null 時各級用 InstanceCount（舊資產行為不變），短陣列取
  最後值，任一級負數預算守門 fail-closed。
  `PerformanceBudget` 改以 `InstancesForTier(tier)` 計量，
  降級建議（SuggestedTier）因此真正反映明細密度差異。
- 明細五類規劃條目以 LodInstanceCounts 表達每級上界
  （CapsFor × 分塊數）；InstanceCount 維持 High 全量上界。
- TileMeshBuilder：移除 const 上限，Build 時依
  `ContentRegistry.CurrentTier`（GameRoot.BuildUi 在地圖串流
  前已設定）把 Caps 寫入 TileBudget，生成迴圈只讀 budget。
- 版號 bump 48 / 5.7（UpdateChecker、pack/run_selftest 腳本
  由 v47 複製，diff 僅版號、bash -n 通過）。

## 守門結果（規劃上界，非實際同屏面數）
- Low（半徑2）：282,753 < 預算 350,000（餘裕約 6.7 萬）。
- Medium（半徑3）：658,336 < 預算 700,000（餘裕約 4.2 萬）。
- High（半徑3）：757,316 < 預算 1,500,000。
- 餘裕刻意保留給尚未註冊進守門的樹/招牌/NPC 等資產；
  降級探測驗證：Medium 資產集壓 600,000 預算時建議降 Low
  （上界 541,912）可回預算內。

## 驗證證據
- building_template_test ALL PASS 9 項（新增 tier-detail-density
  降級建議/單調/全量對照、per-tier-instance-counts 依級計量/
  短陣列/負數 fail-closed；planning-totals 更新為新上界）。
- 回歸：performance_budget_test、catalog_logic_test、
  content_planner_test、datapack_logic_test 皆 ALL PASS；
  check_csharp PASS（54 檔、資料契約 83 去46/返45、紅線 25/25）。

## 卡住（沿用 v42–v47，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測截圖、
  Android 匯出、pack_apk_v48 待授權恢復。TileMeshBuilder
  接線僅經靜態自檢，未經 Unity 編譯/player 流程。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約
  2026-12-16 22:32 CST 到期，距今逾 24 小時，未達換連結
  門檻；夜間不做授權上傳）。發布時直接發最新版（略過
  v39–v47），含 v40 卡 0% 修復至 v48 明細密度分級；
  上傳 APK + map/audio 資料包後
  publish_update.sh 48 5.7 <apkUrl> <notes>
  （MAP_PACK_URL/AUDIO_PACK_URL 注入）。

## 誠實標註 / 未驗證
- v48 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播發聲
  皆未驗證。明細密度分佈（先到先得截斷的視覺效果）
  未經截圖/真機驗證；預算數字未經真機 profiling 校準。
- 下一階段候選：樹/招牌/NPC 資產註冊進守門（吃掉餘裕前
  先量測）、Platform 商店權益來源。
