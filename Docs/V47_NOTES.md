# v47 建築模板庫 + 實例數加權預算（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 新增 `Content/BuildingTemplateLibrary.cs` 純邏輯（v46 明示的下一階段）：
  把現行程序建築註冊為 AssetEntry，v46 效能預算守門不再評估空集合。
  - 11 種立面變體型錄（名稱與 SimMaterials variant 編號對齊）；
    幾何相同只有貼圖差異，InstanceCount=0 不重複計，
    幾何計入聚合條目 building.extruded。
  - 五類明細（騎樓/女兒牆/水塔/鐵皮加蓋/樓梯間）各一條目；
    面數由 MeshBuilder 呼叫計數公式推導（盒12面、擠出 2×邊+邊-2、
    水塔 12+30+100=142 等），非實測幀數據。
  - 明細每 tile 硬上限改為單一來源：常數移入本類，
    TileMeshBuilder 直接引用，規劃與生成不再兩處漂移。
- `AssetEntry.InstanceCount`（預設 1，舊資產行為不變）：
  預算總量改 面數×實例數，單資產上限仍看單一實例；
  0 = 僅型錄不佔預算；負數 fail-closed 違規。
  Report 新增 TotalInstances。
- 規劃實例數為上界估計（誠實標註）：建築棟數 2026-12-15 實測
  現行 MapTiles 全 2,031 分塊，載入窗口最壞棟數 r2=1,687 / r3=2,660
  （代表邊數 7，最壞窗口平均約 6.7 向上取整）；明細為
  每 tile 上限 × 分塊數（每分塊同時填滿的規劃上界，
  實際受雜湊門檻/幾何條件/視錐剔除影響只會更低）。
- 接線：`ContentRegistry.RegisterBuildingTemplates(radius)` +
  GameRoot 啟動以 StreamRadiusTiles 註冊後再 EvaluateBudget。
- 版號 bump 47 / 5.6（UpdateChecker、pack/run_selftest 腳本由 v46
  複製，diff 僅版號、bash -n 通過）。

## 守門首測結果（規劃上界，非實際同屏面數）
- Low（半徑2）：392,653 面 > 預算 350,000，上界超支約 4.3 萬。
- Medium（半徑3）：757,316 面 > 預算 700,000，上界超支約 5.7 萬。
- High（半徑3）：757,316 面 < 預算 1,500,000，預算內。
- 幾何目前不分品質級，降 LOD 建議級為 -1：下一階段應做
  tier 化明細密度（Low/Medium 依級縮放明細上限），
  或以真機 profiling 校準預算數字；兩者都不是宣稱掉幀的證據。

## 驗證證據
- building_template_test ALL PASS 7 項（型錄11/公式/最壞棟數/
  規劃總量手算對照/不重複計/加權語意/預設實例數）。
- 回歸：performance_budget_test、catalog_logic_test、
  content_planner_test、datapack_logic_test 皆 ALL PASS；
  check_csharp PASS（資料契約 83 去46/返45、紅線 25/25）。

## 卡住（沿用 v42–v46，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測截圖、
  Android 匯出、pack_apk_v47 待授權恢復。GameRoot/
  ContentRegistry/TileMeshBuilder 接線僅經靜態自檢，
  未經 Unity 編譯/player 流程。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約
  2026-12-16 22:32 CST 到期，距今逾 24 小時，未達換連結門檻；
  夜間不做授權上傳）。發布時直接發最新版（略過 v39–v46），
  含 v40 卡 0% 修復至 v47 建築模板庫；上傳 APK + map/audio
  資料包後 publish_update.sh 47 5.6 <apkUrl> <notes>
  （MAP_PACK_URL/AUDIO_PACK_URL 注入）。

## 誠實標註 / 未驗證
- v47 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播發聲皆未驗證。
- 規劃上界不是實測同屏面數；預算數字未經真機校準。
- 下一階段候選：tier 化明細密度（讓降級建議生效）、
  Platform 商店權益來源。
