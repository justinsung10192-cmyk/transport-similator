# v31 駕駛艙淨空（2026-12-14）

## 本版內容
- 修復 v30 第一人稱遮擋（路況優先、介面不遮擋硬規格），不改玩法/路線/資料契約。
- 公車：A 柱由畫面中左粗柱移至車身邊緣靠眼位側窗前緣並大幅變細
  （0.07→0.018m，畫面左緣窄柱）；左右後照鏡縮小
  （0.52→0.30m 高）移至擋風玻璃兩側邊緣，鏡面靜態反光色
  （非即時反射，誠實近似）；方向盤由實心黑圓盤改為環形輪圈
  （20 段近似）＋三輻條＋中央輪轂，可透過輪圈看到儀表/路面；
  儀表台降低縮小不擋近距離路面；LED 牌與車內後視鏡上移縮小。
- 捷運：主控台降低，速度螢幕/ATP 燈號縮小貼主控台上緣下方
  （消除視線高度綠/棕漂浮箱）；車內 LED 文字移至駕駛眼位後方客室，
  第一人稱不再與 HUD 頂欄橘字雙層重疊（資訊由 HUD 呈現）；
  擋風玻璃前方隧道/軌道清晰可見。

## 驗證
- check_csharp PASS（40 檔）；Linux 建置 Succeeded errors=0
  （首跑 class layout 不相容失敗、重跑成功，非程式錯誤）。
- 自測截圖 menu/driving/interior/metro-v31，親檢 driving/metro：
  A 柱成左緣窄柱、後照鏡小尺寸在邊緣、環形方向盤透視、
  捷運漂浮箱與雙層 LED 消失、隧道清晰；迭代一輪（A 柱再變細）後確認。
  log mode=Driver、[FareTest] PASS、廣播 r04_next、無例外。
- Android 匯出 Succeeded errors=0；APK v31 versionCode 31/4.0、96MB、
  arm64+x86_64、libil2cpp 雙架構重編、簽名 v2/v3 驗證通過，
  sha256 08b9f58abe19c3b2235c1d19b3ff4e13f3bd29e600892d3a8aa475e689cd9eed。
- 下載（Muse 儲存，2026-12-16 19:30 CST 到期，任何人有連結可下載）：
  https://muse.ai/files/1543908505467031/1879706213456448/ewi6jtkxvkfhvhkp8jjz6n5l/KaohsiungSim-universal-v31.apk
- GitHub 同步未執行（本機 clone 觸發執行風險檢查，累積 v23–v31，
  待使用者確認；廣播音檔不上公開 repo）。
- 未驗證：真機/平板第一人稱讀感、觸控、幀率、廣播實際發聲；
  後照鏡無即時反射影像。
