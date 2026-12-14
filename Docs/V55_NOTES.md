# v55 更新包完整性驗證（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- 新增 `Assets/Scripts/Core/UpdateIntegrity.cs`（純邏輯，無
  UnityEngine 依賴）：SHA-256 正規化/串流計算、APK 驗證
  （>50MB、PK 開頭、大小比對、雜湊比對）。
  - 舊 manifest 無 `apkSha256`/`apkSizeBytes`（v38 形狀）：
    相容放行，維持 v40 基本檢查，不擋死舊更新路徑。
  - manifest 有雜湊但格式錯誤：fail closed，明示發布錯誤，
    不安裝未驗證檔案。
- `UpdateChecker` 接線：解析 `apkSha256`/`apkSizeBytes`，
  下載後顯示「驗證檔案中」再逐位元組驗證，失敗原因區分
  截斷/大小不符/雜湊不符/連結失效（取代 v40 僅大小+PK）。
- `tools/publish_update.sh`：自動偵測
  `Builds/Android/KaohsiungSim-universal-v<VC>.apk`
  （或 `APK_FILE=` 指定）計算雜湊+大小寫入 version.json；
  `APK_FILE` 指定但不存在直接失敗不發布；偵測不到警告照舊。
  新增 `KSIM_ROOT` 覆寫供暫存目錄測試（預設路徑不變）。
- 版號 bump 55 / 6.4（UpdateChecker、pack/run_selftest
  腳本由 v54 複製，diff 僅版號、bash -n 通過）。

## 驗證證據
- `tools/update_integrity_test.py` ALL PASS 9 項（Mono 編譯
  真邏輯：正規化、驗證通過、舊 manifest 相容、雜湊/大小
  不符、壞雜湊格式、截斷、非 APK、檔案不存在）。
- publish_update.sh 暫存目錄實測：假 APK 雜湊/大小正確寫入
  version.json 並與 hashlib 獨立計算一致；APK_FILE 不存在
  exit=1 不發布；現行 update/version.json 未被觸碰（仍 v38）。
- 回歸：building_template / performance_budget / catalog_logic /
  content_planner / datapack_logic 皆 ALL PASS；
  check_csharp PASS（靜態自檢）。

## 卡住（沿用 v42–v54，夜間禁止授權操作）
- Unity Editor 授權失效未解：未嘗試建置；Linux 自測截圖、
  Android 匯出、pack_apk_v55 待授權恢復。UpdateChecker 接線
  僅經靜態自檢，未經 Unity 編譯/player 流程。
- 發布仍待核准：update/version.json 仍 v38（apkUrl 約
  2026-12-16 22:32 CST 到期，距今逾 24 小時，未達換連結
  門檻；夜間不做授權上傳）。發布時直接發最新版（略過
  v39–v54），含 v40 卡 0% 修復至 v55 完整性驗證；
  上傳 APK + map/audio 資料包後
  publish_update.sh 55 6.4 <apkUrl> <notes>
  （MAP_PACK_URL/AUDIO_PACK_URL 注入；雜湊自動帶入）。

## 誠實標註 / 未驗證
- v55 尚未建置成 APK；真機下載/驗證/安裝、觸控/幀率/
  廣播發聲皆未驗證。完整性保證要等新 manifest 發布後，
  且使用者先裝上含 v55 的版本，後續更新才逐位元組驗證；
  從 v38 直跳的該次下載仍只有 v40 基本檢查（舊版程式限制）。
- 下一階段候選：地標/車站特區註冊、乘客/站柱註冊、
  明細實際生成數量測、Platform 商店權益來源。
