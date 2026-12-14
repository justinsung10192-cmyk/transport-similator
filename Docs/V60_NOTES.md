# v60 站體距離串流（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 串流半徑單一來源（BuildingTemplateLibrary
  .StationStreamRadiusFor）：Low 600 / Medium 900 /
  High 1300 / Ultra 1600m（霧 780–1500m、far 1600m）。
- StopSignBuilder：合併家具改每 4 站一 chunk
  （StationFurnitureChunkStops，每 chunk 每材質一 mesh，
  chunk root 整組啟停）；新增 StopStreamer 元件，逐站
  站牌/站體與家具 chunk 每 0.5s 依玩家水平距離啟停，
  停用遲滯 +80m 防邊界閃爍；只 SetActive 不重建幾何。
  GameRoot 在載具建立後 AttachStreamTarget 注入並立即
  刷新；未注入前全啟用（安全預設）。站點資料/乘客/
  導航不經此路徑，不受停用影響（程式路徑確認，
  未實機驗證）。
- 串流站數上界（tools/measure_station_streaming.py
  沿站間線段取樣重演現行路線 JSON，非 Unity 實測）：
  公車最壞 10/13/18/22、捷運 2/3/4/4，規劃加 chunk
  溢出 +3 → stop.bus / station.metro 以 LodInstanceCounts
  逐級註冊（13/16/21/25、5/6/7/7），InstanceCount
  保留全方向 46/25（生成總量語意）。
- 版號 bump 60 / 6.9（UpdateChecker、pack/run_selftest
  腳本由 v59 複製，diff 僅版號、bash -n 通過）。

## 守門結果（規劃上界，非實際同屏面數）— 三級仍大幅超支
- Low（r2）：1,072,445 > 350,000（較 v59 減 52,281）。
- Medium（r3）：2,435,622 > 700,000（減 49,158）。
- High（r3）：3,225,025 > 1,500,000（減 45,281）。
- 預算未調高。超支主因仍在窗口全量上界慣例與未校準
  預算；站體串流只解站牌/站體全方向計入部分。

## 驗證證據
- measure_station_streaming PASS（四級半徑/站數與
  規劃常數對齊，含原始碼常數防漂移解析）。
- building_template_test 17 項 ALL PASS（planning-totals
  更新為 v60 上界、no-double-count 改串流站數、
  新增 station-streaming）。
- 回歸：performance_budget / catalog_logic /
  content_planner / datapack_logic / update_integrity /
  measure_passengers_stops 皆 PASS；check_csharp PASS
  （靜態自檢）。

## 卡住（沿用 v42–v59，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測
  截圖、Android 匯出、pack_apk_v60 待授權恢復。
  串流接線僅經靜態自檢，未經 Unity 編譯/player 流程；
  Low/Medium 半徑在霧內，站體彈入是否可見未驗證。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約
  2026-12-16 22:32 CST 到期，距今逾 24 小時，未達
  換連結門檻；夜間不做授權上傳，本輪未動 version.json、
  未同步 GitHub）。發布時直接發最新版（略過 v39–v59），
  含 v40 卡 0% 修復至 v60 站體串流；上傳 APK +
  map/audio 資料包後 publish_update.sh 60 6.9 <apkUrl>
  <notes>（MAP_PACK_URL/AUDIO_PACK_URL 注入；雜湊
  自動帶入）。

## 誠實標註 / 未驗證
- v60 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播
  發聲、串流彈入與停用副作用皆未驗證。串流站數為
  沿線取樣重演上界（玩家偏離路線時只會更少），
  非 Unity 實測。
- 下一階段候選：以 delta log 補註冊特區全量/紅樓、
  明細實際生成數量測、Platform 商店權益來源、
  Low/Medium 天棚與站體串流截圖對照（授權恢復後）。
