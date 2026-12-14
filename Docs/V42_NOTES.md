# v42 資料包原子安裝（2026-12-15 夜間實作，建置/發布待處理）

## 完成項
- `Content/DataPackLogic.InstallPack` 原子安裝：解壓暫存 → 核對 manifest
  id/version 與每檔 size/sha256（不動既有安裝）→ 被覆蓋/stale/舊 manifest
  先搬備份目錄 → 搬入新檔；任一步失敗回滾，舊包保持原狀。
- `tools/datapack_selftest.py` 新增情境 E（逐檔 sha256 不符拒裝、舊包保留）。
- 版號 bump 42 / 5.1（UpdateChecker、`tools/pack_apk_v42.sh`、
  `tools/run_selftest_shots_v42.sh` 由 v41 複製改版號）。
- `tools/check_csharp.py` 白名單補 UnityWebRequest/UnityWebRequestAudio 模組
  （v41 新增 asmdef 引用後自檢誤報）。

## 驗證證據
- check_csharp PASS（括號/asmdef/禁用 API/資料契約 83 去46/返45、紅線25/25）。
- 新增免 Editor 授權的純邏輯測試 `tools/datapack_logic_test.py`
  （Unity 內附 Mono mcs 編譯 JsonMini+DataPackLogic+harness）ALL PASS 11 項：
  v1 安裝、v2 升級+stale 清除、壞逐檔 sha 拒裝且 v2 完整、無 tmp/backup 殘留、
  zip-slip 拒裝且 root 外無 evil.txt、舊包完整。

## 卡住（需早上處理，夜間禁止授權操作）
- Unity Editor 授權失效：Linux 建置兩次皆 exit 198
  「No valid Unity Editor license found」（v41 於 2026-12-14 16:30 UTC 仍可建；
  重啟 LicensingClient 後仍 404 entitlement）。因此本輪無法：
  Linux player 自測截圖、datapack_selftest A–E 實機流程、Android 匯出、
  pack_apk_v42 打包。授權恢復後依序執行上述四步再發布。
- 發布仍待核准：update/version.json 仍為 v38（apkUrl 約 2026-12-16 14:32 UTC
  到期，距本輪約 45 小時，未達 24 小時換連結門檻；且夜間不做授權上傳）。
  發布時直接發 v42（略過 v39–v41，避免版號回寫），含 v40 卡 0% 修復與
  v41 資料包、v42 原子安裝；上傳 v42 APK + map/audio 資料包後
  publish_update.sh 42 5.1 <apkUrl> <notes>（MAP_PACK_URL/AUDIO_PACK_URL 注入）。

## 誠實標註 / 未驗證
- v42 尚未建置成 APK；真機下載/解壓/更新、觸控/幀率/廣播發聲皆未驗證。
- 原子安裝僅以 Mono 獨立邏輯測試驗證，未經 Unity player 流程（情境 E 待跑）。
