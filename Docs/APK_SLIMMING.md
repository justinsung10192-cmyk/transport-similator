# APK 瘦身計畫（2026-12-15 08:48 輪盤點，使用者 08:36 決定，排在車站品質之後）

目標：程式更新下載變小。資產移出 APK、改資料包下載（既有
DataPack 系統：Cloudflare 託管、sha256 驗證、persistentDataPath
安裝、載入優先序已下載包 > 內建 fallback）。

## 實測盤點（v63 APK，tools/apk_size_audit.py 可重跑）

總計 78.15 MiB（81,950,336 B）：

| 分類 | MiB | 占比 | 備註 |
|---|---|---|---|
| native lib x86_64 | 27.83 | 35.6% | 模擬器用，實機手機不需要 |
| native lib arm64-v8a | 26.72 | 34.2% | 實機必需（IL2CPP+Unity） |
| Unity Data | 13.13 | 16.8% | 含 Resources 廣播音檔（來源 16M） |
| 內建地圖磚 MapTiles | 6.14 | 7.9% | 與已上線 map-v1 資料包（6.9MB zip）重複 |
| 內建舊站模型 glb | 3.50 | 4.5% | StreamingAssets/Models |
| 其他 | 0.41 | 0.5% | districts/routes/dex/簽名 |

關鍵事實：Assets/Audio/Source（79M 原始錄音）不在 APK 內，
未被引用資產 Unity 不打包——瘦身對象是上表五項，不是它。

## 分階段（每階段獨立可發布、可回退）

1. **arm64 單架構發布包**（-27.8MiB，最大槓桿）：手機實機皆
   arm64。作法：pack 腳本產 arm64 版為正式更新包；x86_64 版
   保留本機模擬器自測、不上更新通道。風險：極少數 x86 平板
   裝不了——接受（商業遊戲亦以 split APK 處理；日後可做
   version.json 依 ABI 給不同 apkUrl，UpdateChecker 需加
   ABI 判斷，列為後續）。
2. **地圖磚移出**（-6.1MiB）：刪 StreamingAssets/Data/MapTiles
   內建副本，靠 map 資料包。前置條件（必做）：首次啟動/進駕駛
   前的資料包就緒閘門——未下載完顯示進度與重試、不得進無地圖
   駕駛；離線首開給明確訊息。現況載入已是資料包優先
   （StreamingData/DataPackPaths），缺的是閘門 UI 與失敗路徑。
3. **廣播音檔移出 Resources**（估 -10MiB 上下，以重打包實測
   為準）：AnnouncementPlayer 已是資料包優先、缺失只顯示字幕
   （優雅降級），移出後未下載音檔包時無聲有字幕，可接受。
   注意 Resources 移除後 clipKey 對照不變；audio 包已上線。
4. **舊站 glb 移模型包**（-3.5MiB）：MeshyOldStation 改讀
   DataPacks 路徑、缺失 fallback 程序版舊站（已有程序版）。
   模型包需新增 catalog 條目與上傳。

四項全做估計：78.2 → 約 30MiB 上下（arm64 lib 26.7 為地板；
再壓需 IL2CPP stripping/引擎模組裁剪，另案評估）。

## 驗證要求（每階段）
- apk_size_audit.py 前後對照；Linux player 截圖自測（模擬
  無內建資產、僅資料包路徑：KSIM_PERSISTENT_DIR 指向已解壓包）。
- 資料包未下載/下載失敗/離線首開三種路徑實測（本機可模擬前兩者）。
- 真機未測不宣稱通過：覆蓋安裝後資料包保留、首次下載流程、
  更新下載時間，待使用者真機確認。

## 本輪狀態
僅盤點+工具+計畫，未動資產、未打包、未發布（v65 車站截圖
等使用者定案，避免與主對話互覆）。下一步：車站定案後同批
做階段 1+2（槓桿最大），或使用者指定順序。

## v65 前置狀態（2026-12-15）
- map-v2（含道路淨空位移）已上 Cloudflare 並驗證 sha256；
  v65 APK 已打包（81,983,104B），manifest 已備妥待 Release 上傳後發布。
- 瘦身實作排 v66：建置副本移走 StreamingAssets/Data 與
  Resources/Audio，首次啟動必要包閘門下載；全新安裝模擬驗證後發布。

## 09:18 輪進度：階段 2 前置閘門已實作（未移資產、未發布）
- 新增 Content/RequiredPackGate.cs 純邏輯：有可用地圖（內建或已下載）
  永遠放行；無地圖時分 Downloading / BlockedOffline / BlockedFailed，
  檢查完成卻無地圖 fail-closed 阻塞，絕不放行無地圖駕駛。
- DataPackManager 暴露 CheckFailed / MapDownloadFailed /
  MapInstalledThisRun 與 Retry()；MapStreamingManager 暴露
  ManifestLoadFailed 與 RetryLoadManifest()（資料包裝好立即重載，
  不必重啟遊戲）；MainMenu 新增「重新下載地圖資料包」重試鈕，
  且 SetInteractable 同步鎖繼續勤務鈕（原僅鎖路線鈕）。
