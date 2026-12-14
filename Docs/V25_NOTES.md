# v25 車頂 X 定位＋路線牌批次（2026-12-14）

## 本版內容
- 車頂中央黑色 X 根因定位：不是遊戲物件，是 Xvfb 自測截圖的 X11
  預設滑鼠游標（所有畫面螢幕正中央皆有、關閉太陽陰影仍存在、
  車頂渲染器稽核無未知物件）。自測截圖腳本 ffmpeg 加 -draw_mouse 0
  後 X 消失，車頂雙風扇完整可見。遊戲本體無此圖案。
- 車頭路線牌加黑底框（原黃字直接浮在橘色車身上）。
- 右側路線牌補文字（SideSign 黑框原無文字，朝右側可讀，不投影）。
- 自測新增車頂/中央 UI 稽核 log（RoofAudit/UiAudit，僅 -selftest）。

## 驗證
- 靜態自檢 check_csharp.py PASS。
- Linux 建置成功（errors=0）；自測截圖 menu/driving/interior/metro-v25
  無例外，[FareTest] PASS；driving-v25 確認 X 消失、雙風扇與車尾
  「83」牌可見。側牌文字經 RoofAudit 確認存在（後追視角側面
  幾乎不可見，側面可讀性未以截圖驗證）。
- 未驗證：真機/平板啟動、觸控、幀率、廣播實際發聲。
- APK v25 versionCode 25/3.4、96MB、arm64+x86_64、libil2cpp 雙架構
  重編、簽名驗證通過，
  sha256 a93bde32ee3f6698c545462ab2fd23e1d37dcb670e825661a5ae81d2411c8521。
- 下載（Muse 儲存，2026-12-16 到期）：https://muse.ai/files/1543908505467031/1000319016143892/ch0ysvatyz89ebkyo3mjymii/KaohsiungSim-universal-v25.apk
- GitHub 同步本輪未執行：本機 clone 內容觸發執行風險檢查，
  依安全指示未在其內跑 git；待使用者確認後再同步（v23–v25 累積）。
