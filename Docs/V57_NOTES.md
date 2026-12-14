# v57 低多邊形人形球體（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 新增 `Assets/Scripts/Core/LowPolyPrimitives.cs`：全域共用
  單位球 Mesh（直徑 1，與 PrimitiveType.Sphere 相同 scale
  語意），12 經度 × 7 緯度帶 = 144 面、74 頂點、無 collider，
  平滑法線。取代人形 Sphere primitive（規劃估計約 768 面/個，
  未實測）。
- 套用五處呼叫點：乘客頭/長者髮/一般髮（NpcAgent）、行人頭
  （PedestrianManager）、機車騎士安全帽（TrafficManager）。
  天空球（GameRoot，單一實例）保留 primitive。
- 規劃常數同步：`BuildingTemplateLibrary.HeadSphereTriangles`
  = 144；乘客 1,972→724 面、行人 852→228 面、NPC 機車
  912→288 面。規劃總量（上界，非同屏實測）三級各減
  47,424 面（乘客 37,440 + 行人 6,240 + 機車 3,744）。
- 新增 `tools/measure_lowpoly_sphere.py`：鏡像重建幾何驗證
  面數/頂點數/signed volume 0.47524 為正（法線朝外，與
  MeshBuilder.AddQuad 慣例一致）/頂點在半徑 0.5 球面，
  並斷言常數與呼叫點防漂移。measure_passengers_stops /
  measure_vehicles 同步更新為 144 面與新呼叫點斷言。
- 版號 bump 57 / 6.6（UpdateChecker、pack/run_selftest
  腳本由 v56 複製，diff 僅版號、bash -n 通過）。

## 守門結果（規劃上界，非實際同屏面數）— 三級仍大幅超支
- Low（r2）：1,002,128 > 350,000。
- Medium（r3）：2,338,414 > 700,000。
- High（r3）：3,059,219 > 1,500,000。
- 上界含視錐外分塊、全部站點與互斥模式資產，預算未經
  真機 profiling 校準；下一步是實際同屏量測/預算校準，
  不得調高預算宣稱通過。
- 剩餘未註冊：地標（LandmarkBuilder）/車站特區
  （StationDistrictBuilder）/招牌與車輛文字面。特區既有
  LogTriangleBudget 累計共享分桶總量（含一般幾何），
  註冊前須改為 delta 量測或鏡像重建，避免重複計數。

## 驗證證據
- measure_lowpoly_sphere / measure_passengers_stops
  （乘客/站體總和 88,862）/ measure_vehicles（總和 9,208）
  皆執行通過。
- building_template_test ALL PASS（planning-totals 更新為
  v57 上界；vehicle/passenger 面數期望值更新）。
- 回歸：performance_budget / catalog_logic /
  content_planner / datapack_logic / update_integrity
  皆 ALL PASS；check_csharp PASS（靜態自檢）。

## 卡住（沿用 v42–v56，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測
  截圖、Android 匯出、pack_apk_v57 待授權恢復。
  LowPolyPrimitives 僅經鏡像幾何驗證與靜態自檢，
  未經 Unity 編譯/player 流程（外觀/法線待截圖確認）。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約
  2026-12-16 22:32 CST 到期，距今逾 24 小時，未達
  換連結門檻；夜間不做授權上傳）。發布時直接發
  最新版（略過 v39–v56），含 v40 卡 0% 修復至 v57
  低多邊形球體；上傳 APK + map/audio 資料包後
  publish_update.sh 57 6.6 <apkUrl> <notes>
  （MAP_PACK_URL/AUDIO_PACK_URL 注入；雜湊自動帶入）。

## 誠實標註 / 未驗證
- v57 尚未建置成 APK；真機下載/更新、觸控/幀率/廣播
  發聲、低多邊形頭部外觀皆未驗證。768 面為 primitive
  估計值，節省量以此估計為基準，非實測對照。
- 下一階段候選：地標/車站特區 delta 量測與註冊、
  站體距離串流、明細實際生成數量測、
  Platform 商店權益來源。
