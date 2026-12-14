# v54 NPC 車流/玩家載具註冊（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 新增 `tools/measure_vehicles.py`：靜態清點 TrafficManager
  BuildCar/BuildScooter 與 VehicleModelBuilder BuildBus/
  BuildMetro/BuildMetroCar 的 Box/Cylinder/Sphere 呼叫與
  迴圈倍率，含呼叫點計數/固定數斷言防原始碼漂移
  （本輪斷言即抓到圓柱呼叫點漏算 1 處並修正）。
- 清點結果（Cube=12 面；Cylinder/Sphere 沿用既有估計
  80/768 面，未實測；TextMesh 文字面未計）：
  - NPC 汽車 11 盒 = 132 面 ×8；NPC 機車 12 盒+頭球
    = 912 面 ×6（機車頭球佔其面數約八成）。
  - 玩家公車 118 盒 + 11 圓柱 = 2,296 面 ×1。
  - 玩家捷運 344 盒 = 4,128 面 ×1（3 節車廂 172 +
    內裝/隧道殼 172；隧道殼僅地下顯示）。
- 四類註冊進規劃資產集：`npc.car`、`npc.scooter`、
  `player.bus`、`player.metro`（全域固定數，不隨窗口
  縮放）。公車/捷運模式互斥、車流僅公車模式，規劃
  同時計入為高估上界（+12,952 面），非同屏實測。
- 版號 bump 54 / 6.3（UpdateChecker、pack/run_selftest
  腳本由 v53 複製，diff 僅版號、bash -n 通過）。

## 守門結果（規劃上界，非實際同屏面數）— 三級仍大幅超支
- Low（r2）：923,250 > 350,000（車流/載具 +12,952）。
- Medium（r3）：2,259,536 > 700,000。
- High（r3）：2,980,341 > 1,500,000。
- 上界含視錐外分塊、全部標線與互斥模式載具，預算未經
  真機 profiling 校準；下一步是實際同屏量測/預算校準，
  不得調高預算宣稱通過。
- 守門至此涵蓋建築/明細/街景/補房/道路/標線/斑馬線/
  號誌/行人/地面/綠地/水體/土地利用/軌道/站牌/車流/
  玩家載具；剩餘未註冊：地標/車站特區/乘客（NpcAgent）/
  站牌站柱（StopSignBuilder）/招牌與車輛文字面。

## 驗證證據
- measure_vehicles.py 執行通過（四類面數與總和 12,952）。
- building_template_test ALL PASS 13 項（新增
  vehicle-registration；planning-totals 更新為 v54 上界）。
- 回歸：performance_budget_test、catalog_logic_test、
  content_planner_test、datapack_logic_test 皆 ALL PASS；
  check_csharp PASS（靜態自檢）。

## 卡住（沿用 v42–v53，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測截圖、
  Android 匯出、pack_apk_v54 待授權恢復。生成器接線僅經
  靜態自檢，未經 Unity 編譯/player 流程。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約
  2026-12-16 22:32 CST 到期，距今逾 24 小時，未達換連結
  門檻；夜間不做授權上傳）。發布時直接發最新版（略過
  v39–v53），含 v40 卡 0% 修復至 v54 車流/載具註冊；
  上傳 APK + map/audio 資料包後
  publish_update.sh 54 6.3 <apkUrl> <notes>
  （MAP_PACK_URL/AUDIO_PACK_URL 注入）。

## 誠實標註 / 未驗證
- v54 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播發聲
  皆未驗證。Cylinder/Sphere primitive 面數為估計未實測。
- 下一階段候選：地標/車站特區註冊、乘客/站柱註冊、
  明細實際生成數量測、Platform 商店權益來源。
