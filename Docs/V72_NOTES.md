# v72（開發中，未打包）：NPC 行為複雜化

## 17:48 輪次：駕駛/行人性格 + 跟車/黃燈/鑽車/避讓接線；授權失效擋建置
- 新增 `Core/NpcBehaviorLogic` 純邏輯：駕駛性格（謹慎/一般/
  積極 30/50/20）決定巡航倍率、期望跟車間距（靜止間距+
  速度×時距，機車較小）、加減速、綠燈起步反應+排隊波傳遞、
  黃燈決策（謹慎願強煞停下、積極只在能輕踩時停、越線續行）；
  跟車目標速度含相對接近速度預判提前收油；機車紅燈鑽車
  （車陣停滯且距停止線 4–60m 時沿外側低速前進、近線停等、
  車陣動起來停止鑽車）；行人性格步速/路緣張望猶豫、穿越中
  車輛逼近反應（剛起步退回、已深入加速、中段依性格）、
  行人道對向避讓偏移。參數為行為近似、非實測統計。
- `TrafficManager` 接線：每車性格（重生重抽）、期望間距跟車
  取代固定 14m 規則、黃燈性格決策取代固定 8m 規則、綠燈
  起步波（曾停等者依性格+前方排隊數延遲）、機車鑽車（含
  橫向偏移平滑、玩家擋道/被撞停等時不鑽）、加減速依性格。
- `PedestrianManager` 接線：行人性格步速、穿越前路緣張望
  （身體小幅轉向近似左右看，綠燈不足重置）、穿越中玩家公車
  逼近（ETA 估算）退回路緣或加速通過、行人道對向避讓。
- 驗證：`tools/npc_behavior_test.py` 30/30 PASS；
  compile_check PASS（38 檔）；Roslyn 擴充編譯
  Core+Content+MapStreaming+Routes+NPC 47 檔 PASS；
  check_csharp PASS。
- 卡點：Linux player 建置兩次 exit 198
  `No valid Unity Editor license found`（entitlement 404，
  與 14:33/15:33 同型、曾自行恢復）。三檔已同步
  ~/unity-build；未升版、未打包、未截圖、真機未驗證，
  NPC 新行為手感/讀感未親檢，不宣稱通過。
- 下一步：授權恢復後 Linux 自測（run_selftest_shots_v72.sh）
  + crashtest 回歸 → 升版 72/8.1 → Android 匯出（unset
  proxy）→ pack_apk_v72.sh → release_dual_package.sh 72 →
  GitHub Release v72 雙包 → 發布 version.json。

## 18:03 輪次：授權恢復，自測 PASS + 撞擊回歸修復 + 升版打包
- Unity 授權已恢復；Linux player 建置 Succeeded errors=0；
  自測截圖 Builds/selftest-v72/（driving 車流/行人正常、
  FareTest PASS、廣播播放、無 Exception）。
- 撞擊回歸初跑 FAIL（行人未撞上）：查出兩個真問題——
  (1) 機車車道偏移 3.1m 落在公車車體範圍內（右車道中心
  1.9+半寬1.27=邊緣3.17m），並行 OBB 推擠持續把公車
  推離車道；改為 3.85m（鑽車時 +0.85 至 4.7m，近慢車道
  中心）。(2) 隨機 NPC 車流干擾自測確定性（停等車輛反覆
  被撞 12 次）；撞擊自測加車流隔離（只保留測試車）與
  測試行人凍結，另加行人碰撞掃掠取樣（前幀/中點/本幀）
  防低幀率高速穿透。
- 修復後 crashtest PASS：車輛 hits=1 severity=3
  （closing 5.0，車速 4.6→0.8）、行人 hits=1 severity=2
  （3.8m/s，倒地 6s，車速→1.2），無 Exception。
  npc_behavior_test/collision_test/compile_check/
  check_csharp 全 PASS。
- 升版 72/8.1，Android 匯出 Succeeded errors=0（unset
  proxy）；pack_apk_v72.sh：universal 61,422,456B
  sha256 be486b96…，雙架構 >50MiB 閘門 PASS；
  release_dual_package.sh 72 8.1：slim 32,168,348B
  sha256 ed0336a1…，新鮮度 PASS，雙包 manifest 已產生。
- 發布順序進行中：GitHub Release v72 雙包上傳 → 確認
  可下載 → 才發布 version.json（Cloudflare + GitHub
  main）。真機安裝/更新與 NPC 行為手感仍未驗證。
- 發布完成（同輪）：GitHub Release v72 雙資產已上傳
  （頁面 sha256 與本機一致、HEAD 302 可下載）；Cloudflare
  manifest 已發布，線上 /update/version.json 為 72/8.1
  且與本機逐位元一致，verify_publish_manifest --live
  PASS（publish_cloudflare.py 全流程在 unset proxy 下
  卡住逾時，改以其 upload_file 直接 KV 上傳 catalog→
  version.json）。真機安裝/更新與 NPC 行為手感仍未驗證；
  下一版 v73 整體交通複查。
