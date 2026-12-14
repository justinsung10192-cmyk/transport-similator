# v59 天棚/綠丘密度分級（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 密度分級單一來源（BuildingTemplateLibrary）：
  - RailingPostSpacingFor：特區欄杆直柱間距 Low 1.65m /
    Medium 1.10m / High·Ultra 0.55m。StationDistrictBuilder
    .Railing 全域套用（含未註冊的大廳/廣場/紅樓欄杆，
    橫桿不變）；High/Ultra 與 v58 完全相同。
  - GreenHillPlantStepScaleFor：綠之丘草丘/植栽迴圈步距
    倍率 Low 1.6 / Medium 1.3 / High·Ultra 1.0，
    BuildCanopyAndGreenHill 草丘（21/20m）與植栽
    （26/25m）兩迴圈共用。
- 天棚段逐級面數（measure_landmarks_district 鏡像重演，
  非 Unity 實測）：Low 120,712（欄杆 21,777、植栽
  27,120、草丘 9,600、觀景平台 2,539）、Medium
  144,480（27,267 / 39,528 / 14,960 / 3,049）、
  High/Ultra 209,201 不變。StationCanopyTrianglesFor +
  規劃條目 LodInstanceCounts 逐級註冊，守門依級計。
- 版號 bump 59 / 6.8（UpdateChecker、pack/run_selftest
  腳本由 v58 複製，diff 僅版號、bash -n 通過）。

## 守門結果（規劃上界，非實際同屏面數）— 三級仍大幅超支
- Low（r2）：1,124,726 > 350,000（較 v58 減 88,489）。
- Medium（r3）：2,484,780 > 700,000（減 64,721）。
- High（r3）：3,270,306 > 1,500,000（不變）。
- 預算未調高。上界含視錐外分塊、全部站點與互斥模式
  資產，預算未經真機 profiling 校準；天棚段降密只解
  特區單段，整體超支主因仍在窗口全量上界慣例。

## 驗證證據
- measure_landmarks_district PASS（含 Low/Medium/High
  三級天棚總量與常數防漂移斷言）。
- building_template_test 16 項 ALL PASS（planning-totals
  更新為 v59 上界、新增 district-density-tiering：
  柱距/步距倍率單調、High 維持 v58 值、逐級面數與
  LodInstanceCounts 對齊）。
- 回歸：performance_budget / catalog_logic /
  content_planner / datapack_logic / update_integrity
  皆 ALL PASS；check_csharp PASS（靜態自檢）。

## 卡住（沿用 v42–v58，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測
  截圖、Android 匯出、pack_apk_v59 待授權恢復。
  分級接線僅經靜態自檢，未經 Unity 編譯/player 流程；
  Low/Medium 疏密視覺差異未經截圖/真機驗證（High
  密度不變，視覺應與 v58 相同，同樣未實測）。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約
  2026-12-16 22:32 CST 到期，距今逾 24 小時，未達
  換連結門檻；夜間不做授權上傳，本輪未動 version.json、
  未同步 GitHub）。發布時直接發最新版（略過 v39–v58），
  含 v40 卡 0% 修復至 v59 天棚分級；上傳 APK +
  map/audio 資料包後 publish_update.sh 59 6.8 <apkUrl>
  <notes>（MAP_PACK_URL/AUDIO_PACK_URL 注入；雜湊
  自動帶入）。

## 誠實標註 / 未驗證
- v59 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播
  發聲皆未驗證。天棚逐級面數為 Python 鏡像重演估計
  （float32/64 邊界個案可能差個位數），非 Unity 實測；
  v58 delta log 為精確量測路徑，待建置執行後校準
  （校準時注意 CurrentTier 影響期望值）。
- 下一階段候選：以 delta log 補註冊特區全量/紅樓、
  站體距離串流、明細實際生成數量測、Platform 商店
  權益來源、Low/Medium 天棚截圖對照（授權恢復後）。
