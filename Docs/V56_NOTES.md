# v56 乘客/站牌/站體註冊＋候車窗口清理（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 修復候車乘客累積：`NpcManager.Tick` 新增
  `PruneWaitingBehind`，只保留目標站前一站起的候車者。
  先前過站未停的候車者留在 `waitingByStop` 僅靠耐心
  （150–300 秒）耗盡離開，長路線會累積整條路線乘客
  模型在場景中渲染/每幀更新。被清理者視同放棄搭車
  計入 `GaveUpCount` 與滿意度結算；漏站當下抱怨提示
  不變。目標站索引單調前進（RouteTracker），不回退。
- 新增 `tools/measure_passengers_stops.py`：靜態清點
  NpcAgent 人形、NpcManager 候車窗口、StopSignBuilder
  站牌/候車亭/月台座椅/捷運站體呼叫點與迴圈倍率，
  實例數取現行路線 JSON 站數，含防漂移斷言。
- 清點結果（Cube/合併盒=12 面；Cylinder/Sphere 沿用
  既有估計 80/768 面，未實測；TextMesh 文字面未計）：
  - 乘客上界（學生個性）1,972 面 ×30（3 站窗口 ×
    捷運每站最多 10 人；公車每站最多 4 人）。
    頭+頭髮兩顆 Sphere 佔約八成，低多邊形人形為
    後續優化候選。車上乘客模型隱藏不渲染；下車/
    離開短暫過渡未計入。
  - 公車站牌+完整候車亭 377 面 ×46 站（83 去程）。
  - 捷運地下站體 1,992 面 ×25 站（紅線單方向）。
  - 公車/捷運模式互斥，規劃同時計入為高估上界
    （+126,302 面）；StopSignBuilder 一次生成整個
    方向全部站點，遠處站體在場景中靠視錐剔除
    （未實測），站體串流/距離開關為後續候選。
- 三類註冊進規劃資產集：`npc.passenger`、`stop.bus`、
  `station.metro`（資產總數 37→40）。
- 版號 bump 56 / 6.5（UpdateChecker、pack/run_selftest
  腳本由 v55 複製，diff 僅版號、bash -n 通過；pack
  腳本 versionCode 欄位已確認為 56）。

## 守門結果（規劃上界，非實際同屏面數）— 三級仍大幅超支
- Low（r2）：1,049,552 > 350,000（乘客/站體 +126,302）。
- Medium（r3）：2,385,838 > 700,000。
- High（r3）：3,106,643 > 1,500,000。
- 上界含視錐外分塊、全部站點與互斥模式資產，預算
  未經真機 profiling 校準；下一步是實際同屏量測/
  預算校準，不得調高預算宣稱通過。
- 守門至此涵蓋建築/明細/街景/補房/道路/標線/斑馬線/
  號誌/行人/地面/綠地/水體/土地利用/軌道/站牌/車流/
  玩家載具/乘客/公車站/捷運站體；剩餘未註冊：
  地標（LandmarkBuilder）/車站特區
  （StationDistrictBuilder）/招牌與車輛文字面。

## 驗證證據
- measure_passengers_stops.py 執行通過（三類面數與
  總和 126,302，含路線站數斷言 46/25）。
- building_template_test ALL PASS 14 項（新增
  passenger-stop-registration；planning-totals 與
  no-double-count 更新為 v56 上界）。
- 回歸：performance_budget / catalog_logic /
  content_planner / datapack_logic / update_integrity
  皆 ALL PASS；check_csharp PASS（靜態自檢）。

## 卡住（沿用 v42–v55，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測
  截圖、Android 匯出、pack_apk_v56 待授權恢復。
  PruneWaitingBehind 僅經靜態自檢，未經 Unity 編譯/
  player 流程驗證（結算計數行為待實測）。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約
  2026-12-16 22:32 CST 到期，距今逾 24 小時，未達
  換連結門檻；夜間不做授權上傳）。發布時直接發
  最新版（略過 v39–v55），含 v40 卡 0% 修復至 v56
  候車窗口清理；上傳 APK + map/audio 資料包後
  publish_update.sh 56 6.5 <apkUrl> <notes>
  （MAP_PACK_URL/AUDIO_PACK_URL 注入；雜湊自動帶入）。

## 誠實標註 / 未驗證
- v56 尚未建置成 APK；真機下載/更新、觸控/幀率/
  廣播發聲、候車清理結算皆未驗證。Cylinder/Sphere
  primitive 面數為估計未實測。
- 下一階段候選：地標/車站特區註冊、低多邊形乘客
  人形（球體面數優化）、站體距離串流、明細實際
  生成數量測、Platform 商店權益來源。
