# 增量更新架構設計（2026-12-14 夜間執行）

## 目標
APK 只含程式（目標 <40MB），地圖/音檔拆獨立資料包，之後更新只下載有變的部分，不再每次下載約 100MB。

## 現況（實測）
- StreamingAssets/Data 約 34MB（MapTiles、Routes、districts.json）
- Resources/Audio 約 16MB（紅線真人廣播片段）
- APK 約 96MB，新增功能只增幾十 KB 程式碼，大小幾乎不變

## 設計
1. 資料包格式：zip（地圖包 map-vN.zip、音檔包 audio-vN.zip），含 manifest.json（版本、sha256、檔案清單）。
2. 託管：GitHub repo transport-similator 的 update/ 目錄放 version.json（程式版號、APK 連結、資料包版本與連結、sha256）；資料包本體放 Muse 檔案儲存或 GitHub Release（注意：音檔二進位無法經連接器上傳 GitHub，託管方式夜間評估，連結到期自動換新機制沿用）。
3. 遊戲端：啟動檢查 version.json → 比對本機資料包版本（persistentDataPath）→ 缺失/過舊才下載對應資料包 → sha256 驗證 → 解壓至 persistentDataPath/Data、persistentDataPath/Audio。
4. 載入順序：優先讀 persistentDataPath 的資料包，缺失時 fallback 內建 StreamingAssets（過渡期保留內建一份，確認穩定後移除以縮小 APK）。
5. 程式更新：沿用 v34 遊戲內 APK 更新（簽名一致覆蓋安裝），APK 不再含地圖/音檔後體積大幅下降。
6. 失敗處理：下載中斷可續傳/重試、sha256 不符重下、離線時用本機舊資料包照常遊玩。

## 夜間執行步驟（00:00 後，禁止授權操作與報告，早上彙整）
1. 打包地圖包與音檔包，產生 manifest 與 sha256。
2. 實作資料包下載/驗證/解壓/載入優先序。
3. Linux 自測：無資料包首次下載流程、已有資料包跳過、版本升級只下差異包。
4. 打包新版 APK（重編 libil2cpp，見 APK_AUDIT.md），更新 version.json。
5. 早上彙整報告（完成項、自測證據、未驗證、APK 新大小）。

## 誠實標註
- 首次安裝仍需下載資料包（總量不變，之後才省）。
- 真機更新流程未驗證前不宣稱完成。
- 音檔託管受連接器二進位限制，夜間若無合適託管，先完成地圖包、音檔維持內建並在早上彙整說明。
