# v34 遊戲內自動更新（2026-12-14）

## 本版內容
- 啟動時檢查版本端點：GitHub raw `update/version.json`
  （transport-similator main），versionCode 較新跳更新提示，
  遊戲內下載 APK（進度顯示）後觸發系統安裝，資料保留。
- Android：manifest 加 `REQUEST_INSTALL_PACKAGES`；自製
  `UpdateApkProvider`（ContentProvider，免 AndroidX FileProvider，
  手動打包 dex 無 AndroidX）；Android 8+ 未允許安裝未知來源時
  先導向系統設定頁，回來再按一次。
- JNI 以反射呼叫（asmdef 無法引用 UnityEngine.AndroidJNIModule，
  直接用型別編譯 CS1069）。
- 發布流程 `tools/publish_update.sh`：每版打包上傳後產生
  `update/version.json` 並推 GitHub；bump 須同步
  UpdateChecker.CurrentVersionCode、pack 腳本 versionCode。
- 簽名固定 `~/unity-build/manual-apk/debug.keystore`，覆蓋安裝
  不需解除安裝（v34 起；v33 以前無更新功能，首次仍手動裝）。

## 驗證
- check_csharp PASS；Linux 建置 Succeeded errors=0；自測截圖
  menu/driving/interior/metro-v34 無例外；log `[Update] check
  failed: 404`（version.json 尚未推送時靜默失敗，符合設計）。
- Android 匯出 Succeeded errors=0；APK v34 versionCode 34/4.3、
  96MB、arm64+x86_64、libil2cpp 雙架構重編、簽名通過，
  sha256 8071adfb0d8e12d6f568929ac8da926d10a4d4ecb4d0b8559ada43e4e7264e4e；
  aapt2 確認 manifest 含 REQUEST_INSTALL_PACKAGES 與 provider。
- 下載（Muse 儲存，2026-12-16 20:11 CST 到期，任何人有連結可下載）：
  https://muse.ai/files/1543908505467031/1479340137051636/jxv0p8ie817dmfzub6cz3o3c/KaohsiungSim-universal-v34.apk

## 誠實標註
- 首次需手動安裝 v34，之後新版才會遊戲內自動更新。
- APK 連結為 Muse 儲存約 2 天到期；過期後舊版下載更新會失敗，
  每版發布必須更新 version.json，長期應改穩定主機。
- 未驗證：真機更新下載/安裝流程、未知來源授權跳轉、覆蓋安裝
  資料保留、觸控/幀率/廣播發聲。
