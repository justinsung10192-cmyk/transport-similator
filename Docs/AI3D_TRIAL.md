# 外部 AI 3D 試生成計畫（高雄車站）

日期：2026-12-14。狀態：卡在免費帳號註冊（需使用者本人註冊/登入，未擅自註冊、未付費）。

## 選型
- 首選 Meshy 免費方案：每月 100 credits、約 10 次 Meshy 6 Lite 下載、免信用卡、可匯出 GLB；免費產出 CC BY 4.0（需標註 Meshy）。Text-to-3D 約 20 credits、加貼圖 +10，免費額度約可試 3 個帶貼圖模型。
- 備選 Tripo 免費：約 13 個模型，但非商用、模型公開。

## 試生成提示詞（英文，逐個生成）
1. 舊站（優先，形體明確）：
   "Historic Japanese colonial railway station building in Taiwan, imperial crown style, symmetrical facade, central tower with steep dark grey tiled hip roof, light grey-white walls, arched windows, clock on tower, low-poly game asset, clean topology, PBR textures, no people, no text"
2. 天棚＋綠之丘（形體複雜，預期成功率低）：
   "Modern railway station with huge white cloud-like undulating canopy roof covered with green grass hill on top, flower-shaped columns, sunken circular plaza, glass entrance hall, low-poly game asset, clean topology, PBR textures, no people, no text"
3. 雄中紅樓：
   "Historic red brick school building in Taiwan, two floors, arched colonnade corridor on south side, dark grey diamond tile hip roof, white stone trim, low-poly game asset, PBR textures, no people, no text"

## Unity 整合（已查證現況）
- 目前 Packages/manifest.json 無 glTF 匯入器；.glb 不能直接拖入使用。
- 需加 Unity 官方 glTFast（com.unity.cloud.gltfast）或把 .glb 先用 Blender 轉 FBX。glTFast 支援 runtime 載入，適合之後增量資料包下載模型。
- 模型放 Assets/Models/AI3D/，縮放對齊真實尺寸（舊站高 17.5m、天棚 677x340m），與程序建模並存比較，截圖驗收後決定去留。
- 商用前注意：免費模型 CC BY 4.0 標註義務；正式販售建議付費方案取得完整權利。

## 下一步（需使用者）
1. 使用者註冊 Meshy 免費帳號（Google/Email，免信用卡），或同意在瀏覽器中由 Muse 操作已登入帳號生成。
2. 生成上述 1 號舊站模型 → 下載 GLB → 交回本機。
3. 本機加 glTFast、放入車站特區、Linux 截圖與程序版對照，回報品質再決定是否擴大。
