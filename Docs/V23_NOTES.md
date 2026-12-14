# v23 路面/人行道細節批次（2026-12-14）

## 本版內容
- 人行道兩側導盲磚黃帶（寬 0.3m，沿人行道中段；程序近似、非實測位置）。
- 人行道每 3m 鋪面伸縮縫橫線。
- 次要寬路（≥7m）補白邊線（原僅中心虛線）。
- 含 v22 HUD 修復（速度表底板、導航箭頭避開 LED、資訊底板）與車頂冷氣格柵。

## 驗證
- 靜態自檢 check_csharp.py PASS（40 檔，資料契約 46/45/25/25）。
- Linux 建置第一次失敗（script class layout incompatible，舊 player 截圖作廢），
  重跑後成功（errors=0）；自測截圖 menu/driving/interior/metro-v23 無例外。
- driving-v23 截圖確認：導盲磚黃帶與白邊線可見、HUD「0 km/h」完整可讀、
  導航箭頭不被 LED 壓住；伸縮縫在此角度不明顯，未宣稱可見。
- 車頂中央黑色 X 仍存在（來源未定位，疑似陰影，待後續處理）。
- APK v23 versionCode 23/3.2、96MB、arm64+x86_64、libil2cpp 雙架構重編、
  簽名 v2/v3 驗證通過，sha256 6487d198f402327431aa86d53020cac10e6a90dd0166e1d1d96228597c0bedf1。
- 下載（Muse 儲存，2026-12-16 到期）：https://muse.ai/files/1543908505467031/1695547668174218/zr4yxkxrsu1tevsuveoze0hx/KaohsiungSim-universal-v23.apk
- 未驗證：真機/平板啟動、觸控、幀率、廣播實際發聲。
