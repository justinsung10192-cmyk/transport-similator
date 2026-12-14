# 可駕駛雛形（2026-12-13 實作，待 Unity 授權啟用後建置實測）

## 已實作範圍

1. **地圖串流**（MapStreaming）：讀 `StreamingAssets/Data/MapTiles/manifest.json` + tile JSON
   （Android 用 UnityWebRequest），視野半徑載入（MobileSafe 5×5 / 其餘 7×7 分塊）、
   超出半徑+1 釋放 mesh 與碰撞註冊；每幀最多建置 1 塊守幀率。
   道路 ribbon（依 width_m、等級配色、寬路中心虛線）、建築佔地擠出（貼地、道路淨空檢測、
   高度用 height_m 或 suggested_height_m 估計）、綠地/水體/土地利用平面、軌道（道碴+雙鋼軌）、
   水道/海岸線、站牌節點柱。同材質合併 mesh、共用材質庫，釋放只銷毀 geometry。
2. **路線**（Routes）：83 去程 46 站/返程 45 站（含單邊站）、紅線雙向各 25 站解析
   （directions/stops/path_local_xz 以實檔欄位為準），站牌/車站標誌程序生成，
   站序追蹤（下一站/距離/到站/過站未停）。
3. **載具**（Vehicles）：公車自由駕駛（WASD 四鍵、畫面不顯示提示；觸控按鈕抽象介面；
   建築 AABB 碰撞）、捷運沿 path 行駛（三節編組、加減速/停站/開關門互鎖）、
   駕駛視角/車外視角切換、程序車體（車輪轉動/轉向、滑動車門）。
4. **NPC**：站牌候車、車輛接近招手、開門上下車走動、滿意度、
   急煞抱怨/平穩道謝/按鈴下車以文字氣泡呈現。
5. **HUD/選單**（UI）：下一站、距離、速度、導航箭頭、開關門/視角/選單按鈕、
   播報字幕、行程結算；主選單選 83 去/返、紅線雙向，含 ODbL 標註。
6. **Editor**：`KaohsiungSim/Setup Project`（Active Input Handling=Both、URP 資產建立、
   主場景自動組裝、Android 設定）、`KaohsiungSim/Build Android APK`、
   `KaohsiungSim/Run Data Self Test`。

## 誠實標註 / 已知限制

- 本機無 dotnet/mcs，僅以 `tools/check_csharp.py` 做括號平衡、asmdef 依賴、
  禁用 API 與資料契約靜態自檢；**不取代 Unity 編譯**，授權後第一步先編譯修錯。
- URP 資產以反射建立（避免編譯期綁死 API）；若建立失敗，材質自動退回內建管線
  Standard，遊戲仍可跑但光影品質較低，需在 Editor 確認 Graphics 設定。
- 中文字型用系統動態字型（Android Noto Sans CJK）；TMP 預設字型無 CJK 故未用。
- 建築高度 89% 為未知估計（suggested_height_m），立面/招牌/騎樓未做；
  地形全平面 y=0；捷運地下/高架段貼地行駛；碰撞為建築 AABB 近似。
- 語音播報目前只有字幕，真人錄音待使用者提供後以 AnnouncementPlayer.RegisterClip 掛入。
- 套件名 `com.kaohsiungsim.app` 為雛形佔位。
- Addressables 預下載分包尚未接入（雛形直接讀 StreamingAssets 核心走廊包）。

## 授權啟用後建置步驟

```bash
# 1. 靜態自檢（可選）
python3 tools/check_csharp.py

# 2. 資料自檢（Editor 內以執行時解析器驗證站數/manifest/tile 建置）
Unity -batchmode -nographics -quit -projectPath . \
  -executeMethod KaohsiungSim.Editor.DataSelfTest.RunBatch \
  -logFile Logs/selftest.log

# 3. 建 Android APK（內含 Setup：Input/URP/場景/PlayerSettings）
Unity -batchmode -nographics -quit -projectPath . -buildTarget Android \
  -executeMethod KaohsiungSim.Editor.BuildAndroid.BuildApkBatch \
  -logFile Logs/build-android.log
# 輸出：Builds/Android/KaohsiungSim.apk

# 4. 安裝實測（USB 偵錯）
adb install -r Builds/Android/KaohsiungSim.apk
```

首次以 Editor 開啟專案會自動生成 .meta 檔；若 URP 未生效，
手動確認 Project Settings > Graphics > Default Render Pipeline
指向 `Assets/Settings/UniversalRenderPipelineAsset.asset`，
以及 Player > Active Input Handling = Both。

## 資料來源

- OpenStreetMap / Overpass API（ODbL，© OpenStreetMap contributors），
  擷取與欄位說明見 `DataPipeline/README.md`。