- GameRoot.LoadRoutes 改閘門迴圈：現行版有內建地圖、manifest 就緒
  即放行（行為不變）；瘦身版首開無地圖則等下載、失敗顯示重試。
- 驗證：tools/required_pack_gate_test.py ALL PASS（7 情境）、
  check_csharp PASS、Linux 建置 Succeeded errors=0
  （logs/linux-build-gate-0918.log）。未驗證：真機首開下載流程、
  離線首開 UI 實景（需瘦身包移除內建地圖後才能實測）。
- 下一步（等車站定案同批）：階段 1 arm64 單架構 + 階段 2 移除
  內建 MapTiles 後，以 KSIM_PERSISTENT_DIR 模擬三路徑實測。

## 2026-12-15 v65 發布後推進（階段1+2 打包準備）
- v65 manifest 已發布 Cloudflare + GitHub（versionCode 65 live 驗證），
  apkUrl 為 GitHub Release v65 穩定連結。
- 新增 tools/pack_apk_v66.sh：arm64 單架構（不含 x86_64 lib）、
  assets staged 排除 Data/MapTiles（assert 不存在才打包）、
  輸出 KaohsiungSim-arm64-v66.apk；build_il2cpp_universal.sh
  新增可選 ABI 參數（arm64-v8a 只編單架構，省建置時間）。
- 體積精算（zip 目錄，v65 78.19MiB）：剝 x86_64+內建地圖磚
  約 44.06MiB，省 34.13MiB（重打包/簽名差異忽略，實測以 v66 為準）。
- 驗證：bash -n 兩腳本 PASS、required_pack_gate_test ALL PASS、
  check_csharp PASS。未建置 v66、未發布；下一步 bump
  UpdateChecker 66/7.5（現 65/7.3，manifest 7.4 小不一致一併修正）、
  Android 匯出、pack_apk_v66.sh、三路徑首開模擬後發布。

## 09:48 輪進度：階段 4 前置接線完成（未移資產、未發布）
- 新增 Core/ModelPackLogic.cs 純邏輯：舊站來源決策
  已下載 models 包 > APK 內建 GLB > 程序版帝冠舊站；
  ModelPackSession 快照協調 GLB 載入與 tile 程序版建置競態
  （包 session 中途裝好不重疊、不消失，GLB 下次啟動接手）。
- MeshyOldStation 改 ResolveDownloaded("Models/old_station_meshy.glb")
  優先、載入失敗退回內建；LandmarkBuilder 無 GLB 時恢復建
  程序版舊站（原停用 return true 已改決策式）。
- 內建是否存在以 DataPackPaths.BuiltInOldStationModelIncluded
  常數宣告（現 true，行為不變；Android jar 路徑無法同步探測）。
  階段 4 正式執行時：常數改 false + 重新匯出 + pack staging
  排除 Models/ 且 assert 常數一致 + models 包 catalog 條目上傳，
  四者同批。忘改常數的失敗模式為重疊（fail-visible）。
- 驗證：tools/model_pack_logic_test.py ALL PASS（11 情境）、
  check_csharp PASS。未跑 Unity 建置（主對話道路淨空作業中，
  避免搶 Library）；未驗證：真機、models 包下載流程（包未建）。

## 10:03 輪進度：models 包已產出（未上傳、未發布）
- 主對話道路淨空新一輪進行中，本輪避開 MapTiles 與 Unity 建置，
  做階段 4 的 models 資料包：build_data_packs.py 新增 models 包
  （全量模式第三參數 / --models-only 只產 models，不重建 map/audio）。
- ContentPacks/models-v1.zip：3,676,385B，sha256
  077d8ccc38516a7399801b2d4fd2b66c04b9b6d36e5614164594c9dd60001ffc，
  內含 Models/old_station_meshy.glb（ResolveDownloaded 路徑）+ manifest；
  update/models-pack.json 片段已產（url 待託管填入）；
  publish_cloudflare.py FILES 已加 packs/models-v1.zip。
- 驗證：重跑產包 sha 不變（deterministic）；解壓安裝模擬 PASS
  （glb 與內建來源逐位元一致、manifest/fragment sha 一致）；
  model_pack_logic_test / datapack_logic_test ALL PASS。
- 未做：上傳 Cloudflare、version.json 加 models 條目、常數改 false
  與移除內建 glb——四者須與 v66 同批，避免現行 v65 客戶端行為改變。
  現行發布仍 v65（GitHub Release 穩定連結，無到期問題）。真機未驗證。

## 10:18 輪進度：階段 3 前置接線完成（未移資產、未發布）
- 主對話道路淨空作業中（MapTiles 持續更新），本輪避開 Unity 建置，
  做階段 3（廣播音檔移出 Resources）前置，鏡像階段 4 模式：
  新增 Core/AudioPackLogic.cs 純邏輯 + DataPackPaths.BuiltInAudioIncluded
  常數（現 true，行為不變）；AnnouncementPlayer 改決策式——瘦身版
  不試不存在的 Resources、載入失敗不標 missing（audio 包中途下載
  完成後同一片段可重試，不被永久擋住；原 missing 標記在瘦身版
  會造成包到貨後仍無聲，已修）。
