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
