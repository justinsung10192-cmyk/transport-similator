# v62 商店 receipt 驗證契約（2026-12-15 06:18 輪，建置/發布待授權恢復）

## 完成項
- 新增 Content/StoreReceiptLogic.cs（純邏輯、無 UnityEngine 依賴）：
  - 安全邊界：本機 receipt/token 永遠不授予權益；只有自家後端向
    Google Play/App Store/Steam 驗證後的 verdict 才可寫入權益。
  - BuildVerificationRequest：來源限 google-play/app-store/steam
    （dev/local 不是商店）；pack/product/transaction id 字元集
    [a-z0-9._-]、長度與 `..`/首尾點檢查；token 16–8192 字元、
    無空白/控制字元；不合規回 null，problems 不含 token 內容。
  - ParseVerdict：fail-closed——verified 非布林 true、packId/source
    與請求不符、grantedAtUnix 超未來偏差（沿用 v61 300s）、
    revoked 型別錯誤、壞 JSON 一律回 null（不授予也不移除，
    後端/網路異常不誤收回已購權益）。revoked=true 或到期
    （expiresAtUnix <= now）回 Granted=false/Revoked=true。
  - ApplyVerdict：授予寫入 v61 紀錄形、續訂取代同 packId+source
    舊紀錄；撤銷/到期只移除同來源（其他來源同包權益保留）；
    null verdict 原樣不動檔；既有壞 JSON 視空清單重建；
    舊字串條目與其他紀錄保留（紀錄只留四欄）。
- 版號 bump 62 / 7.1（UpdateChecker、pack/run_selftest 腳本由 v61
  複製，diff 僅版號、bash -n 通過）。

## 誠實標註（未接線）
- 後端與商店帳號尚未接線（需使用者商店帳號與後端部署決策，
  且先不要花錢）；Platform 層之後只負責拿 receipt、POST 請求、
  ApplyVerdict 落檔。未接線前付費 DLC 不應正式販售。
- verdict 本身未簽章：傳輸須走 HTTPS 至自家後端；若日後需離線
  驗證，再加後端簽章（HMAC/非對稱）欄位，契約已預留擴充。

## 驗證證據
- catalog_logic_test 28 項 ALL PASS（新增 8 項：receipt-request
  ok/rejects、verdict granted/fail-closed/revoked-expired、
  apply grant/revoke-keeps-other-source/null-unchanged/
  corrupt-rebuilt；apply 結果以 ParseEntitlements 讀回驗證）。
- 回歸：performance_budget / content_planner / datapack_logic /
  update_integrity / building_template 皆 ALL PASS；check_csharp
  PASS（靜態自檢，非 Unity 編譯）。

## 卡住（沿用 06:03 實測，本輪未重探授權）
- Unity Editor 授權仍失效（06:03 batchmode exit 198
  「No valid Unity Editor license found」）：Linux 自測截圖、
  Android 匯出、pack_apk_v62 待使用者重新啟用授權。
  v42–v62 共 21 版程式僅經 Mono 純邏輯測試 + 靜態自檢，
  未經 Unity 編譯/player 流程。
- 發布待核准且被建置卡住：update/version.json 仍 v38
  （apkUrl 約 2026-12-16 22:32 CST 到期，距 06:18 約 40 小時，
  未達 24 小時換連結門檻，本輪未動）。授權恢復後直接打包
  發布最新版（略過 v39–v61），含 v40 卡 0% 修復至 v62。
- 真機未驗證：下載/更新、觸控/幀率/廣播、串流彈入皆未驗證。

## 下一階段候選
- 授權恢復後：建置 v62、截圖自測、打包發布、delta log 校準
  特區/紅樓全量註冊。
- 未恢復前：明細實際生成數量測、verdict 簽章欄位設計。