- 路線站序以 OSM relation 為準（83 去 46/返 45、紅線 25/25 已與規格核對）。

## v6 優化批次（2026-12-13）

- 建築立面貼圖（窗/陽台/冷氣）、車輛細節、HUD 修正（上一批，本版進 APK）。
- OSM 店名招牌：具名商業建築臨路直式燈箱招牌，每分塊上限 28 面，
  店名為 OSM 真實標註，位置為重心朝最近道路偏移近似。
- NPC 深化：四種個性（通勤/學生/長者/旅客）影響步速、耐心、台詞與
  滿意度敏感度；久候放棄、過站未停抱怨、車廂擁擠反應；結算含久候放棄人數。
- 紅線車站/隧道：月台+黃色警戒線+月台門+雨棚柱列+懸掛站名牌+出入口
  （站點節點中心近似，地下/高架依站碼粗分）；OSM tunnel 段隧道環框、
  bridge/layer 段高架橋墩（軌道貼地近似，非真實高程）。
- 真人廣播接入：44 段紅線片段 Resources 非同步載入播放+字幕同步，
  缺段僅字幕；南下拼用北上片段。片段不上公開 GitHub。
- 地圖擴大：新增仁武、鳥松、橋頭整區，合計 14 區完整；
  分塊 926→1,215、要素 65,931→74,278（validate 0 failures）。
- 本機 Linux player 自測：選單/83 駕駛/紅線截圖、廣播 r04_next 播放 log、
  manifest 1,215 分塊載入。未驗證：真機畫面/觸控/幀率/廣播實際發聲。

## v8 啟動修復（2026-12-14）
- 根因：手動打包漏 AGP 生成的 AndroidX R 類別（dex 引用 androidx.*.R$* 共 38 類但無定義），
  GameActivity/AppCompat 啟動路徑 NoClassDefFoundError，診斷畫面出現前即崩（v4–v7）。
- 降級：UnityPlayerActivity（Activity 入口、無 AndroidX 依賴）、關 Swappy、
  內建 RP 取代 URP（移除 Resources URP 材質避免 Lit 變體爆炸）、
  Active Input=New（Both 不支援 Android）、link.xml 保留 InputSystemUIInputModule。
- v8 dex 208 類、androidx/R 引用 0；arm64+x86_64、GLES3、min25/target34、簽名 v2+v3 通過。
- 本機 Linux 自測：選單/83/紅線截圖、[Materials] urp=False lit=Standard、無例外。
- 未驗證：雷電/真機啟動（待使用者實測，先解除安裝舊版）。

## v9 優化批次（2026-12-14）
- 地圖擴區：新增大社區、岡山區、大寮區、燕巢區整區，合計 18 區完整；
  分塊 1,215→2,031、要素 74,278→93,019、約 28.1MB，validate 0 failures。
- 街道家具：主要道路路樹（每 tile 上限 120）與路燈（上限 80），
  確定性雜湊放置、路口淨空近似、合併 mesh。
- 建築屋頂細節：女兒牆、水塔、鐵皮加蓋、樓梯間（各有每 tile 上限），
  程序近似非逐棟查證。
- 站牌周邊：公車候車亭（遮棚/座椅/資訊牌/垃圾桶）、紅線月台座椅。
- 本機 Linux 自測：選單/83/紅線截圖（menu/driving/metro-v9.png），
  manifest 2,031 分塊載入，路樹/路燈/屋頂計數 log 正常，廣播 r04_next 播放 log。
- v9 APK 96MB versionCode 9/1.8，arm64+x86_64，簽名驗證通過；
  debug keystore 遺失重建，安裝前必須先解除安裝舊版。
- 未驗證：雷電/真機啟動、觸控、幀率、廣播實際發聲（v8 亦待實測）。

## v10 街道層批次（2026-12-14 07:46 輪）
- 街道斷面：主要/次要道路人行道帶（兩側各 1.9m/1.2m）+路緣深色邊帶，
  程序近似非 OSM sidewalk 實測；建築淨空仍以原路寬計。
- 台灣標線近似：主要路（含 tertiary）雙黃中心線、白邊線、寬路車道白虛線、
  路緣紅線間歇段（12m 畫/18m 空，依 id 相位）；次要寬路白中心虛線。
  虛線共用 AddDashes（整數週期，防浮點近無限迴圈）。
- 去過曝：地面/土地利用/人行道/牆面/屋頂配色依線性色彩空間壓暗，
  日光 1.15→1.0、環境光下修（v9 截圖整片米白為證據）。
- 本機 Linux 自測：選單/83/紅線截圖（menu/driving/metro-v10.png），
  manifest 2,031 分塊，廣播 r04_next 播放 log，無例外。
