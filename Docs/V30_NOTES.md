# v30 第一人稱預設視角（2026-12-14）

## 本版內容
- 使用者指示「遊戲應該是第一人稱」：CameraRig 預設 Driver，
  GameRoot.StartRoute 每趟勤務強制第一人稱（公車駕駛艙／捷運駕駛室），
  追蹤視角保留由 HUD「視角」按鈕切換。
- 公車眼位下修 2.08→1.86m、俯角 6°，方向盤縮小前移，新增 A 柱、
  擋風玻璃上緣、左右後照鏡（靜態反光色，非即時反射，誠實近似）。
- 捷運眼位 2.35→2.00m、俯角 5°，主控台螢幕縮小，客室座椅後移
  避免入鏡擋視線。
- 文字深度材質全覆蓋（同輪併入）：車輛路線牌（前/側/後）、公車與
  捷運 LED、NPC 與乘客氣泡改用 v29 SimText 深度材質並關閉投影，
  全專案已無 TextMesh 使用預設字型材質，文字不再穿透車體/牆面。

## 驗證
- check_csharp PASS（40 檔）；Linux 建置 Succeeded errors=0。
- 自測截圖 menu/driving/interior/metro-v30：driving 即第一人稱駕駛艙
  （方向盤/A柱/後照鏡入鏡、路況為主），metro 第一人稱駕駛室，
  log mode=Driver、[FareTest] PASS、廣播 r04_next、無例外。
- Android 匯出 Succeeded errors=0；APK v30 versionCode 30/3.9、96MB、
  arm64+x86_64、libil2cpp 雙架構重編、簽名通過，
  sha256 44f79ef2fed5c1e43da9810bad5802ad68d92d6bb5df782bd4778fe8af477c84。
- 下載（Muse 儲存，2026-12-16 19:14 CST 到期，任何人有連結可下載）：
  https://muse.ai/files/1543908505467031/41188803547400061/eh6tim27tu652my8a46ttwnr/KaohsiungSim-universal-v30.apk
- GitHub 同步未執行（本機 clone 觸發執行風險檢查，累積 v23–v30，
  待使用者確認；廣播音檔不上公開 repo）。
- 未驗證：真機/平板第一人稱讀感、觸控、幀率、廣播實際發聲；
  後照鏡無即時反射影像。
