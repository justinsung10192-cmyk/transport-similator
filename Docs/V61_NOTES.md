# v61 權益紀錄驗證（2026-12-15 06:03 輪，建置/發布待授權恢復）

## 完成項
- CatalogLogic.ParseEntitlements 新增紀錄形（商店層寫入格式）：
  {"id","source","grantedAtUnix","expiresAtUnix"}。source 必填且須在
  白名單（google-play/app-store/steam/dev/local），未知來源 fail-closed
  跳過；expiresAtUnix 有值須 > now（訂閱到期/退款撤銷靠此收回），
  無值為永久（買斷）；grantedAtUnix 不得晚於 now+300s 偏差
  （EntitlementClockSkewSeconds，防未來偽造/時鐘異常）。
  無效條目逐筆記入 problems；舊字串條目永久有效（向後相容）。
- DataPackManager 傳入 UTC now 並逐筆 log [Catalog] ENTITLEMENT 問題。
- 版號 bump 61 / 7.0（UpdateChecker、pack/run_selftest 腳本由 v60
  複製，diff 僅版號、bash -n 通過）。

## 誠實標註（防偽邊界）
- 本機 entitlements.json 可被裝置持有者竄改；本輪只做格式/來源/
  時效紀律，真正的防偽靠商店 receipt 伺服器驗證（Platform 層
  待接，需商店帳號與後端，未接線前付費 DLC 不應正式販售）。

## 驗證證據
- catalog_logic_test 20 項 ALL PASS（新增 entitlement-records：
  有效訂閱/永久/舊字串放行、到期/未知來源/未來授予/無 id 跳過
  並記 4 問題；entitlement-clock-edges：偏差邊界放行、到期恰等
  now 視為到期）。
- 回歸：performance_budget / content_planner / datapack_logic /
  update_integrity / building_template 皆 ALL PASS；check_csharp
  PASS（靜態自檢）。

## 卡住（06:03 已實測，非沿用舊訊息）
- Unity Editor 授權仍失效：06:03 batchmode 探測 exit 198
  「No valid Unity Editor license found」、entitlement 404
  （0 entitlement groups）。需使用者重新啟用授權（登入 Unity
  帳號）後才能：Linux 自測截圖、Android 匯出、pack_apk_v61。
  v42–v61 共 20 版程式僅經 Mono 純邏輯測試 + 靜態自檢，
  未經 Unity 編譯/player 流程。
- 發布待核准且被建置卡住：update/version.json 仍 v38
  （apkUrl 約 2026-12-16 22:32 CST 到期，距 06:03 約 40 小時，
  未達 24 小時換連結門檻，本輪未動）。授權恢復後直接打包
  發布最新版（略過 v39–v60），含 v40 卡 0% 修復至 v61；
  上傳 APK + map/audio 資料包後 publish_update.sh 61 7.0
  <apkUrl> <notes>（MAP_PACK_URL/AUDIO_PACK_URL 注入）。
- 真機未驗證：下載/更新、觸控/幀率/廣播、串流彈入皆未驗證。

## 下一階段候選
- 授權恢復後：建置 v61、截圖自測、打包發布、delta log 校準
  特區/紅樓全量註冊。
- 未恢復前：明細實際生成數量測、Platform 商店層介面定義
  （receipt 驗證契約，不接真商店）。
