# 商業架構（2026-12-14 使用者新方向）

## 方向
- 先做好大型架構，模型品質再說，但保留提升品質空間；用商業遊戲品質看待。
- 隨時可與 Gemini 討論（AI 對 AI 結構化溝通、最高思考），必要時交給他生成。
- 先不花錢：免費額度 + 程序生成推進；付費（Tripo/Meshy 訂閱）需使用者同意。

## 商業形式（已與使用者討論）
- 本體：高雄兩條公車線 + 一條捷運線，US$3.99（或 9.99）；後續路線/輕軌/渡船 DLC 各 US$2.99（或 4.99）。
- 手機版免費 + 內購（去廣告、路線 DLC）；Steam 買斷 + DLC。
- 版權紅線：店家商標改名致敬、運輸公司標誌/塗裝、廣播錄音不可商用、OSM 標註來源。

## 架構分層
```
App（總控）→ UI / Vehicles / NPC / Audio / Routes / MapStreaming
Content（內容包/DLC/資產註冊，新增）→ Core
Platform（商店/付費牆/路徑）→ Core
Core（投影/JSON/串流讀取）無依賴
```

## 內容包（DLC）結構 — 已實作核心
- `Assets/Scripts/Content/`：ContentPack（manifest）、ContentRegistry（註冊/更新規劃/路徑解析）、AssetEntry（資產+LOD）、QualityTier。
- 包單位：城市地圖 / 路線 / 載具 / 音檔 / 道具；每包獨立版本、sha256、依賴、付費牆、最低程式版。
- `update/catalog.json`：遠端目錄，與 version.json（APK 程式更新）並存；增量更新只下版本變大的包。
- 載入優先序：persistentDataPath/ContentPacks > StreamingAssets 內建；離線用本機包照常遊玩。
- 現況：五包皆內建（core/高雄地圖/83/紅線/廣播）；拆包下載依 INCREMENTAL_UPDATE_DESIGN.md 夜間執行。

## 資產管線 — 保留品質提升空間
- 統一 AssetEntry：來源（procedural/meshy/tripo/gemini/handcrafted）、授權、LOD0–3、真實尺寸、地標座標。
- 品質分級 Low/Medium/High/Ultra 執行時切換；換更好模型只換檔案不動程式。
- 管線步驟見 tools/asset_pipeline/README.md（清洗→減面→貼圖→註冊→驗收）。
- 分級細節原則（GTA 式）：地標精細、沿線中等、遠處簡化。

## 待辦（架構）
1. glTFast 套件接入（GLB runtime 載入，配合增量資料包）。（v39 已接入舊站 GLB）
2. 資料包下載器（v41 已實作 map/audio 下載/驗證/解壓、v42 原子安裝）；
   DLC 規劃 v43 抽為純邏輯 ContentPlanner（拓撲/循環/缺依賴/付費牆/無效包
   BLOCKED 判定，Mono 獨立測試）；v44 catalog 抓取/權益檔/內建包註冊接線、
   v45 DLC 下載執行接線（拓撲序逐包下載至 ContentPacks、依賴失敗連帶跳過、
   已下載版本併入規劃不重下、zip 檔案須在 `<packId>/` 前綴下；
   權益商店來源待 Platform 層）。
3. 商店付費牆（Platform 層：Google Play / App Store / Steam；
   規劃層已支援 entitlements 判定，商店驗證來源待接）。
4. 建築模板庫 20–30 種台灣建築（透天/公寓/店面）程序組合。
5. 效能預算守門：DrawCalls/SetPass/LOD 距離（Gemini 討論結論）。
