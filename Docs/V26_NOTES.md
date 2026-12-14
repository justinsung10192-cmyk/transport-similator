# v26 LED 跑馬燈截斷修復批次（2026-12-14）

## 本版內容
- HUD LED 跑馬燈：原置中 Overflow＋固定 26 字視窗，兩端被截斷
  （v25 driving「迎搭乘…歡」、metro 同樣截斷）。改左對齊＋
  RectMask2D 裁切，視窗依實測字寬截取（全形 advance≈0.75 字級、
  半形≈0.42，上限 1140px<條寬 1180）；Android Noto CJK 全形=1em
  時右端由遮罩裁切，即跑馬燈常態。
- 播報字幕與「下一站」標籤啟用 bestFit 自動縮字，避免長文字溢出底板。
- 捷運主控段位標籤（滑行/P/B）移至煞車鈕上方（原漂在畫面中央右側
  無底板，見 v25 metro 截圖）。

## 驗證
- 靜態自檢 check_csharp.py PASS（40 檔，資料契約 46/45/25/25）。
- Linux 建置成功（errors=0）；自測截圖 menu/driving/interior/metro-v26
  無例外，[FareTest] PASS。driving-v26 確認 LED 文字左緣對齊條左端、
  填滿條寬且右端完整收在條內；metro-v26（校正前截圖）LED 全文入條、
  段位「滑行」已在煞車鈕上方。
- Android 匯出注意：須先 unset http(s)_proxy/all_proxy，否則
  sdkmanager 經 proxy tunneling 失敗（NoSuchElementException），
  匯出 Failed；取消後成功。
- APK v26 versionCode 26/3.5、96MB、arm64+x86_64、libil2cpp 雙架構
  重編、簽名驗證通過，
  sha256 d0fcd73f44336c487aac81c50b8d2695b9e4e0bff95c49e676ba0475bcf794d3。
- 下載（Muse 儲存，2026-12-16 到期）：https://muse.ai/files/1543908505467031/1474118000872221/d0dk3uxh9bfnrjnoi90zw2dg/KaohsiungSim-universal-v26.apk
- GitHub 同步未執行（同 v25：本機 clone 觸發執行風險檢查，
  待使用者確認後再同步，v23–v26 累積）。
- 未驗證：真機/平板啟動、觸控、幀率、廣播實際發聲、Android 字型下
  LED 右端裁切讀感。
