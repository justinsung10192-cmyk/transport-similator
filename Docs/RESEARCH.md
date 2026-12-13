# 查證紀錄（先查證再動手）

查證日期：2026-12-13。原則：官方文件優先，第三方僅輔助並標註。

## Unity Android 建置與授權

- Unity 6 Android 開發需 Android SDK、NDK r27c、OpenJDK 17，Hub 預設安裝；Player 支援 Android 6.0+、ARM64、OpenGL ES 3.0+/Vulkan。
  https://docs.unity.com/en-us/engine/6000.0/manual/get-started/install-and-upgrade/getting-started-installing-unity/system-requirements
- Android Build Support 模組必裝，IL2CPP 需 NDK。
  https://docs.unity3d.com/2018.4/Documentation/Manual/android-sdksetup.html （舊版頁面，原理相同，版本以新版系統需求為準）
- 本機實測：Unity CLI 1.3.0（beta channel）可免登入下載 Editor 6000.3.30f1 + Android 模組（約 8.0GB）；`unity license` 無授權、帳號 signed out——**建置前需使用者 Unity 帳號啟用 Personal 授權**，列入兩小時授權彙整。

## URP 效能（手機）

- 官方：關 Depth/Opaque Texture、HDR（不需要時）、降陰影距離與 Cascade、Additional Lights Disabled/Per Vertex、MSAA 斟酌。
  https://docs.unity.com/en-us/engine/6000.7/manual/render-pipelines/universal-render-pipeline/introduction/configure-for-better-performance
- Android 官方 URP 建議：關 HDR/後處理、MSAA 2x、開 SRP Batcher。
  https://developer.android.com/develop/xr/unity/performance/urp-asset-settings
- 輔助（第三方）：Render Scale 0.75–0.85、ASTC 貼圖壓縮、targetFrameRate 明確設定、三檔畫質依記憶體選擇、真機 Development Build Profiling。
  https://devforgeunity.com/unity-mobile-game-optimization/
- 本專案採用：三檔畫質（MobileSafe/MobileHigh/Desktop）、ASTC、SRP Batcher、實例化建築、500m 分塊串流釋放。

## OSM 資料管線

- ODbL：必須標註 © OpenStreetMap contributors 並連結 copyright 頁；公開衍生資料庫需同授權，成品（遊戲畫面）需標註。
  https://overspan.dev/docs/ （第三方整理，授權原文以 OSM 官方為準）
- Overpass：小範圍查詢、描述性 User-Agent、大範圍改用區域擷取檔（Geofabrik extract + osmium），公共實例有速率限制。
  https://atlas.co/courses/gis-basics/openstreetmap-deep-dive/
- 本專案：Overpass 小分段抓 83 走廊＋紅線沿線；全高雄改 Geofabrik Taiwan extract 本地切割分區，避免公共 API 過載。OSMnx 適合道路網分析，建築佔地直接用 Overpass/extract 解析。

## Addressables 預下載

- 遠端內容：Remote Catalog + 遠端群組，bundle 快取於裝置，可不重裝更新內容。
  https://docs.unity3d.com/Packages/com.unity.addressables@2.2/manual/remote-content-enable.html
- 本專案：行政區分包，預下載顯示大小/進度/清除，離線可玩。

## 高雄捷運紅線與 83

- 紅線 25 站 R3 小港–RK1 岡山車站，營運長度約 29.76km，3 節編組、月台預留 6 節，最高速 90km/h。
  https://zh.wikipedia.org/wiki/%E9%AB%98%E9%9B%84%E6%8D%B7%E9%81%8B%E7%B4%85%E7%B7%9A
- TDX 站序累計公里（第三方整理自交通部 TDX）：R3 0km … RK1 29.72km，站間行駛時間資料可用。
  https://tools.vege.club/metro-line/kaohsiung/red/
- 83：使用者提供官方路線圖為準（去46/返45、單邊站、鳳甲二街），TDX 公開站序交叉核對。

## NPC / 交通模擬架構

- 輔助查證：狀態機適合少量行為、Director 集中 tick、量測後再導入 DOTS/Jobs；NavMesh 需查詢驗證。
  https://skillbundle.dev/scenario-labs/skills/scenario-unity-gameplay
- 本專案：先 FSM + 集中更新（乘客/行人/車流分層），數量瓶頸出現再評估 Jobs/Burst，不先上 ECS 增加複雜度。

## Steam / iOS 移植要求

- Steam Direct：每款 US$100（調整後總收入達 US$1,000 後返還），銀行/稅務/身分審核 15–30 天，繳費後 21 天等待、Coming Soon 頁至少公開兩週、審核 1–5 天。
  https://partner.steamgames.com/steamdirect
- Apple Developer Program US$99/年，TestFlight 內部 100 人/外部 10,000 人、build 90 天效期，需 Mac + Xcode 上傳（第三方整理自 Apple 官方，2026-11-24 查證）。
  https://playtested.guide/make-games/guides/publish-on-app-store/

## 成本管理與授權彙整規則（使用者指示）

- 模組化＋自動化管線減少重複消耗；資料抓取分段快取，不重複下載。
- 遊戲實測再交付（自己玩驗證，證據附報告）。
- 需授權事項每兩小時彙整一次，期間略過待審核內容繼續其他工作；00:00–06:00 Asia/Taipei 不做授權操作。
- 兩小時彙整附進度報告：完成項、驗證證據、卡點、下一步、成本用量方向。
