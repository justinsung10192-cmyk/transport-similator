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

## 建置發布（2026-12-15 06:53，授權恢復後）
- Linux player 自測截圖 menu/driving/interior/metro-v62.png 親檢通過，
  FareTest PASS、無 Exception、[Update] current=62。
- 首次 Unity 編譯抓到 asmdef 缺引用：MapStreaming/Routes 補
  KaohsiungSim.Content 引用後通過（夜間靜態檢查未抓到）。
- Android 匯出成功，手動打包重編 libil2cpp 雙架構，簽名 v2/v3 驗證通過。
- APK 原 105.9MB 超上傳上限 413；改壓縮 StreamingAssets JSON
  （移除 aapt2 -0 json，pack_apk_v62.sh 已同步）降至 81,942,144 bytes，
  sha256 eb7fdda2e61851c2e376502dcaf85e46041215b2d6e69e4f216c6fd9097e3760。
- 發布：version.json+catalog.json 推 GitHub（commit 8abaa410），
  live 讀回 versionCode 62、catalog HTTP 200；程式碼同步 commit 9f75fedf
  （廣播音檔未推）。dataPacks url 仍空，遊戲沿用內建資料，
  Cloudflare 託管之後遷移（使用者 06:52 決定、06:53 先發布）。
- 未真機驗證：JSON 壓縮後 Android 讀取、自動更新下載安裝、觸控/幀率/廣播。
