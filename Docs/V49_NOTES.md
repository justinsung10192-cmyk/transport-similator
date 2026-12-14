# v49 街景資產註冊進效能守門（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 樹/路燈/停放車/招牌/行人註冊進 `PlanningAssets`（v48 明示的
  下一階段），守門第一次看到接近完整的規劃總量：
  - 面數公式推導：樹 87（樹穴2+5段幹15+7段冠70）、路燈 51、
    停放車上界 84（汽車7盒；機車2盒）、招牌 94（Unity Cylinder
    約80估計+燈箱12+字quad2）、行人 852（7盒+Sphere約768估計）。
  - 實例數：依生成規則以現行 2,031 分塊道路長度估計最壞窗口
    （新工具 `tools/measure_street_assets.py`，期望值估計非實測
    生成數）：r2 樹3000/燈2000/停放1069/招牌351；
    r3 樹5880/燈3901/停放1693/招牌598。行人全域固定 10。
  - infill 補房保留率未量測，尚未註冊（誠實標註）。
- 街景每 tile 上限 tier 化 `StreetCapsFor`（單一來源）：
  Low 樹60/燈40/停放45/招牌21、Medium 90/60/68/32、
  High/Ultra 全量 120/80/90/42。`TileMeshBuilder`（經
  TileBudget.Street）與 `ShopSignBuilder` 實際生成改讀同一張表，
  移除各自的 const 上限。規劃每級實例數依上限比例縮放
  （上限綁定近似；樹/燈在密集窗口確實打滿上限）。
- 版號 bump 49 / 5.8（UpdateChecker、pack/run_selftest 腳本
  由 v48 複製，diff 僅版號、bash -n 通過）。

## 守門結果（規劃上界，非實際同屏面數）— 三級皆超支
- Low（r2）：534,257 > 預算 350,000。
- Medium（r3）：1,350,052 > 預算 700,000。
- High（r3）：1,674,771 > 預算 1,500,000。
- 這是守門的真實訊號，不是回歸：v48 前街景未註冊，總量被低估。
  上界含視錐外分塊、先到先得截斷與汽車上界等保守成分，
  預算亦為未經真機 profiling 的初始值。下一步：量測明細實際
  生成數（取代 cap×分塊）、樹冠 LOD 段數分級、預算校準；
  不得直接調高預算宣稱通過。

## 驗證證據
- building_template_test ALL PASS 9 項（planning-totals 更新為
  v49 超支總量、街景上限單調/全量對照、面數公式、未量測半徑
  null、資產數 22 與 Medium 總實例數對照）。
- 回歸：performance_budget_test、catalog_logic_test、
  content_planner_test、datapack_logic_test 皆 ALL PASS；
  check_csharp PASS（靜態自檢）。
- measure_street_assets.py 實跑輸出與註冊表數字一致。

## 卡住（沿用 v42–v48，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測截圖、
  Android 匯出、pack_apk_v49 待授權恢復。生成器接線僅經
  靜態自檢，未經 Unity 編譯/player 流程。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約
  2026-12-16 22:32 CST 到期，距今逾 24 小時，未達換連結
  門檻；夜間不做授權上傳）。發布時直接發最新版（略過
  v39–v48），含 v40 卡 0% 修復至 v49 街景守門；
  上傳 APK + map/audio 資料包後
  publish_update.sh 49 5.8 <apkUrl> <notes>
  （MAP_PACK_URL/AUDIO_PACK_URL 注入）。

## 誠實標註 / 未驗證
- v49 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播發聲
  皆未驗證。街景密度分級的視覺效果（先到先得截斷）未經
  截圖/真機驗證；招牌/行人 primitive 面數為估計。
- 下一階段候選：明細實際生成數量測、樹冠 LOD 段數分級、
  infill 保留率量測與註冊、Platform 商店權益來源。
