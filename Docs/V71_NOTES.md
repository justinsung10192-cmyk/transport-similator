# v71（開發中，未打包）：車輛碰撞及行人碰撞

## 16:33 輪次：OBB 碰撞核心 + NPC 車輛/行人後果接線
- 背景：舊版只有建築 AABB 雙圓推擠（且貼牆每幀速度×0.35
  會黏死）；NPC 車流/行人與玩家完全不碰撞（可穿車/穿人）。
- 新增 `Core/CollisionLogic` 純邏輯：xz 平面 OBB SAT 重疊
  + 最小穿透向量、圓-OBB（行人，含圓心在盒內推出）、
  法線相對接近速度、撞擊分級（擦碰/輕微/中度/嚴重）、
  公車/NPC 速度保留率、NPC 停等秒數、行人倒地秒數。
  保留率為遊戲近似，非事故重建。
- `CollisionWorld` 新增動態註冊表：NPC 車輛/行人快照 +
  OnVehicleHit/OnPedestrianHit callback。
- `BusController`：公車 OBB（半寬1.27/半長5.4m 近似）對
  NPC 車輛推擠+依分級減速（0.5s 冷卻防黏死）、行人圓
  （r=0.35）碰撞減速；撞擊計數/最近分級公開供 HUD/評分
  後續使用；建築碰撞減速同步加冷卻。
- `TrafficManager`：每幀發布碰撞快照（汽車半寬0.89/半長
  2.23、機車0.28/0.85）；被撞依分級減速/停等（0.6/2/4s）
  /橫向推開後緩慢回車道；玩家公車擋在前方同車道 16m 內
  時 NPC 減速停等，不再穿車。
- `PedestrianManager`：發布行人快照；被撞倒地（依車速
  2/6/10s，躺倒姿態近似、非傷害模擬），計時後回收重生；
  公車靜止（<0.3m/s）不觸發（行人自行繞行近似）。

## 驗證
- `tools/collision_test.py` 29/29 PASS（軸向、追撞/側擦/
  對向/橫切 MTV、推擠後分離、行人圓、接近速度、分級單調）。
- `tools/compile_check.py` PASS（37 檔）；`check_csharp.py` PASS。
- 五檔同步 ~/unity-build，Linux player 建置 Succeeded
  errors=0；自測截圖 Builds/selftest-v71/（driving tiles=9、
  廣播播放、車流/行人生成與首幀更新正常、無 Exception）。
  自測未實際撞擊，碰撞手感/後果未親檢，不宣稱通過。
- 未升版、未打包、真機未驗證。下一步：撞擊自測模式
  （自動駕駛撞前方 NPC 車/穿越行人，log 驗證分級與後果）
  後升版 71 打包發布；路緣/分隔島碰撞仍待補（v69 註記）。

## 16:53 輪次：撞擊自測 PASS + 升版 71/8.0 雙包打包
- 新增 `-crashtest` 自測模式（GameRoot.CrashTestIfRequested）：
  自動駕駛直行追撞前方 16m 停等 NPC 汽車（TrafficManager
  PlaceTestVehicleAhead 自測掛鉤），重置回起站後撞擊前方
  11m 車道內靜止行人（PedestrianManager
  PlaceTestPedestrianAhead）；以撞擊計數/分級/撞後減速
  判定 PASS/FAIL，腳本 tools/run_crashtest_v71.sh，
  截圖 Builds/crashtest-v71/。
- 順修兩個既有問題：(1) 公車出生在 path 中心線、與對向
  車道（-1.9m）幾何重疊，靜止等候時對向車會撞上出生點
  → 出生改靠右車道 +1.9m（與 NPC Lane 同源）；
  (2) CleanupTrip 漏銷毀 PedestrianManager，換路線殘留
  舊行人管理器與新管理器競寫碰撞快照 → 補銷毀。
- 驗證：collision_test 29/29、compile_check（37 檔）、
  check_csharp PASS；Linux player 建置 Succeeded errors=0；
  實撞自測 PASS：車輛 hits=1 severity=2（closing 4.9m/s，
  車速 4.5→2.2m/s，NPC 被撞 log 正常）、行人 hits=1
  severity=2（3.8m/s，倒地 6s log 正常，車速→1.2m/s），
  無 Exception。截圖親檢：右車道行駛、被撞車輛在正前方；
  行人截圖幀疑似軟體渲染延遲（仍站立、HUD 顯示撞前
  速度），倒地姿態以 log 為據、不以截圖宣稱。
- 升版 71/8.0（UpdateChecker），新增 tools/pack_apk_v71.sh；
  Android 匯出 Succeeded errors=0（unset proxy）；
  pack 成功：universal 61,418,360B sha256 af6b0c20…，
  雙架構、>50MiB、無內建資產閘門 PASS（libil2cpp 雙
  ABI 重編）；release_dual_package.sh 71 8.0 成功：
  slim 32,168,348B sha256 9c5b000e…，新鮮度 PASS，
  雙包 manifest 已產生但尚未發布。
- 發布順序（進行中）：GitHub Release v71 雙包上傳 →
  確認兩資產可下載 → 才發布 version.json（Cloudflare
  + GitHub main）。真機安裝/更新與碰撞手感仍未驗證；
  路緣/分隔島碰撞仍待補（v73 整體交通複查時評估）。
