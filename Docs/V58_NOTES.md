# v58 地標/特區 delta 量測與註冊（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 特區 delta 量測（StationDistrictBuilder）：Wrap 首次取桶
  時記錄 baseline，LogTriangleBudget 改回報
  current-baseline 總和（特區新增面數，不含共享分桶內
  一般幾何，舊版累計分桶總量會與已註冊建築/地面重複
  計數）。單次建置期間無一般幾何交錯，差值精確。
  新增 LastDeltaTriangles/LastDeltaWhere 供校準；
  BuildOldStation/BuildHongLou 補上 delta log（此前
  只有 BuildStation 有 log）。
- 地標 delta 量測（LandmarkBuilder.DeltaTracker）：同慣例
  包裝八五/大遠百/雄女/苓雅市場/光榮碼頭，建置後 log
  deltaTris；車站/紅樓由特區自行記錄不重複包裝。
  招牌 TextMesh 文字面不在分桶，未計入。
- 新增 tools/measure_landmarks_district.py 鏡像量測並
  註冊進 BuildingTemplateLibrary 規劃集：
  - landmark.aggregate = 1,886 面（八五 180、大遠百 150、
    雄女四棟 128、苓雅市場 840、光榮碼頭 588；依現行
    MapTiles 環邊數與幾何呼叫計數，公式鏡像非實測）。
  - district.station-canopy = 209,201 面（僅
    BuildCanopyAndGreenHill 天棚+綠之丘段，固定座標
    逐迴圈鏡像：植栽 76,554、綠丘欄杆 44,022、花柱
    14,960、天棚頂/底 12,396、燈籠 9,520、fascia
    7,260、綠丘 5,264、拱肋 5,340、步道 4,768、
    觀景平台 4,069、草丘 24,880、天窗 168。花柱鏡像
    80 支 vs 查證 79 支，float 邊界個案）。
  - 兩者固定計入不隨窗口縮放（僅特定分塊，窗口未涵蓋
    實際為 0，屬上界慣例）；天棚段比照地表以每實例
    1 面註冊，避免單資產上限誤判合併分桶總量。
- 版號 bump 58 / 6.7（UpdateChecker、pack/run_selftest
  腳本由 v57 複製，diff 僅版號、bash -n 通過）。

## 守門結果（規劃上界，非實際同屏面數）— 三級仍大幅超支
- Low（r2）：1,213,215 > 350,000。
- Medium（r3）：2,549,501 > 700,000。
- High（r3）：3,270,306 > 1,500,000。
- 較 v57 各加 211,087（地標 1,886 + 天棚段 209,201）；
  預算未調高。上界含視錐外分塊、全部站點與互斥模式
  資產，預算未經真機 profiling 校準。
- 天棚段單段即 209k 面（植栽+欄杆佔 58%）：未來降面
  優先序明確（植栽密度/欄杆直柱間距 tier 化），但
  本輪只量測註冊，未改生成密度（視覺未驗證前不動）。

## 未完成（誠實標註）
- 特區其餘段（大廳/下沉廣場/南北廣場/公車站/周邊招牌/
  街道家具）與雄中紅樓三棟尚未鏡像註冊——全量鏡像
  超出單輪工作量；已備 delta log，首次建置執行後以
  log 實測值補註冊全量並校準天棚鏡像數字。
- 舊高雄車站 Meshy GLB、招牌/車輛文字面仍未註冊。

## 驗證證據
- measure_landmarks_district PASS（地標合計 1,886、
  天棚段合計 209,201，含常數防漂移斷言）。
- building_template_test ALL PASS（planning-totals 更新
  為 v58 上界、資產數 42、新增 landmark-district-
  registration 檢查）。
- 回歸：performance_budget / catalog_logic /
  content_planner / datapack_logic / update_integrity
  皆 ALL PASS；check_csharp PASS（靜態自檢）。

## 卡住（沿用 v42–v57，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測
  截圖、Android 匯出、pack_apk_v58 待授權恢復。
  delta 量測程式僅經靜態自檢，未經 Unity 編譯/player
  流程（log 數字待首次執行驗證與鏡像對照）。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約
  2026-12-16 22:32 CST 到期，距今逾 24 小時，未達
  換連結門檻；夜間不做授權上傳，本輪未動 version.json、
  未同步 GitHub）。發布時直接發最新版（略過 v39–v57），
  含 v40 卡 0% 修復至 v58 delta 量測；上傳 APK +
  map/audio 資料包後 publish_update.sh 58 6.7 <apkUrl>
  <notes>（MAP_PACK_URL/AUDIO_PACK_URL 注入；雜湊
  自動帶入）。

## 誠實標註 / 未驗證
- v58 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播
  發聲皆未驗證。地標/天棚面數為 Python 鏡像重演估計
  （float32/64 邊界個案可能差個位數至花柱級距），
  非 Unity 實測；delta log 為精確量測路徑，待建置
  執行後校準。
- 下一階段候選：以 delta log 補註冊特區全量/紅樓、
  天棚植栽與欄杆密度 tier 化、站體距離串流、
  明細實際生成數量測、Platform 商店權益來源。
