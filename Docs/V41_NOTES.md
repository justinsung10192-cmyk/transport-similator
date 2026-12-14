# v41 增量資料包更新（2026-12-15 夜間實作，發布待核准）

## 完成項
- 資料包打包工具 `tools/build_data_packs.py`：deterministic zip + manifest.json
  （每檔 sha256/大小）+ `update/data-packs.json` 片段。
  - `ContentPacks/map-v1.zip`：2035 檔（StreamingAssets/Data），7,182,448 bytes，
    sha256 `da5790a314d86af249563365b663bc4943d44ebb8771a7a65a62b278eb400151`
  - `ContentPacks/audio-v1.zip`：44 檔（Resources/Audio mp3），15,167,674 bytes，
    sha256 `00ef32ba3ddc56cbdf805d7bff1916fcc2f9cee91c35b656a0e9ad19f6559dca`
- 遊戲端 `Content/DataPackLogic.cs`（純邏輯：遠端清單解析、增量規劃、
  sha256 驗證、自寫 zip 解壓含 CRC/zip-slip 防護、原子安裝與舊檔清理）+
  `Content/DataPackManager.cs`（啟動查 version.json dataPacks，缺失/過舊才下，
  30 秒停滯中止、最多 3 次、sha 不符重下，非阻塞、失敗保留舊包）。
- 載入優先序：`Core/DataPackPaths` + `StreamingData.UrlFor` 已下載包優先、
  fallback 內建 StreamingAssets；`AnnouncementPlayer` 已下載音檔包優先、
  fallback 內建 Resources（新增 unitywebrequest/unitywebrequestaudio 模組依賴）。
- 程式 APK 更新沿用 v34/v40 遊戲內更新；版號 bump 41 / 5.0。
- `tools/publish_update.sh` 支援 MAP_PACK_URL/AUDIO_PACK_URL 注入 dataPacks；
  `update/version.next.json` 為待發布候選（url 待託管填入）。

## Linux 自測證據（tools/datapack_selftest.py，ALL PASS）
本地 HTTP 伺服器 + Linux player（KSIM_VERSION_URL/KSIM_PERSISTENT_DIR 覆寫）：
- A 首次：map+audio 都下載安裝，installed.json={map:1,audio:1}，
  解壓檔與來源逐位元組相同。
- B 已有：兩包 SKIP up-to-date，零下載。
- C 升級：只 map v2 下載安裝，audio SKIP（只下差異包）。
- D sha256 錯誤：3 次嘗試皆拒裝，舊 map v2 保留。
另：check_csharp PASS（50 檔）；Linux 建置 Succeeded errors=0；
自測截圖 menu/driving/interior/metro-v41.png 完成、選單親檢正常；
Android 匯出 Succeeded errors=0；pack_apk_v41 重編雙架構 libil2cpp
（第一次編譯中被中止，增量快取重跑成功）、簽名 v2/v3 驗證通過、
metadata 含 [DataPack] 字串證明新邏輯入包。
- APK：Builds/Android/KaohsiungSim-universal-v41.apk，105,809,536 bytes（約 101MB），
  sha256 `1a9d939b4488d23f2eae04ae8fe0fd48f0b8111411f5a5cca5844f86ffe576f5`

## 未發布 / 待核准（夜間禁止授權操作，已略過並記錄）
- v41 APK、map/audio 資料包上傳託管未執行（需授權卡）；
  update/version.json 仍為 v38，GitHub transport-similator 未同步。
- audio 包含真人廣播錄音，不得上公開 GitHub；需非公開託管
  （Muse 檔案儲存約 2 天到期，須定期換連結重推 version.json）。
- 發布順序建議：上傳 v41 APK + 兩資料包 → MAP_PACK_URL/AUDIO_PACK_URL
  publish_update.sh 41 5.0 <apkUrl> <notes> → version.json 推 GitHub
  （同時略過 v39/v40 發布，避免版號回寫；v40 的卡 0% 修復已含在 v41）。

## 誠實標註 / 未驗證
- 過渡期 APK 仍內建地圖/音檔（fallback），大小未下降（約 101MB）；
  資料包託管穩定且真機驗證後，下一版移除內建才會大幅縮小。
  之後地圖/音檔更新只下差異包（map 約 6.9MB / audio 約 14.5MB），
  程式更新仍需下載完整 APK。
- 新資料包下次啟動才生效（下載期間用內建/舊包遊玩）。
- 未驗證：真機下載/解壓/載入優先序、真機遊戲內 APK 更新、觸控/幀率/廣播發聲。
