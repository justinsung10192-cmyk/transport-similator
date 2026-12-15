# v64 資料包通知 toast 化（2026-12-15 08:03 輪，未打包/未發布）

## 完成項
- GameRoot：資料包狀態通知由頂部（與路線/下一站標題重疊，v63 driving
  截圖瑕疵）改為底部中央 toast（y=142、字幕上方），加半透明底板、
  自動縮字（22–30），空字串隱藏底板，不遮路況。
- 版號 64 / 7.3（UpdateChecker、pack_apk_v64.sh、
  run_selftest_shots_v64.sh 同步）。

## 驗證證據
- 純邏輯回歸 ALL PASS：catalog/datapack/update_integrity/
  performance_budget/content_planner/building_template；check_csharp PASS。
- Linux player 建置成功（errors=0）；截圖 menu/driving/interior/metro-v64
  已產出，driving 親檢頂部標題無重疊、toast 未誤顯示（資料包已最新）。
- player.log：[Update] current=64 latest=63、DataPack map/audio
  SKIP up-to-date、FareTest PASS、無 Exception。

## 未發布原因 / 下一步
- v63 GitHub Release 建立由主對話進行中（瀏覽器卡 github.com 載入），
  本輪不搶發布 v64 避免版號/連結互覆；待 Release 定案後，
  v64 與後續累積改動同批打包發布（APK 連結約 2026-12-17 00:05 UTC 到期）。
- 真機未驗證：v63 自動更新下載安裝、觸控/幀率/廣播、JSON 壓縮讀取。