- 未驗證：真機啟動/觸控/幀率/廣播發聲；路口斑馬線未做（無路口資料）。
- v10 APK 已打包（2026-12-14 08:46 輪）：versionCode 10/1.9、96MB、
  arm64+x86_64、簽名 v2+v3 通過、UnityPlayerActivity 無 AndroidX；
  sha256 de7d44309f867060bf2950480f76cd1f501977582f1d3e0ec14ade4fe1904007。
  安裝前先解除安裝舊版（debug keystore 簽名）。真機啟動仍待使用者實測。

## v11 路口標線批次（2026-12-14 09:46 輪，待建置驗證）
- 路口斑馬線＋停止線：由 OSM 道路共享節點推導路口（去重近平行臂後
  ≥3 方向、≥2 條路、含主要道路），主要道路臂（寬 ≥8m）依橫交路半寬
  外推畫縱向白條（0.45m 條/間隔、帶深 3m）與停止線；匝道/高速/小徑不畫。
  每臂只由擁有該路段的 tile 繪製不重複；橫交路段歸屬其他 tile 時可能
  漏畫（per-tile 可判定路口約全域一半）。
- 離線複算（與 C# 同邏輯）：全圖 5,434 臂、645/2,031 分塊有斑馬線、
  單 tile 最多 59 臂（上限 120）、白條合計約 5.8 萬。
- 靜態自檢 check_csharp.py PASS（36 檔、資料契約 46/45/25/25、2,031 分塊）。
- **卡點：Unity 授權失效**。2026-12-14 10:04（Asia/Taipei）Linux 建置
  exit 198「No valid Unity Editor license found」；Licensing log 顯示
  MachineBinding 雜湊與授權檔不符（VM 機器身分已變更），07:51 的 v10
  建置時仍正常。需使用者以 Unity 帳號重新啟用 Personal 授權後才能
  建置/截圖自測/打包 APK；程式碼已同步至 ~/unity-build 待建置。
- pack_apk_v11.sh 已備（versionCode 11/2.0），授權恢復後依序：
  Linux 建置→自測截圖（menu/driving/metro-v11）→Android export→打包→上傳。
- 未驗證：v11 編譯、斑馬線實際畫面、真機啟動/觸控/幀率/廣播發聲。
- **已完成（2026-12-14 授權恢復後）**：Linux 建置成功、自測截圖
  menu/driving/metro-v11 無例外（斑馬線臂數 log 正常、driving 圖可見
  路口白條）、Android Gradle 匯出成功、手動打包 v11 APK
  （versionCode 11/2.0、96MB、sha256 398ec68e…）上傳交付；
  GitHub 已同步（commit cd722737，含先前未推的 tiles/docs，共 43 檔，
  音檔除外；raw_cache/__pycache__ 依 .gitignore 不推）。
- 未驗證：真機/雷電啟動、觸控、幀率、廣播實際發聲。

