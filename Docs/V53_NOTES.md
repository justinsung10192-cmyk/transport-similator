# v53 地面/綠地/水體/土地利用/軌道/站牌註冊（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 新增 `tools/measure_ground_surface.py`：重演 TileMeshBuilder
  Build 分派與 BuildLanduse/BuildRailway/BuildTransitNode 幾何
  呼叫計數（含 v38 relation 環拼接、CleanPolygon 220 點抽稀、
  苓雅公有市場/光榮碼頭地標攔截排除），全 2,031 分塊實測，
  非期望值估計。單位一律三角形（平面多邊形 n-2 面為上界，
  耳切失敗時實際更少）。
- 量測揭露：軌道全圖 196,062 面中隧道環框/高架橋墩佔
  160,140 面（約八成；隧道環框 2,865 組、高架橋墩 2,375 組），
  是此前未註冊的最大宗地表幾何。
- 環框/橋墩間距 tier 化（單一來源
  `BuildingTemplateLibrary.RailFrameSpacingFor`：Low 72m /
  Medium 54m / High·Ultra 36m），TileMeshBuilder 經
  TileBudget 讀取、BuildRailway 改收 budget；各級最壞窗口
  皆重演量測（r3 軌道：Low 34,536 / Medium 43,752 /
  High 62,292 面）。綠地/水體/土地利用為真實地理不分級。
- 六類註冊進規劃資產集：`ground.green`、`ground.water`
  （含護岸 ribbon/水道/海岸線）、`ground.landuse`、
  `rail.track`、`street.transit`（每實例 1 面）、
  `ground.plane`（全域地面 Plane 200 面 ×1）。
  r3 最壞窗口：綠地 5,862、水體 5,552、土地利用 5,046、
  站牌 13,440 面。
- 版號 bump 53 / 6.2（UpdateChecker、pack/run_selftest
  腳本由 v52 複製，diff 僅版號、bash -n 通過）。

## 守門結果（規劃上界，非實際同屏面數）— 三級仍大幅超支
- Low（r2）：910,298 > 350,000（地表六類 +45,711）。
- Medium（r3）：2,246,584 > 700,000（地表六類 +73,852）。
- High（r3）：2,967,389 > 1,500,000（地表六類 +92,392）。
- 上界含視錐外分塊與全部標線，預算未經真機 profiling
  校準；下一步是實際同屏量測/預算校準，不得調高預算宣稱通過。
- 守門至此涵蓋建築/明細/街景/補房/道路/標線/斑馬線/
  號誌/行人/地面/綠地/水體/土地利用/軌道/站牌；
  剩餘未註冊：地標/車站特區/NPC 車流/玩家載具/招牌文字面。

## 驗證證據
- building_template_test ALL PASS 12 項（新增
  ground-registration；planning-totals 更新為 v53 上界）。
- 回歸：performance_budget_test、catalog_logic_test、
  content_planner_test、datapack_logic_test 皆 ALL PASS；
  check_csharp PASS（靜態自檢）。

## 卡住（沿用 v42–v52，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測截圖、
  Android 匯出、pack_apk_v53 待授權恢復。生成器接線僅經
  靜態自檢，未經 Unity 編譯/player 流程。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約
  2026-12-16 22:32 CST 到期，距今逾 24 小時，未達換連結
  門檻；夜間不做授權上傳）。發布時直接發最新版（略過
  v39–v52），含 v40 卡 0% 修復至 v53 地表註冊；
  上傳 APK + map/audio 資料包後
  publish_update.sh 53 6.2 <apkUrl> <notes>
  （MAP_PACK_URL/AUDIO_PACK_URL 注入）。

## 誠實標註 / 未驗證
- v53 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播發聲
  皆未驗證。低級環框間距拉開的視覺差異未經截圖驗證。
- 下一階段候選：地標/車站特區註冊、明細實際生成數量測、
  Platform 商店權益來源。
