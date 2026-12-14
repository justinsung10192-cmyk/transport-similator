# v21 街頭行人批次（2026-12-14）

## 本版內容
- 新增 PedestrianManager（公車模式限定）：人行道行人 6 名沿 83 路線
  兩側人行道位置（中心線外 5.4m 近似）步行、物件池回收；
  路口穿越行人 4 名綁定號誌註冊點，平行車流相位綠燈（行人綠燈近似）
  時以約 1.25m/s 穿越約 13m。
- 程序近似人物：軀幹/頭/頭髮/雙腿雙臂擺動、部分背包，服裝多色。
- 誠實標註：穿越線由號誌點推導近似、非逐路口實測斑馬線；
  行人不與玩家/車流碰撞、不進騎樓；捷運模式不生成。

## 驗證
- 靜態自檢 check_csharp.py PASS（40 檔）。
- Linux 建置成功（errors=0）；自測截圖 menu/driving/interior/metro-v21
  無例外，player.log：[Pedestrian] 行人生成 sidewalk=6 crossers=4、
  首幀 walkers=10；driving-v21 截圖前方人行道行人可見（小）。
- 短自測未觸發路口穿越 log，穿越行為未在截圖證實，待真機長駕駛確認。
- 未驗證：真機/平板啟動、觸控、幀率、廣播實際發聲、行人近距離讀感。
- APK v21 versionCode 21/3.0、96MB、arm64+x86_64、libil2cpp 雙架構重編、
  簽名驗證通過，sha256 9f28e8681bec6f7a75443d616d62a0c829feb3985db194fce14c9742991beb7d。
- 下載（Muse 儲存，2026-12-16 到期）：https://muse.ai/files/1543908505467031/1837088714071004/99arfzpa0xapb0lng36ocej8/KaohsiungSim-universal-v21.apk
