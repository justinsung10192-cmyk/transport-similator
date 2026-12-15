# v75（開發中，未打包）：公車內部精緻化

## 20:48 輪次：內裝全面精做 + 駕駛艙動態連動，Linux 自測通過

起點證據：v74 interior 截圖（yaw -72°）環顧左側完全沒有車內
側壁/窗框，座椅為 0.85m 實心方塊浮在地板上，方向盤不隨轉向
轉動、儀表為空白盒、刷卡機浮空、駕駛視角車門是無門空洞
（車殼隱藏連門扇一起消失）。與「專業交通模擬」定位不符。

### 實作（VehicleModelBuilder.cs + GameRoot.cs 自測）
1. **駕駛艙動態連動**：方向盤隨前輪轉向轉動（轉向比約 8:1
   近似，右轉順時針）；速度表指針 0–100 km/h 掃掠 +120°→−120°
   （刻度 0/25/50/75/100）；儀表警示燈列（左/右方向綠燈與車外
   同步閃爍、大燈藍燈、開門紅燈）；轉速表靜態怠速指針
   （無引擎轉速模型，誠實標註）。
2. **座椅精做**：雙人座改椅墊+微傾椅背+頭枕墊+雙人分縫+
   靠走道扶手+椅背頂拉桿+側底座（座高/寬/排距對齊低地板
   市區公車近似）；新增後排長椅（舊版車尾空缺）。
3. **車體內殼**：左右下側板+窗台+窗柱（與車外窗柱同位，右側
   避開車門開口）+上樑、車尾內牆（後窗開口保留）、天花前段
   補齊+雙燈條+冷氣出風口條、走道止滑帶。
4. **扶手系統**：縱向黃色橫桿+吊桿、10 支立柱+紅色下車鈴、
   14 組吊環（吊帶+藍色握把，兩側交錯）。
5. **資訊件**：左側窗上路線圖條（橘線+9 站點）、博愛座標示、
   右側廣告板、輪椅區（地板藍墊+靠背墊+標示，位於原右排
   第 0 排缺席處）。
6. **車門區**：門框/門楣、雙踏階+黃色警示邊、門邊抓握立柱；
   新增車內門扇（玻璃+下板+中縫+黃色防夾邊）與車外門同步
   滑動，駕駛視角關門不再是空洞。
7. **駕駛區**：駕駛座（椅墊/椅背/頭枕/底座/扶手）、駕駛隔屏
   （下板+上玻璃近似）、油門/煞車踏板、排檔座+檔桿、駐車
   煞車拉桿、方向機柱、遮陽板、開關面板（8 鈕）、駕駛車機
   螢幕（靜態近似）、刷卡機立柱+感應靶心+「刷卡」標示。
8. **自測工具**：GameRoot selftest 新增 cabin 截圖
   （yaw 128° 回頭看客室），run_selftest_shots_v75.sh 納入。

駕駛前方視野淨空原則維持：新增件皆在眼位周邊/下方/後方，
driving 截圖路況仍佔主要畫面，儀表/方向盤入鏡下緣。

### 驗證
- check_csharp PASS；Roslyn 單檔編譯（VehicleModelBuilder +
  SimMaterials，含 Physics/TextRendering 參考）PASS。
- Linux player 建置三次 Succeeded errors=0（初版、警示燈/車機
  修正版、標示字級/車內門扇版）；自測截圖
  Builds/selftest-v75/（menu/driving/interior/cabin/metro，
  tiles=9、FareTest PASS、廣播 r04_next 播放、無 Exception）。
- 目視親檢：driving 雙錶/指針（0 km/h 下左）/刻度/開關鈕可見、
  路況清晰；cabin 車內門扇關閉、輪椅區標示字級正常、黃色
  扶手/吊環/天花燈條/座椅背可見。初版標示字級過大（「輪椅區」
  約 0.5m 高）與警示燈被錶罩遮住已修正並重截確認。
- 未驗證：方向盤轉動/指針掃掠/警示燈閃爍的動態手感（靜態
  截圖僅證 0 速狀態）、真機安裝與實玩，不宣稱通過。
- 下一步：升版 75/8.4 → Android 匯出（unset proxy）→
  pack_apk_v75.sh（由 v74 改版號）→ release_dual_package.sh 75
  → GitHub Release v75 雙包 → 發布 version.json
  （Cloudflare + GitHub main）→ v76 檢查 v69–v76。

## 21:03 輪次：v75 雙包打包與發布
- 升版 75/8.4（UpdateChecker 同步建置副本）；新增
  tools/pack_apk_v75.sh（由 v74 改版號）。
- Android 匯出（unset proxy）Succeeded errors=0；
  pack_apk_v75.sh universal 61,459,320B
  sha256 3a297760e283ce95666cf166542161ec7864560e9b1e5baa5336e72fb3aee487
  （雙架構 >50MiB、無內建資產閘門 PASS、libil2cpp 已重編）。
- release_dual_package.sh 75 成功：slim 32,188,828B
  sha256 9534412e1b1e4e5ac0e97aa44766afea6e23539645756942b731b8660d7815d5，
  新鮮度+閘門 PASS，雙包 manifest 已產生
  （頂層 universal + apkVariants[slim min=68]）。
- GitHub Release v75 雙資產已上傳發布（頁面 sha256 與本機相符，
  資產 URL HEAD 302 可下載）；發布 version.json
  （Cloudflare + GitHub main）於同輪接續。
- 真機安裝/更新與內裝動態（方向盤/指針/警示燈）實玩未驗證，
  不宣稱通過；下一版 v76 檢查 v69–v76。
