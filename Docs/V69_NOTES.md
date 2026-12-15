# v69（開發中，未打包）：馬路精細化

## 14:18 輪次：台灣道路斷面推導
- 背景查證：全 tile 路寬統計顯示路寬多為等級估計值
  （primary 15m、secondary 12m、tertiary 10m、residential 7m），
  非逐路實測；舊標線不分寬度，15m 主幹道車道虛線落在
  ±寬/4（車道中央）、12m 路無慢車道線、10m 路畫雙黃線
  但無快慢分隔，與台灣斷面不符。
- 新增 `Core/RoadSectionLogic.For(width, isMajor)` 純邏輯：
  >=14m 主幹道中央分隔島 1.6m + 每向 2 快車道（車道中心
  ±2.35/±5.45m、分隔虛線 ±3.9m）；>=11m 雙黃線 + 快車道 +
  慢車道 2.1m；>=9m 雙黃線 + 窄慢車道 1.5m；>=7m 中心
  白虛線；更窄不畫。皆為程序推導近似，非逐路查證——
  實際無分隔島的 15m 路會被畫上分隔島，待逐路資料修正。
- `TileMeshBuilder.BuildRoad` 改用斷面推導：分隔島緣石
  台階+植栽帶（兩端退縮 7m 讓路口淨空、短段不畫）、
  快慢車道分隔實線、車道分隔虛線改落正確偏移、各車道
  輪跡磨耗深色帶、路緣紅線（禁停）與黃線（臨停）交替段。
- 路口：機車待轉格補齊左右框線（舊版只有前後兩條）；
  新增來車側各車道直行方向箭頭（停止線後方、朝路口，
  位置由斷面車道中心推導）。
- 新增 `tools/compile_check.py`：Roslyn csc 免授權編譯
  Core/Content/MapStreaming 子集（35 檔），供每輪快速驗證；
  UI/App/Vehicles 仍須 Unity 建置驗證。

## 驗證
- `tools/road_section_test.py` 17/17 PASS（斷面偏移、
  內側車道不壓分隔島、慢車道容納、退縮規則）。
- `tools/compile_check.py` PASS；`tools/check_csharp.py` PASS。
- 未打包、未截圖自測、真機未驗證；分隔島與 NPC/玩家
  車道（Lane 1.9/3.1m）的實際行駛淨空待 Linux player
  截圖與實玩確認，v71 碰撞時分隔島需納入碰撞體。
- 下一步：Linux player 截圖檢視主幹道斷面（分隔島/箭頭/
  待轉格讀感）後打包 v69 雙包發布（release_dual_package.sh）。

## 14:33 輪次：升版 69/7.8 + 慢車道中心/NPC 車道對齊；Unity 授權失效擋打包
- 版本常數升 69/7.8（UpdateChecker），新增 `tools/pack_apk_v69.sh`
  （由 v68 腳本改版號）與 `tools/run_selftest_shots_v69.sh`；
  v69 三檔（RoadSectionLogic/SimMaterials/TileMeshBuilder）+
  UpdateChecker 已同步 ~/unity-build 建置副本。
- 授權卡點：Linux player 建置兩次 exit 198，
  `No valid Unity Editor license found`（entitlement 404，
  'com.unity.editor.headless' not found）；v68 建置時（同日稍早）
  授權正常，疑 Personal 授權/登入 token 失效，需使用者以
  Google 帳號在 Unity Hub 重新登入/啟用後才能截圖自測與打包。
  未打包、未發布、真機未驗證。
- 續做不需授權項目：`RoadSectionLogic` 新增
  `SlowLaneCenterOffset`（12m 路 4.75m）與
  `NpcLaneOffset(width,isMajor,scooter)`（汽車內側快車道、
  機車慢車道/外側車道，與標線同源，供 v72 車流依路寬取車道；
  現行 TrafficManager path 無路寬，仍固定 1.9/3.1m 近似未改）。
- TileMeshBuilder 慢車道加機車輪跡磨耗窄帶（0.9m）。
- 驗證：road_section_test 23/23 PASS、compile_check PASS、
  check_csharp PASS。截圖/打包待授權恢復後依序執行：
  Linux 自測截圖 → Android 匯出 → pack_apk_v69.sh →
  release_dual_package.sh 69。

## 14:48 輪次：授權恢復，Linux 自測 + v69 雙包打包
- Unity 授權已恢復（Personal entitlement 正常）；Linux player
  建置 Succeeded errors=0，自測截圖 Builds/selftest-v69/
  （menu 顯示 v7.8 (69)；driving 路緣黃線/白色邊線/中心虛線
  正常，FareTest PASS、廣播 r04_next 播放、tiles=9）。
  自測地點為窄路斷面，分隔島/待轉格/箭頭未在此畫面出現，
  主幹道斷面讀感仍待實玩/使用者電腦驗證，不宣稱通過。
- Android 匯出第一次因 proxy 環境 sdkmanager 失敗，unset
  proxy 後 Succeeded errors=0（與 pack 腳本一致，之後匯出
  指令記得先 unset proxy）。
- pack_apk_v69.sh 成功：universal 61,320,056B
  sha256 c4eb7a61…，雙架構、>50MiB、無內建資產閘門 PASS。
- release_dual_package.sh 69 成功：slim 32,115,100B
  sha256 6129c1ef…，新鮮度 PASS，雙包 manifest 已產生
  （頂層 universal + apkVariants[slim min=68]）但尚未發布；
  須兩包上 GitHub Release v69 並確認可下載後，才發布
  version.json（Cloudflare + GitHub main）。
- road_section_test 23/23、compile_check、check_csharp PASS。
- 真機未驗證。
- 發布完成（同輪）：GitHub Release v69 兩包已上傳且資產 URL
  HEAD 302 可下載；Cloudflare publish preflight PASS，
  線上 /update/version.json 已為 69/7.8 含 apkVariants[slim]，
  資料包/catalog 同批上傳 sha 逐一核對一致。v68 用戶將
  自動挑 slim（32MB），<=v67 走 universal（61MB）。
  真機安裝/更新與主幹道斷面實玩仍未驗證；下一版 v70
  交通號誌（台灣版）。
