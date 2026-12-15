# v68（開發中，未打包）：分段升級 apkVariants

## 背景
v67 修復 50MiB 更新下限，但跳過 v67 的 v65/v66 用戶會直接被
提示最新版，單一 apkUrl 時每一版都必須 >50MiB 雙架構過渡包
（V67_NOTES 12:33 輪）。本輪做分段升級機制，讓新客戶端可走
瘦身包、舊客戶端仍走過渡包。

## 內容（2026-12-15 12:48 輪次）
- `Core/UpdateVariantLogic.Select(root, clientVersionCode)`：
  manifest 可帶 `apkVariants[]`（id / minClientVersionCode /
  maxClientVersionCode / apkUrl / apkSha256 / apkSizeBytes）。
  符合範圍且 https+雜湊+大小齊全才挑，多個符合取範圍最窄；
  挑不到退回頂層 apkUrl（舊 manifest 行為不變）。
- `UpdateChecker` 改用 Select 取得 apkUrl/雜湊/大小並 log variant。
  v65–v67 客戶端不認識 apkVariants，自動用頂層過渡包；
  v68+ 才能挑 `minClientVersionCode:68` 的瘦身 variant。
- 發布閘門 `verify_publish_manifest.py` 新增 variant 檢查：
  id 不重複、範圍不重疊、url 指向本版、雜湊必填；瘦身
  （<=50MiB）variant 的 min 必須 >=68，否則 FAIL。頂層
  >50MiB 下限閘門維持不變（舊用戶永遠走頂層）。

## 之後發布形狀（v68 起）
- 頂層：雙架構過渡包 >50MiB（給 <=v67）。
- apkVariants[slim]：arm64 瘦身包 ~32MB，min=68（給 v68+）。
- 需兩個 APK 同版號上傳（檔名皆含 v<versionCode>，如
  KaohsiungSim-universal-v68.apk 與 KaohsiungSim-slim-v68.apk）；
  pack 腳本與 publish 流程的雙包支援待打包輪補上。

## 驗證
- `tools/update_variant_test.py` 8/8 PASS（v68 挑瘦身、v65/v67
  退頂層、壞 variant 跳過、最窄優先、舊 manifest 相容）。
- `tools/verify_publish_manifest_test.py` 22/22 PASS（新增
  4 個 variant 情境）。
- `tools/check_csharp.py` PASS；update_integrity_test ALL PASS。
- 本輪未跑 Unity 建置（主對話 v67 發布進行中，避免 Library
  衝突）；未打包、未發布、真機未驗證。

## 發布狀態備註（12:48 輪查證）
- v67 APK 已在 GitHub Release（61,303,672B，sha256 與本機一致，
  HEAD 200）；但線上 manifest（Cloudflare 與 GitHub raw）查證時
  仍為 v66，主對話 `publish_cloudflare.py --manifests-only`
  進行中，本輪未介入。

## 13:03 輪次：雙包 manifest 產生器
- 新增 `tools/make_version_manifest.py`：從本機 APK 實檔算
  sha256/大小產生 version.json（頂層 universal + apkVariants[slim]，
  dataPacks 沿用現行 manifest），取代手寫雜湊。fail-closed 閘門：
  檔名/URL 版號與檔名一致、頂層 >50MiB（v>=67）、slim 小於頂層、
  slim <=50MiB 時 minClient>=68、拒絕降級產生；寫入前以
  verify_publish_manifest 對暫存 root 全檢，--dry-run 只印不寫。
- 驗證：`tools/make_version_manifest_test.py` 10/10 PASS（假包用
  sparse 檔，/tmp tmpfs 僅 512M 實寫會塞爆）；以真實 v67 APK
  dry-run 還原 sha256 3fb0c205…/61,303,672B 與線上 manifest 一致，
  verify PASS。現行 version.json 未動（v67 發布中）。
- v68 打包仍待：bump 68/7.7、雙匯出（universal + arm64-only slim）、
  兩包同上 GitHub Release 後用本工具產生 manifest 再發布。
  未打包、未發布、真機未驗證。

## 13:33 輪次：slim 包產生器（雙包齊備）
- 新增 `tools/make_slim_apk.sh <universal> <slim-out>`：由雙架構
  universal 剝除 `lib/x86_64/*` + 舊簽名後 zipalign、同一
  keystore 重簽，免第二次 Unity 匯出/libil2cpp 重編，保證兩包
  同版號同程式碼。fail-closed：輸入須雙架構且過 verify、
  輸出無 x86_64、versionCode/Name 與輸入一致、大小 < 輸入、
  過 arm64 verify 閘門。
- 實產 `Builds/Android/KaohsiungSim-slim-v68.apk`：
  32,111,004B、sha256 fbaa8d18…、versionCode 68/7.7、
  verify arm64 PASS（universal 61,315,960B ce6da38a… 雙架構 PASS）。
