# v74（開發中，未打包）：車輛行人複查

## 20:22 輪次：稽核車輛/行人，修 7 項真缺陷；授權失效擋建置

稽核範圍：NPC 汽機車/行人模型與碰撞尺寸一致性、生成/回收、
行人穿越與行人道行為、車道偏移幾何、被撞後果、玩家公車互動。
以下缺陷皆以數字證明，非美術微調。

### 找到並修正的缺陷
1. **穿越行人幾何錯誤（最嚴重）**：舊版以號誌燈桿位置（路口
   近側右角，橫向距中心線半寬+0.9m）為中心軸向 ±6.5m 穿越。
   15m 路桿橫向 8.4m，端點分別在距中心線 1.9m（仍在車道內）
   與 14.9m（街廓/建築內），行人走到路中就消失、起點埋在
   建築裡。改：SignalSpot 增登記 Node/CrossCenter（斑馬線帶
   中心，與繪製公式同源）/StopPos（繪製停止線）/HalfWidth，
   穿越沿斑馬線垂直臂方向至兩側人行道（半寬+1.2m）。
2. **車流停止位置錯誤**：舊版以燈桿投影 −7m 為停止目標，
   車頭停在繪製停止線前約 4.4m，隊伍異常後退；且對面臂的
   停止線也會讓已進入路口的車在路口中央減速。改：gap=車頭
   距繪製停止線（StopPos 投影 − 半長），且只對接近該臂
   （行進 ≈ −Dir）的車輛生效。
3. **碰撞尺寸小於視覺模型**：公車舊 1.27/5.4 vs 窗柱外緣
   1.305/保險桿 5.61（短少 0.21m）；機車舊 0.28/0.85 vs
   騎士手臂 0.365/車輪 0.98（短少 0.13m）；汽車車輪 0.93/
   燈具 2.27、行人手臂 0.375 亦略大於舊值。撞擊觸發前視覺
   已重疊。改：尺寸集中至 CollisionLogic 常數（公車
   1.31/5.62、汽車 0.93/2.27、機車 0.37/0.98、行人 r0.38），
   BusController/TrafficManager/NpcBehaviorLogic 共用；
   後照鏡外緣 ±1.56 不入碰撞（可折疊近似，誠實標註）。
   機車鑽車偏移 0.85→0.75，避免外緣 5.07 壓人行道行人
   碰撞圓（5.4−0.38=5.02），新外緣 4.97。
4. **玩家擋道不帶公車速度**：v73 等減速曲線目標為絕對速度，
   公車 10m/s 行駛時 NPC 平衡點落在中心距約 25m
   （room=10²/(2·3.12)=16m），永遠跟不上、車流在公車後方
   異常拉開。改：target=leaderSpeed+sqrt(2·a·room)
   （leader 為公車沿本車方向速度，迎面為負提早停等），
   TrafficManager 以位置差估公車速度向量。
5. **跟車忽略被撞橫移/鑽車**：跟車/排隊/重生淨空舊版只比
   名義車道差 >0.6m。機車被撞橫移 1.3m 至 2.55m 與汽車
   車道 1.9 差 0.65m 被判不同車道，但半寬和 1.30m 實際
   重疊，後車直行穿入。改：EffectiveLane（車道+鑽車+
   Sign×橫移）+ LaneOverlap（差 < 半寬和+0.2m）。
6. **行人道避讓同向外移**：舊版避讓量恆正值，同側對向兩人
   一起往外移、相對位置不變，仍正面重疊穿過。改靠右通行
   帶號 Avoid=Side×Sign×量（上限 0.38m，兩人分離 0.76m
   ≈ 行人寬和 0.75m，內側者 5.02m 不壓鑽車機車外緣）。
7. **回收/重生殘留與重疊**：車輛重生未清 Shove/StunTimer/
   煞車燈，被撞車輛在新位置帶橫移/停等憑空出現，朝向
   slerp 期間車身斜置；行人道行人重生無淨空檢查可與既有
   行人重疊；多名穿越者可共用同一路口同點同行。改：重生
   全重置+朝向吸附、行人重生同側淨空 ≥4m（IsPedSpawnClear）、
   穿越者排除 25m 內已佔路口並偏好玩家前方。

