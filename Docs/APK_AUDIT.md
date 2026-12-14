# APK 打包清查報告（2026-12-14）

## 結論
所有舊安裝包開不了的主因已定位兩項；v11 是第一個 metadata 與 libil2cpp 一致重編的包，
靜態驗證全過，但**真機啟動仍未驗證**，需使用者實測才能宣稱修好。

## 根因 1（v9/v10 確定，v3–v7 另有 R 類別問題）：metadata 與 libil2cpp 不一致
手動打包只換 assets、不重編 IL2CPP。程式改版後 global-metadata.dat 更新，
libil2cpp.so 仍是舊版 → 啟動即閃退（IL2CPP metadata 版本/佈局不符）。

證據（APK 內檔案大小）：
- v8：metadata 6,732,040 / libil2cpp 55,684,024
- v9：metadata 6,734,504（已變）/ libil2cpp 55,684,024（未變）
- v10：metadata 6,734,740（已變）/ libil2cpp 55,684,024（未變）
- v11：metadata 6,735,108（02:31 產生）/ libil2cpp 55,714,264（02:33 重編）→ 一致

規則：**每次匯出後必須重編雙架構 libil2cpp 才能打包**（build_il2cpp_universal.sh），
打包前檢查 metadata 與 libil2cpp 時間戳，il2cpp 必須晚於 metadata。

## 根因 2（v3–v7）：GameActivity/AndroidX R 類別缺失
手動打包漏 AGP 生成的 R 類別，啟動 NoClassDefFoundError。v8 起改 UnityPlayerActivity
（dex 208 類、androidx 引用 0）已排除。

## 官方 Gradle 為何跑不起來（已最小重現）
- 空目錄跑 Gradle 9.3.1 `help --no-daemon` 即失敗：Could not dispatch a message to the daemon。
- Gradle 9 即使 --no-daemon 也 fork single-use daemon，靠 loopback TCP 通訊。
- 本沙盒 loopback 子程序通訊異常（實測 python socket：連線送達、回覆逾時；
  daemon 註冊表被清、daemon 自行停止）。
- --foreground：daemon 起得來但 client 連不上，逾時。
- 結論：此環境無法跑官方 Gradle，非 JDK/proxy 問題（已排除）。手動打包是唯一路線，
  必須嚴格遵守根因 1 的重編規則。

## 手動打包逐項對照官方匯出（v11）
- Manifest：UnityPlayerActivity、meta-data 齊全、extractNativeLibs=true、GLES3、minSdk25/target34 ✓
- resources.arsc Stored ✓；.resource/.json Stored ✓；.split/.assets 壓縮（與 AGP 一致）✓
- dex：208 類含 UnityPlayerActivity、無 androidx ✓
- native：arm64+x86_64 libunity/libil2cpp/libmain/lib_burst_generated/libc++_shared ✓
- 簽名 v2/v3 驗證通過、zipalign 通過 ✓
- 缺 META-INF/com.android.games.engine.build_fingerprint（僅 Play 遊戲服務用，不影響啟動）
- v11 sha256 398ec68eba1161cbf7770fc5df0bcae5f13c7e51c4612d4e1d721f883f5cc7e4

## 未驗證
真機/平板/雷電啟動、觸控、幀率、廣播發聲。若 v11 仍閃退，下一步需 logcat
（adb）或 BootDiagnostics 截圖區分 native/managed 層。

## 建置環境卡點（2026-12-14 12:46 輪）
- Licensing Client 啟動即 Bus error（zombie）、Editor 報 channel 不存在，
  根因是 /tmp（512MB tmpfs）被 APK 解包暫存塞滿 100%，非授權失效。
  建置前先 `df -h /tmp`；APK 解包與 git clone 不要放 /tmp
  （GitHub clone 已移到 ~/transport-similator-repo）。
- Android 匯出需 unset http(s)_proxy，否則 SDK Manager 抓遠端清單失敗、
  CheckAndroidSDK 階段 Build Failed。