- 新增 tools/audit_audio_pack.py 前置稽核閘門：實測 audio-v1.zip
  44 段與 Resources/Audio 44 段逐位元一致、無缺段/多段，ALL PASS
  ——階段 3 移除內建音檔的覆蓋條件已滿足。
- 驗證：tools/audio_pack_logic_test.py ALL PASS（4 情境）、
  audit_audio_pack ALL PASS、check_csharp PASS。未跑 Unity 建置
  （避開主對話 Library）；真機未驗證。
- 現行發布 v65 複驗：GitHub Release APK 連結 200、Content-Length
  81,983,104 與 version.json 一致，穩定連結無到期問題。
- 階段 3 正式執行（與 v66 同批）：常數改 false + 移除
  Resources/Audio + 重新匯出；audio 包已上線不需重傳。

## 10:33 輪進度：v66 打包前置閘門（未打包、未發布）
- 新增 tools/pack_preflight.py（fail-closed）：打包前驗證
  UpdateChecker.CurrentVersionCode/Name 與打包版一致（防忘 bump
  更新迴圈）、staging 排除資產與 BuiltInOldStationModelIncluded /
  BuiltInAudioIncluded 常數一致（防舊站重疊/廣播永遠無聲）、
  排除內建 MapTiles 時 RequiredPackGate 必須存在。
- pack_apk_v66.sh 已接線：開頭跑 preflight（66/7.5/--exclude-maptiles），
  結尾斷言 APK 不含 lib/x86_64/ 與 assets/Data/MapTiles/。
- 驗證：tools/pack_preflight_test.py 12 情境 ALL PASS；現況實跑
  正確 FAIL（CurrentVersionCode=65/7.3 尚未 bump，證明閘門有效）；
  bash -n PASS。主對話車站 v66fix/map-v3 進行中，本輪避開 Unity 建置。
- 現行發布 v65 複驗：GitHub Release 連結正常（見本輪紀錄），
  穩定連結無到期問題。真機未驗證。

## 10:48 輪進度：map-v3 驗證 + 資料包發布閘門（未上傳、未發布）
- 主對話 10:27–10:32 產出 map-v3（7,212,959B，sha256 404ed609…dd4）：
  本輪逐檔比對與 StreamingAssets 圖磚逐位元一致（2036 條目、0 缺漏
  0 不一致）；audit_road_clearance --strict 重跑：built 24,876、
  車行道路侵入 worst10 空（0）、intrude_path_only 2,633（步道/service
  設計不淨空）。
- 新增 tools/verify_data_packs.py 發布前閘門（fail-closed）：片段
  data-packs.json 對包檔大小/sha256、zip 完整性、路徑穿越、包內
  manifest id/version/fileCount 與逐檔 sha/大小、條目集合無多無少。
  合成測試 6 情境 ALL PASS（tools/verify_data_packs_test.py）；
  真包實跑 PASS：map v3 / audio v1 / models v1。
- publish_cloudflare.py FILES 補 packs/map-v3.zip（保留 map-v2 給
  現行 v65 manifest）；py_compile PASS。未上傳、未改 version.json，
  待 v66 同批（bump 66/7.5 + 常數/資產移除 + 打包）。
- 現行發布 v65 複驗：GitHub Release 連結 200、81,983,104B 一致。
  真機未驗證。

## 11:03 輪進度：發布交易閘門 + 上傳順序修正（未打包、未發布）
- 主對話車站淨空截圖進行中，本輪避開 Assets/Unity 建置，修發布
  交易缺口：publish_cloudflare.py 原 FILES 順序 version.json 在
  資料包之前，manifest 可能先上線而包未傳完，客戶端下載失敗
  （自動更新卡住同類風險）；且發布前無一致性檢查。
- 新增 tools/verify_publish_manifest.py（fail-closed）：version.json
  版號/apkUrl 含 /v<code>/ 防指舊版、dataPacks 本機包 sha/大小
  逐位元一致、data-packs.json 片段不漂移、catalog 依賴與
  downloadUrl 本機存在、--live 防降級（線上版號>本機擋下；同版
  apkUrl/包 sha 須一致）+ apkUrl HEAD 大小核對。合成測試
  tools/verify_publish_manifest_test.py 14/14 ALL PASS。
- publish_cloudflare.py：FILES 改 packs -> catalog ->
  version.json 最後；main() 上傳前跑本地 preflight（不含線上
  防降級，同版換包如 v65 換 map-v3 為合法發布），FAIL 不上傳。
- 實跑 --live：線上 v65 與本機一致、map v3/audio v1 sha 一致、
  GitHub Release APK HEAD 200 / 81,983,104B 一致，RESULT PASS
  0 errors 0 warnings，穩定連結無到期問題。真機未驗證。
