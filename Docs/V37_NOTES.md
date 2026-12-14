# v37 綠丘/樹冠/水面降曝修正（2026-12-14）

## 本版內容
- 依 v36 截圖親檢修正：綠之丘草丘由半徑 9–16.5m 大圓盤改為
  4.5–7.8m、低高度、加密格網；綠丘/樹冠/草地色全面降飽和降亮度
  （SimMaterials TreeCanopies、StationDistrict Green/GreenLight/
  GreenHill），減少亮面球感；丘上樹縮小至 0.8 倍。
- 站區水面色加深、smoothness 0.85→0.45，減少過亮藍面。
- khs_honglou 自測機位移入校園近距，紅樓拱廊不再被前方通用建築遮擋。
- 版本 bump：versionCode 37 / 4.6（UpdateChecker、pack_apk_v37.sh；
  注意 build-tools 路徑維持 36.0.0，勿跟版號 sed）。

## 驗證
- check_csharp PASS（44 檔）。
- Linux 建置 Succeeded errors=0；stationshots 13 景完成、無例外，
  花柱 80 支、特區約 291k tris。親檢：鳥瞰綠丘大圓盤消失、
  紅樓機位暢通；西側遠景水面仍偏大、琉球松仍偏圓盤、拱面板偏暗，
  未宣稱品質達標。
- Android 匯出 Succeeded（須 unset http(s)_proxy，否則 SDK Manager
  抓遠端清單失敗）；pack_apk_v37 重編 libil2cpp 雙架構、96MB、
  versionCode 37/4.6、簽名通過，
  sha256 2c1d7cd64fe28874772a5f2a4d7dd457e1d6b9762ce54e984a4328b839e412a0。
- APK 下載（Muse 儲存，2026-12-16 21:43 CST 到期，任何人有連結可下載）：
  https://muse.ai/files/1543908505467031/1746111117003251/i4ctiixhnpyldat7xs8e9gh7/KaohsiungSim-universal-v37.apk
- update/version.json 已更新為 v37 並推 GitHub transport-similator main。

## 誠實標註
- 未驗證：真機觸控/幀率/廣播發聲/自動更新下載安裝。
- APK 連結約 2 天到期，每版發布必須更新 version.json。
