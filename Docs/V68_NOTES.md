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
