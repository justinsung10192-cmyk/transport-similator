# v39 Meshy 照片生成舊站 GLB 整合（2026-12-14）

## 本版內容
- Meshy 照片生成帝冠式舊高雄車站 GLB（原 519,968 面/22.8MB）以
  glTF Transform simplify ratio 0.15 + 貼圖 resize 1024 減面至
  約 78k 面/4.9MB，存 Assets/StreamingAssets/Models/old_station_meshy.glb。
- 導入 glTFast 6.21.0（com.unity.cloud.gltfast）；本專案 Built-in RP
  預設 MaterialGenerator 不支援，自訂 BuiltInMaterialGenerator
  （Standard shader + baseColor 貼圖 + 雙面）。
- App.MeshyOldStation runtime 載入，位置 (42,-178) 南中軸、正面朝南，
  非等比縮放面寬約 40m/總高 17.5m/進深約 22m；程序版舊站停用。
- Meshy 免費方案產出 CC BY 4.0，法律/致謝須標註 Meshy（待補遊戲內）。
- 版本 bump：versionCode 39 / 4.8。

## 驗證
- check_csharp PASS；Linux 建置 Succeeded errors=0；
  stationshots 13 景完成，log [MeshyOldStation] instantiate=True、無例外。
- 截圖親檢 st_oldstation-v39：帝冠屋頂/唐破風/時鐘可辨識、正面朝南、
  比例大致合理；誠實評價：輪廓比程序版有機不方塊，但窗戶細節糊、
  貼圖偏灰洗、形體略矮胖，未達「精細」標準，屬可辨識等級。
- Android 匯出成功；pack_apk_v39 重編 libil2cpp 雙架構（glTFast+Burst
  使編譯明顯變久）、101MB、簽名通過，
  sha256 007c39eb1cebd4c518852e368cc50c22d2c781146ea9ec601d6069234a5c7487。
  APK 內含 assets/Models/old_station_meshy.glb 已確認。

## 未完成/未驗證
- APK 上傳授權逾時未執行，version.json 尚未更新至 v39，
  自動更新未發布；需重新上傳後跑 publish_update.sh 並推 GitHub。
- 真機觸控/幀率/廣播/自動更新安裝未驗證；Android 上 GLB jar 路徑
  載入未實機驗證（Linux file:// 已驗證）。
