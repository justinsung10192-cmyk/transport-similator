# 架構文件

## 模組與依賴

- **Core**：投影（經緯度↔本地公尺）、啟動、畫質分級。無依賴。
- **MapStreaming**：500m 分塊串流、建築/道路生成、淨空與貼地硬性規則。依賴 Core。
- **Routes**：路線/站點資料模型（公車/捷運/輕軌/火車/汽車共用）。依賴 Core。
- **Vehicles**：載具共用物理介面與各載具實作。依賴 Core/Routes/MapStreaming。
- **NPC**：乘客/行人狀態機與反應。依賴 Core/Routes/MapStreaming。
- **UI**：簡潔路況優先 HUD、主選單分頁。依賴 Core/Vehicles/Routes。
- **Audio**：播報、刷卡聲、轉彎蜂鳴器、環境音。依賴 Core。
- **Platform**：Android/iOS/PC 差異收斂（路徑、輸入、商店）。依賴 Core。
- **App**：總控（GameRoot），串起輸入/載具/站序/NPC/HUD/播報，場景物件全程式生成。依賴全部模組（2026-12-13 雛形實作新增，避免循環依賴）。
- **Editor**：專案自動設定（Input=Both、URP 資產、主場景組裝）、Android batchmode 建置、資料自檢。僅 Editor 平台。

## 地圖串流與預下載

- 分塊 500m×500m，檔名 `tile_{x}_{z}.json`，manifest 記錄範圍/筆數/版本/大小。
- Addressables 以行政區分包；首次啟動可預下載（顯示大小與進度）、快取於 persistentDataPath、可清除、離線可玩。
- 執行時只駐留視野半徑分塊，離開即釋放 geometry/material/texture；貼圖圖集＋實例化＋LOD 守住手機記憶體。

## 座標系

原點高雄車站附近（22.6399, 120.3021），x=東、z=北、y=上，單位公尺。浮點精度：全高雄範圍約 ±30km，float 精度約 2mm，可接受；全台擴充時改分區原點或 double 世界座標＋浮動原點。

## 建置

- Android：Unity CLI batchmode 建 APK（需授權啟用後）。
- iOS：Mac + Xcode / 雲端建置，TestFlight 需開發者帳號。
- PC Steam：Windows 建置 + Steamworks SDK，後續階段。
