# v20 車流依號誌停等批次（2026-12-14）

## 本版內容
- SignalCycle 新增號誌註冊表（TileMeshBuilder 建燈時登記世界座標+相位，
  2m 去重、上限 4000）與 StateAt(phase,time) 共用燈態公式。
- TrafficManager 車流依號誌停等：附近號誌投影至 83 path 成停止線快取
  （2 秒刷新、離路線 >18m 的平行街道號誌排除）；前方 28m 內同軸向相位
  非綠燈減速停於停止線前約 7m，黃燈距線 <8m 續行（近似駕駛行為）。
- 煞車燈：汽機車尾燈改獨立材質，減速/停等時亮紅、行駛時暗紅。
- 誠實標註：停止線由號誌桿位置投影推導、非實測；全圖同相位同步
  （v19 近似延續）；車流仍不與玩家碰撞、不轉入橫交道路；
  玩家仍自由駕駛、不強制停等（闖紅燈評分未做）。

## 驗證
- 靜態自檢 check_csharp.py PASS（39 檔）。
- Linux 建置成功（errors=0）；自測截圖 menu/driving/interior/metro-v20
  無例外，player.log：[Traffic] 號誌停止線快取 lines=2 registered=110、
  車流生成 cars=8 scooters=6、廣播 r04_next 正常。
- 短自測（約 7 秒駕駛段）未實際觸發停等 log，停等行為未在截圖中證實，
  僅快取與燈態公式驗證；待真機長駕駛確認。
- 未驗證：真機/平板啟動、觸控、幀率、廣播實際發聲、停等距離讀感、
  平行街道誤停機率。
- APK v20 versionCode 20/2.9、96MB、arm64+x86_64、libil2cpp 雙架構重編、
  簽名驗證通過，sha256 1686d49a08cac77bb2919d0e422f808a947543276c6424c40a70554f32d87648。
- 下載（Muse 儲存，2026-12-16 到期）：https://muse.ai/files/1543908505467031/1205019798867302/9z4n64or0gxs8erp01tg4q4l/KaohsiungSim-universal-v20.apk
