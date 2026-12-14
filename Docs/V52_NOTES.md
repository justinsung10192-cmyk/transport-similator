# v52 道路面/標線/斑馬線/號誌註冊（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 新增 `tools/measure_road_surface.py`：重演 TileMeshBuilder
  BuildRoad/BuildCrosswalks 幾何呼叫計數（ribbon 每段 1 quad、
  虛線/伸縮縫整數週期、路口臂判定/120 臂與 40 號誌上限），
  全 2,031 分塊實測，非期望值估計。
- 量測揭露：人行道伸縮縫全圖 448 萬 quad，佔標線
  （561 萬 quad）約八成，是此前未註冊的最大宗幾何。
- 伸縮縫間距 tier 化（單一來源
  `BuildingTemplateLibrary.SeamSpacingFor`：Low 12m /
  Medium 6m / High·Ultra 3m），TileMeshBuilder 經
  TileBudget 讀取；各級標線最壞窗口皆重演量測
  （r3：Low 144,178 / Medium 205,714 / High 328,676 quad）。
- 四類註冊進規劃資產集：`road.surface`、`road.marking`、
  `road.crosswalk`（單位 quad=2 面）、`street.signal`
  （66 面/座：6 段桿 18 + 燈箱/三色燈 4 盒）。
  r3 最壞窗口：路面 40,621、斑馬線 10,737 quad、號誌 768 座。
- 版號 bump 52 / 6.1（UpdateChecker、pack/run_selftest
  腳本由 v51 複製，diff 僅版號、bash -n 通過）。

## 守門結果（規劃上界，非實際同屏面數）— 三級仍大幅超支
- Low（r2）：864,587 > 350,000（道路四類 +251,580）。
- Medium（r3）：2,172,732 > 700,000（道路四類 +564,832）。
- High（r3）：2,874,997 > 1,500,000（道路四類 +810,756）。
- 上界含視錐外分塊與全部標線，預算未經真機 profiling
  校準；下一步是實際同屏量測/預算校準，不得調高預算宣稱通過。
- 守門至此涵蓋建築/明細/街景/補房/道路/標線/斑馬線/
  號誌/行人；剩餘未註冊：地面/綠地/水體/軌道/地標/
  車站特區/NPC 車流/玩家載具。

## 驗證證據
- building_template_test ALL PASS 11 項（新增
  road-registration；planning-totals 更新為 v52 上界）。
- 回歸：performance_budget_test、catalog_logic_test、
  content_planner_test、datapack_logic_test 皆 ALL PASS；
  check_csharp PASS（靜態自檢）。

## 卡住（沿用 v42–v51，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測截圖、
  Android 匯出、pack_apk_v52 待授權恢復。生成器接線僅經
  靜態自檢，未經 Unity 編譯/player 流程。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約
  2026-12-16 22:32 CST 到期，距今逾 24 小時，未達換連結
  門檻；夜間不做授權上傳）。發布時直接發最新版（略過
  v39–v51），含 v40 卡 0% 修復至 v52 道路註冊；
  上傳 APK + map/audio 資料包後
  publish_update.sh 52 6.1 <apkUrl> <notes>
  （MAP_PACK_URL/AUDIO_PACK_URL 注入）。

## 誠實標註 / 未驗證
- v52 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播發聲
  皆未驗證。低級伸縮縫間距拉開的視覺差異未經截圖驗證。
- 下一階段候選：地面/綠地/水體/軌道註冊、明細實際
  生成數量測、Platform 商店權益來源。