### 查過無缺陷（記錄）
- 初始佈置車輛/行人偏移無重疊；車輛數量上限固定池
  （汽車 8/機車 6/行人 6+4）無成長洩漏；離屏回收範圍
  與重生偏移相容（同向後方重生 −60~−130 在 BehindRange
  150 內、前方 120~260 在 AheadRange 280 內）。
- 公車/機車並行淨空：公車右緣 3.21 vs 機車左緣 3.48；
  對向汽車中心距 3.8 > 半寬和 1.86。
- 行人被撞倒地/回收、車輛被撞停等分級後果接線完整；
  公車靜止不觸發行人撞擊、倒車撞擊以絕對值分級正確。
- 已知近似未改（需 path 路寬資料）：NPC 固定車道偏移
  1.9/3.85 與行人道 5.4m 對 15m 主幹道斷面（車道中心
  2.35/5.45）不完全對齊，RoadSectionLogic.NpcLaneOffset
  已備、待 path 帶路寬後接線；NPC 不與穿越行人碰撞
  （靠號誌相位分離，穿越時臂相位紅燈、車流停於停止線）。

### 驗證
- npc_behavior_test 53/53 PASS（新增有效車道/橫向重疊/
  靠右避讓/跟隨行駛公車/行人重生淨空等檢查）；
  collision_test 35/35 PASS（新增尺寸涵蓋模型外廓與
  車道淨空檢查）。
- compile_check PASS（38 檔）；Roslyn 擴充編譯
  Core+Content+MapStreaming+Routes+NPC+Vehicles
  （除 DriveInput/CameraRig 需 InputSystem）51 檔 PASS；
  check_csharp PASS。
- 七檔已同步 ~/unity-build；新增 tools/run_selftest_shots_v74.sh
  與 run_crashtest_v74.sh。
- 卡點：Linux player 建置兩次 exit 198
  `No valid Unity Editor license found`（entitlement 404，
  與先前同型、曾自行恢復），依規不重試第三次。
  自測截圖/crashtest 未跑、未升版、未打包、未上傳 GitHub。
- 真機未驗證，穿越行人新幾何/停止位置/跟隨手感未親檢，
  不宣稱通過。
- 下一步：授權恢復後 Linux 建置 → run_selftest_shots_v74.sh
  + run_crashtest_v74.sh → 升版 74/8.3 → Android 匯出
  （unset proxy）→ pack_apk_v74.sh → release_dual_package.sh
  74 → GitHub Release v74 雙包 → 發布 version.json
  （Cloudflare + GitHub main）→ v75 公車內部精緻化。

## 20:33 輪次：授權恢復，Linux 自測 + v74 雙包打包
- Unity 授權已恢復；Linux player 建置 Succeeded errors=0。
  自測截圖 Builds/selftest-v74/（menu/driving/interior/metro，
  tiles=9、FareTest PASS、廣播 r04_next 播放）；crashtest PASS
  （vehHits=1 severity=3、pedHits=1 severity=2）。driving 截圖
  目視正常（83 起站、導航/小地圖/HUD 無異常）。
- 升版 74/8.3（UpdateChecker 同步建置副本）；新增
  tools/pack_apk_v74.sh（由 v73 改版號）。
- Android 匯出（unset proxy）Succeeded errors=0；
  pack_apk_v74.sh universal 61,430,648B sha256 bbf9d501…
  （雙架構 >50MiB、無內建資產閘門 PASS）。
- release_dual_package.sh 74 成功：slim 32,176,540B
  sha256 6563dba4…，新鮮度+閘門 PASS，雙包 manifest 已產生
  （頂層 universal + apkVariants[slim min=68]）。
- 發布進行中：GitHub Release v74 雙包上傳（瀏覽器）→ 確認
  可下載 → 發布 version.json（Cloudflare + GitHub main）。
- 真機安裝/更新與穿越行人/停止位置實玩未驗證，不宣稱通過。