## v13 精進（2026-12-14）
票證（鎖卡特許扣款/月票/QR/敬老扣點）、LED 跑馬燈+車內 LED、捷運 P1-P4/B1-B6/EB
段位手柄、時刻表準點、勤務接續存檔、輪椅斜坡動畫、地下側後追蹤視角、
立面 9 種、招牌 42 面+橫式招牌、光影微調。詳見 Docs/V13_NOTES.md。
Linux 自測截圖 Builds/selftest/*-v13.png 無例外；APK v13 versionCode 13/2.2，
libil2cpp 雙架構重編，簽名驗證通過。真機未驗證。

## v14 里程計費（2026-12-14 11:46 輪實作、12:46 輪建置交付）
- 補 v13 未做兩段票：NPC 上車固定票種（依個性分布），下車依乘車里程扣款；
  公車逾 8 公里兩段（全票 30/學生 20/半票 16/敬老扣 16 點），
  捷運改 20–60 元里程級距（原誤用公車票價）。詳見 Docs/V14_NOTES.md。
- 靜態自檢 check_csharp.py PASS（37 檔）；離線票價邊界鏡像驗證 PASS；
  83 去程站間直線總長約 13.5km、紅線約 29.1km，兩段/上限級距可達。
- **卡點：Unity Licensing Client 初始化逾時**。11:50–12:03（Asia/Taipei）
  三次 Linux 建置皆 exit 199「Licensing initialization failed」，
  授權用戶端啟動後無回應；03:20 UTC entitlement 曾正常回應，研判用戶端卡住
  而非授權失效。v14 程式已同步至 ~/unity-build，pack_apk_v14.sh 已備
  （versionCode 14/2.3）；授權恢復後依序 Linux 建置→自測截圖
  （含 [FareTest] log）→Android export→打包→上傳→GitHub 同步。
- 未驗證：v14 編譯、畫面、真機啟動/觸控/幀率/廣播發聲；GitHub 本輪未同步
  （本機無 transport-similator clone，待確認同步方式）。

- **已完成（2026-12-14 12:46 輪）**：Licensing 卡點根因=/tmp 塞滿 100%
  （Client Bus error），清理後 Linux 建置成功、自測截圖 *-v14 無例外、
  [FareTest] PASS、Android 匯出（unset proxy）+ 手動打包 v14 APK
  （versionCode 14/2.3、96MB、sha256 fc3748c7…、簽名 v2+v3）上傳交付；
  GitHub 同步 v13+v14（音檔除外），clone 移至 ~/transport-similator-repo。
- 未驗證：真機/平板啟動、觸控、幀率、廣播實際發聲。

## v15 騎樓批次（2026-12-14 13:46 輪）
- 臨路建築騎樓：柱列+3.45m頂板+楣樑帶+暗色店面帶+地坪，深度受道路淨空限制
  （距中心線>=半寬+0.5m），每 tile 上限 36 棟，程序近似非逐棟查證。詳見 Docs/V15_NOTES.md。
- Linux 建置成功、自測截圖 *-v15 無例外、[Map] log 騎樓最高 19 棟/tile、廣播 log 正常。
- 未驗證：真機啟動/觸控/幀率/廣播發聲、騎樓近距離讀感。

## v17 精進（2026-12-14）
NPC 走路擺腿擺臂、天空漸層穹頂、立面 11 種。詳見 Docs/V17_NOTES.md。
Linux 自測 *-v17 無例外；APK v17 17/2.6 libil2cpp 重編。真機未驗證。

## v18 移動車流批次（2026-12-14 14:42 輪）
- TrafficManager：83 公車模式同向/對向汽車 8 + 機車 6（騎士模型），
  靠右行駛車道偏移近似、物件池前後回收、同車道跟車減速；
  不碰撞玩家、不停紅綠燈、不轉橫交道路，捷運模式不生成。詳見 Docs/V18_NOTES.md。
- Linux 建置成功、自測截圖 *-v18 無例外、[Traffic] log 正常、廣播 log 正常。
- APK v18 versionCode 18/2.7、96MB、libil2cpp 雙架構重編、簽名通過，
  sha256 76dd66d2…。未驗證：真機啟動/觸控/幀率/廣播發聲、車流近距離讀感。

## v19 動態號誌批次（2026-12-14 15:03 輪）
- SignalCycle：路口三色燈雙相位週期（東西/南北交替、綠26/黃3/全紅1/紅29、
  60s 週期全圖同步近似），共用材質顏色切換、不新增物件。
  車流/玩家尚不依號誌停等。詳見 Docs/V19_NOTES.md。
- Linux 建置成功、自測截圖 *-v19 無例外、[Signal] log 正常。
- APK v19 versionCode 19/2.8、96MB、libil2cpp 雙架構重編、簽名通過，
  sha256 af910074…。未驗證：真機啟動/觸控/幀率/廣播發聲、號誌讀感。

## v20 車流依號誌停等批次（2026-12-14）
- 號誌註冊表+停止線投影快取，車流紅/黃燈前停等、煞車燈亮起。
  詳見 Docs/V20_NOTES.md。
- Linux 建置成功、自測截圖 *-v20 無例外、停止線快取 log 正常
  （短自測未觸發實際停等，誠實標註）。
- APK v20 versionCode 20/2.9、96MB、libil2cpp 雙架構重編、簽名通過，
  sha256 1686d49a…。未驗證：真機啟動/觸控/幀率/廣播發聲、停等讀感。

## v21 街頭行人批次（2026-12-14）
- 人行道行人 6 名 + 路口穿越行人 4 名（依號誌相位穿越近似）。
  詳見 Docs/V21_NOTES.md。
- Linux 建置成功、自測截圖 *-v21 無例外、[Pedestrian] log 正常
  （短自測未觸發穿越，誠實標註）。
- APK v21 versionCode 21/3.0、96MB、libil2cpp 雙架構重編、簽名通過，
  sha256 9f28e868…。未驗證：真機啟動/觸控/幀率/廣播發聲、行人讀感。

## v22 闖紅燈違規評分批次（2026-12-14）
- 公車闖紅燈偵測+HUD 警告+結算扣分。詳見 Docs/V22_NOTES.md。
- Linux 建置成功、自測截圖 *-v22 無例外（自測靜止未觸發違規 log）。
- APK v22 versionCode 22/3.1、96MB、libil2cpp 雙架構重編、簽名通過，
  sha256 ef70f63a…。未驗證：真機啟動/觸控/幀率/廣播發聲、誤判率。
