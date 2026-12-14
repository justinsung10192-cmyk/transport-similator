# v51 infill 補房量測與註冊（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 新增 `tools/measure_infill.py`：逐行複刻 InfillBuilder 確定性
  規則（C# int32 雜湊、保留率、淨空/排除/特區檢查、上限截斷）
  重演全 2,031 分塊，非期望值估計（差異僅 float32/64 邊界個案）。
  結果：每 tile 中位數 63 棟、360 分塊打滿 150 上限；
  r1/r2/r3/r4 最壞窗口 1,350 / 3,721 / 6,715 / 10,443 棟。
- 補房上限 tier 化（單一來源 `BuildingTemplateLibrary.InfillCapFor`：
  Low 75 / Medium 110 / High·Ultra 150），InfillBuilder 改讀
  `ContentRegistry.CurrentTier`；各級最壞窗口皆重演量測
  （r3：Low 3,659 / Medium 5,206 / High 6,715）。
- `building.infill` 註冊進規劃資產集：面數上界 58/棟
  （矩形擠出 10 + 店面帶/fascia/女兒牆/鐵皮加蓋 4 盒，
  鐵皮實際 34% 機率取上界）。
- 版號 bump 51 / 6.0（UpdateChecker、pack/run_selftest 腳本
  由 v50 複製，diff 僅版號、bash -n 通過）。

## 守門結果（規劃上界，非實際同屏面數）— 三級仍超支
- Low（r2）：613,007 > 350,000（補房 +108,750）。
- Medium（r3）：1,607,900 > 700,000（補房 +301,948）。
- High（r3）：2,064,241 > 1,500,000（補房 +389,470）。
- 守門至此涵蓋建築/明細/街景/補房/行人；剩餘未註冊：
  道路/地面/標線/號誌/地標/車站特區/NPC 車流。
  下一步仍是明細實際數、其餘類別註冊與預算校準，
  不得直接調高預算宣稱通過。

## 驗證證據
- building_template_test ALL PASS 11 項（新增
  infill-registration；planning-totals 更新為 v51 上界）。
- 回歸：performance_budget_test、catalog_logic_test、
  content_planner_test、datapack_logic_test 皆 ALL PASS；
  check_csharp PASS（靜態自檢）。

## 卡住（沿用 v42–v50，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測截圖、
  Android 匯出、pack_apk_v51 待授權恢復。生成器接線僅經
  靜態自檢，未經 Unity 編譯/player 流程。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約
  2026-12-16 22:32 CST 到期，距今逾 24 小時，未達換連結
  門檻；夜間不做授權上傳）。發布時直接發最新版（略過
  v39–v50），含 v40 卡 0% 修復至 v51 補房註冊；
  上傳 APK + map/audio 資料包後
  publish_update.sh 51 6.0 <apkUrl> <notes>
  （MAP_PACK_URL/AUDIO_PACK_URL 注入）。

## 誠實標註 / 未驗證
- v51 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播發聲
  皆未驗證。低級補房上限造成的街景覆蓋變疏未經截圖驗證。
- 下一階段候選：道路/標線/號誌註冊、明細實際生成數量測、
  Platform 商店權益來源。