- `make_version_manifest.py` 雙包 dry-run verify PASS
  （頂層 universal + apkVariants[slim min=68]），未寫入
  version.json、未上傳——v68 發布由主對話進行中，避免競態；
  發布時兩包同上 GitHub Release v68 後以該工具產生 manifest。
- 負向測試：以 slim 為輸入正確被拒；update_variant_test 與
  verify_publish_manifest_test 22/22 ALL PASS。
- 真機未驗證（slim 安裝/更新流程待真機）。

## 13:10 真機安裝 bug 修復 + 主頁精緻化（已打包待 Release）
- 平板真機 ERROR：`[Update] install launch failed: ArgumentException
  Object[] cannot be converted to AndroidJavaObject[]`。根因：舊版以
  反射 Invoke 呼叫 AndroidJavaObject 的 params object[] 方法，
  IL2CPP binder 型別轉換失敗，安裝 intent 永遠開不起來（下載本身正常）。
- 修復：啟用 com.unity.modules.androidjni、UI asmdef 引用
  UnityEngine.AndroidJNIModule，UpdateChecker 改強型別
  AndroidJavaObject/AndroidJavaClass 直接呼叫，全面移除反射 JNI
  （全 Scripts 掃描無同類用法）。新增回歸閘門
  tools/update_installer_static_test.py（禁止反射 JNI 模式），
  已接進 pack_apk_v68.sh。
- 主頁精緻化：頂欄標題+版本徽章、路線卡片（83/紅線徽章、站數、
  備註）、資料包狀態列、底部明確按鈕（玩法說明/設定/檢查更新/
  使用者條款）；法律面板可捲動，含使用者條款/隱私/免責/
  資料來源與致謝（OSM ODbL、Meshy CC BY 4.0、Wikimedia）；
  首次啟動同意流程（ksim_terms_v1，未同意點路線會再跳條款）；
  設定顯示播報/陰影狀態（PlayerPrefs 保存，HUD 讀取）；
  檢查更新手動觸發（無新版/失敗都有回報）。
- 驗證：check_csharp、update_installer_static、update_variant、
  update_integrity 全 PASS；Android 匯出 Succeeded errors=0；
  Linux player 主頁截圖親檢（Builds/selftest-v68/menu-v68.png，
  首次條款面板+卡片+按鈕列正常）；pack 閘門全 PASS。
- 真機安裝 intent 未驗證（需平板實測更新到 v68 後再更新一次，
  或手動裝 v68 後驗證下版遊戲內更新）。

## 13:48 輪次：slim 新鮮度閘門（防 variant 出舊程式碼）
- 發現：主對話修安裝 bug 後重打包 universal（61,320,056B），
  13:33 產的 slim 已過期——libil2cpp.so/global-metadata 等
  4 項與現行 universal 不同，若直接發布，slim variant 用戶
  會拿到沒有安裝修復的舊版。
- 新增 `tools/check_slim_freshness.py`：slim 全部條目（除
  x86_64/簽名）必須與 universal 逐位元相同，否則 FAIL。
  測試 6/6 PASS；對現行兩包實跑正確 FAIL（4 項不同）。
- 已接進 `make_version_manifest.py` CLI：帶 --slim-apk 時
  先驗新鮮度，不過就拒絕產生 manifest（fail-closed）；
  make_version_manifest_test 10/10 PASS 不受影響。
- 發布 v68 前必做：universal 定版後以 make_slim_apk.sh
  重產 slim，再產生 manifest。本輪未動建置/發布（主對話
  重打包進行中），真機未驗證。

## 14:03 輪次：v68 已發布確認 + v69 雙包發布管線
- 查證：線上 manifest（Cloudflare /update/version.json）已為
  68/7.7、61,315,960B、sha256 4e7a0908… 與本機 universal 一致；
  slim（32,115,100B、79c97e0c…）新鮮度 PASS。slim 未上 Release、
  manifest 無 apkVariants——屬預期：v68 用戶不需再裝 v68，
  分段瘦身自 v69 manifest 起對 v68+ 客戶端生效。
- 新增 `tools/release_dual_package.sh <code> <name> <notes> [--dry-run]`：
  一條指令串 universal 閘門（雙架構+>50MiB）→ 重產 slim →
  新鮮度 → slim arm64 閘門 → 雙包 manifest（variants slim min=68），
  fail-closed；非 dry-run 拒絕 code<69。印出不可換序的發布步驟
  （兩包先上 Release、確認可下載、才發布 manifest）。
- 驗證：以 v68 兩包 dry-run 全程 PASS，產出 slim sha256 與現行
  slim 完全相同（79c97e0c…，管線可重現）；負向：v68 非 dry-run
  正確拒絕、v69 universal 缺失正確拒絕；現行 version.json 未動。
- 待真機：v68 手動覆蓋安裝後，遊戲內更新安裝 intent（下版驗證）、
  觸控/幀率/廣播。未打包新版、未發布。
