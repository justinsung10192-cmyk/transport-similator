# DataPipeline — OSM 地圖與路線資料

Unity 版高雄交通模擬器的地圖/路線資料管線。Python 3 標準函式庫 only
（無第三方套件），資料來自 OpenStreetMap Overpass API。

**授權標註（必須保留在遊戲內 credits / 關於頁）：**
© OpenStreetMap contributors，資料以 ODbL 1.0 授權
（https://opendatacommons.org/licenses/odbl/）。每份輸出 JSON 內也都帶
`attribution` / `license` 欄位。

## 工具

| 檔案 | 用途 |
|---|---|
| `common.py` | 投影、Overpass 抓取（鏡像輪替＋退避重試＋raw 快取）、共用常數 |
| `fetch_routes.py` | 公車 83＋捷運紅線 relation → 站序/座標/路線 path JSON |
| `fetch_tiles.py` | 走廊沿線地圖要素 → 500m 分塊 JSON＋manifest（擴大後重跑會被擋，見下） |
| `fetch_districts.py` | 高雄 38 區行政界（admin_level=7）→ 分包歸屬設計用 |
| `fetch_district_tiles.py` | 整區擴大：指定行政區 → 全區 500m 分塊，與既有分塊聯集合併、累積分區 manifest |
| `validate_data.py` | 檢查站數、單邊站、分塊筆數/bytes/sha256、分區包總量一致性（exit 1 = 有硬錯誤） |

執行順序：`fetch_routes.py` → `fetch_tiles.py` → `fetch_districts.py`
→ `fetch_district_tiles.py <區名...>`（可分批、可續跑）→
`validate_data.py`。**注意：`fetch_tiles.py` 會刪除全部分塊只重建走廊，
manifest 已有分區包時它會拒絕執行**（除非加 `--force-corridor-only`，
那會真的刪掉整區分塊）。原始回應 gzip 快取在 `raw_cache/`（已 gitignore，
僅供本機續跑）；刪掉某個快取檔即可強制重抓該區塊。每次請求的
成功/失敗/鏡像/耗時都記錄在 `fetch_log.jsonl`。

Overpass 鏡像（2026-12-13 實測）：`maps.mail.ru` 與 `overpass-api.de`
可用（前者常 504 gateway timeout、後者較慢但穩，管線自動輪替重試）；
`overpass.kumi.systems`、`overpass.nchc.org.tw` 當日回伺服器錯誤，
已移出輪替（見 `common.py` 註解）。抓取以 0.02°（約 2.2km）區塊分段、
同時最多 2 個請求，避免單一查詢逾時與對公開服務造成負擔。

## 座標投影

- 原點：高雄車站附近 **(22.6399, 120.3021)**（與 `Docs/ARCHITECTURE.md` 一致）
- `x` = 東向公尺（Unity +X）、`z` = 北向公尺（Unity +Z）、y = 上
- 公式（本地等距圓柱切平面，R = 6378137）：
  `x = R·cos(22.6399°)·(lon−120.3021)°→rad`，`z = R·(lat−22.6399°)→rad`
- 高雄市區範圍內誤差 < 0.1%；全高雄（±30km）float 精度約 2mm，可接受。
  未來全台擴充需改分區原點或浮動原點（架構文件已註記）。
- 路線站點同時保留原始 `lat/lon`，可隨時重投影。

## 本輪完成範圍（2026-12-13 抓取）

### 路線 `Assets/StreamingAssets/Data/Routes/`

- `bus_83.json`：83 一心自強幹線。OSM relation 去程 3666843 /
  返程 4767931。**去程 46 站、返程 45 站**，與使用者規格完全吻合；
  單邊站亦吻合：去程獨有「中崙一路、中崙二路一、高雄中學」，
  返程獨有「七賢二路、自立路口」；站名「鳳甲二街」OSM 原名即如此。
  每站含站序、站名/英文名、lat/lon、本地 x/z、OSM node id、站牌 ref；
  另含拼接後的路線 path（去程 519 點/約 15.96km、返程 446 點/約
  14.39km，接縫跳躍 >30m 者 0 處）。座標全部為 OSM 站牌節點
  （`coordinate_quality: "osm_node"`），無近似座標。
- `mrt_red.json`：高雄捷運紅線。OSM relation 小港→岡山車站 4174828 /
  岡山車站→小港 6825396。**雙向各 25 站**（R3 小港 – RK1 岡山車站），
  站名/座標全為 OSM 節點；`station_code`（R3…RK1）依公開站序順序標註
  （OSM 節點 ref 不保證是站碼，故分開標示來源）。
  注意 OSM 現名：R16「左營」（非「左營/高鐵」）、R19「楠梓科技園區」
  （非舊名「楠梓加工區」）——顯示名稱以何為準請使用者/官方站名再確認。
  返程 relation 的 OSM `from` 標籤仍寫舊名「南岡山」，已在 JSON 保留原值。
- path 為 OSM way 中心線頂點（未加密點），站點到 path 頂點距離平均
  約 25m（站牌本就偏離中心線）；導航/停靠判定請用站點座標，path 供
  走廊選塊與粗導航。

### 地圖分塊 `Assets/StreamingAssets/Data/MapTiles/`

覆蓋分兩層，聯集輸出（2026-12-13 抓取，`validate_data.py` 全過）：

1. **走廊層**：83＋紅線 path 600m 緩衝選定 292 塊＋外擴一圈，共
   472 塊（manifest `in_corridor_selection` 區分），抓取區塊 40 個。
2. **整區層（本輪擴大）**：市區核心 11 區全區分塊——新興、前金、
   苓雅、三民、鹽埕、鼓山、左營、楠梓、鳳山、前鎮、小港。
   分塊歸屬 = **分塊中心落在區界內**（districts.json 的 outer member
   ways 縫回閉合環後 point-in-polygon；inner holes 未存、忽略，
   幾何不切割）。11 區目標分塊 822 塊（其中空分塊 22 塊仍輸出，
   區分「已下載但無要素」與「未下載」：鼓山 4、楠梓 6、小港 12）。
   抓取區塊聯集 71 個（32 個命中走廊層快取、39 個新抓、同時最多
   2 請求、鏡像輪替退避重試；21 次嘗試失敗（504/502）皆重試成功，
   **最終失敗區塊 0 個**）。與走廊層聯集合併後輸出 **926 塊**
   （822 整區＋104 走廊外擴塊，後者在橋頭/岡山/仁武/燕巢），
   要素 **65,931**（走廊層原 42,352 全數保留、零遺失，新增 23,579），
   分塊 JSON 合計 19,313,528 bytes（約 19.3 MB，manifest 本身約
   0.69 MB 另計）。範圍（輸出分塊聯集）：lat 22.505153–22.806088、
   lon 120.248568–120.399432。OSM 資料時間戳
   2026-12-13T04:20:35Z–04:56:02Z（manifest `osm_timestamp_min/max`；
   新興/前金全命中走廊快取，其時間戳為走廊抓取時點）。

| 區 | 分塊 | 空分塊 | 要素 | 大小 | 抓取區塊 |
|---|---:|---:|---:|---:|---:|
| 新興區 | 8 | 0 | 1,375 | 0.37 MB | 2 |
| 前金區 | 9 | 0 | 1,413 | 0.41 MB | 4 |
| 苓雅區 | 33 | 0 | 4,651 | 1.30 MB | 8 |
| 三民區 | 68 | 0 | 8,229 | 2.27 MB | 10 |
| 鹽埕區 | 8 | 0 | 1,149 | 0.33 MB | 4 |
| 鼓山區 | 87 | 4 | 6,635 | 2.04 MB | 14 |
| 左營區 | 82 | 0 | 7,351 | 2.12 MB | 13 |
| 楠梓區 | 114 | 6 | 6,195 | 1.82 MB | 16 |
| 鳳山區 | 114 | 0 | 10,262 | 2.99 MB | 11 |
| 前鎮區 | 84 | 0 | 6,448 | 1.84 MB | 12 |
| 小港區 | 215 | 12 | 7,497 | 2.42 MB | 24 |
| **11 區合計** | **822** | **22** | **61,205** | **17.90 MB** | （聯集 71） |

- 要素分類總數：road 37,493、building 17,614、landuse 4,239、
  transit_node 3,007、green 2,394、railway 633、water 243、
  waterway 241、coastline 67。
- 每塊 `tile_{x}_{z}.json`（x/z 為 500m 網格索引，可為負），要素依
  重心歸屬單一分塊（全域以 OSM id 去重，無重複），幾何可跨塊邊界，
  Unity 串流時載入鄰塊即可。**邊界誠實標註**：重心落在鄰區分塊的
  要素歸鄰區包，即使幾何伸入本區；整區包單獨下載時區界邊緣可能
  缺這類跨界要素，需連鄰塊一起載入。長直線要素若節點稀疏到整段
  都落在抓取區塊外也可能漏抓（Overpass bbox 以節點命中為準）。
- `manifest.json`（向後相容舊欄位，新增累積式 `districts` 段）：
  每塊含檔案/x/z/範圍/筆數/分類筆數/bytes/**sha256**/`district`/
  `in_corridor_selection`/`in_district_selection`/來源/授權/
  `osm_timestamp_max`（覆蓋該塊的抓取區塊中最新 OSM 時間戳，
  legacy 走廊塊以走廊最大值代）；每區含 status（complete/incomplete）、
  分塊清單/筆數/分類/bytes/`pack_sha256`（分塊 sha256 清單的雜湊）、
  來源/授權/抓取時間/OSM 時間戳/抓取區塊與失敗清單。
  manifest 為權威來源；104 塊未變動的 legacy 走廊分塊檔案保持
  原樣（檔案內可能缺 `district`/`source`/`license` 欄位），
  其餘分塊檔案內含這些欄位。重跑任一區會以快取續跑並刷新
  全部區包總量（已驗證冪等：重跑新興新增要素 0）。
- 要素分類：`road`（含 width_m 與來源旗標）、`building`（佔地多邊形、
  height_m/levels 與來源旗標、suggested_height_m）、`landuse`、
  `water`、`green`（公園/綠地/林地）、`railway`（捷運/輕軌/鐵路）、
  `waterway`、`coastline`、`transit_node`（車站/站牌節點）。
  關係（relation）型土地利用/水域/公園以 outer rings 輸出。
- 高度/路寬誠實旗標：`height_source` / `width_source` 為 `osm`
  （標籤實測）、`estimated_from_levels`（樓層×3.2m）、
  `estimated_from_lanes`（車道×3.5m）、`estimated_from_class`
  （道路等級預設表）、`unknown`（height_m=null，Unity 用
  suggested_height_m=9m 暫代，勿當實測）。
  擴大後建築高度來源統計：osm 實測 292 棟、樓層估計 1,289 棟、
  未知 16,033 棟（共 17,614 棟，未知佔 91%）。

### 行政區 `Assets/StreamingAssets/Data/districts.json`

已抓取 **38 區全數**（OSM admin_level=7，台灣標籤慣例；高雄市 relation 2127079 以 map_to_area 篩選），含每區名稱、OSM relation id、bbox 與 outer rings（本地座標），檔案約 0.72 MB。供分包歸屬；其中市區核心 11 區地圖分塊已抓取（見上），其餘 27 區尚未。區名清單：三民區、仁武區、內門區、六龜區、前金區、前鎮區、大寮區、大樹區、大社區、小港區、岡山區、左營區、彌陀區、新興區、旗山區、旗津區、杉林區、林園區、桃源區、梓官區、楠梓區、橋頭區、永安區、湖內區、燕巢區、田寮區、甲仙區、美濃區、苓雅區、茂林區、茄萣區、路竹區、那瑪夏區、阿蓮區、鳥松區、鳳山區、鹽埕區、鼓山區。

## 未完成 / 誠實標註

- **旗津區 OSM 區界異常，尚未抓且不可直接抓**：其 polygon bbox 約
  618×1367 km、面積約 3,566 km²（涵蓋大片海域），直接套用會選出
  約 14,255 分塊/856 抓取區塊。`fetch_district_tiles.py` 已加成本
  護欄拒絕此類異常 polygon；需先決定陸地裁切方式（例如限制在
  旗津島周邊 bbox/海岸線內）再抓。其餘 37 區 polygon 面積/bbox
  皆正常（最大桃源區約 984 km²）。
- **其餘 27 區地圖分塊尚未抓取**：仁武、內門、六龜、大寮、大樹、
  大社、岡山、彌陀、旗山、旗津、杉林、林園、桃源、梓官、橋頭、
  永安、湖內、燕巢、田寮、甲仙、美濃、茂林、茄萣、路竹、那瑪夏、
  阿蓮、鳥松。其中橋頭/岡山/仁武/燕巢已有紅線走廊外擴分塊
  （合計 104 塊中的大部分），但非整區覆蓋。橘線/輕軌/台鐵
  沿線若落在已完成 11 區內，其地圖要素已含；路線資料本身
  （站序/path）仍只有 83＋紅線。
- 建築高度標籤在 OSM 稀疏，多數為估計或未知（見上統計）；建築立面、
  招牌、騎樓、鐵皮加蓋等細節不在 OSM 資料內，需程序化生成或人工查證，
  不得宣稱字面 1:1。
- 道路僅中心線＋寬度估計；車道標線、紅黃線、待轉格、號誌時相不在
  本資料內（號誌位置可另抓 `highway=traffic_signals` 節點，尚未抓）。
- 地形高程未含（全平面 y=0 假設）；壽山/半屏山等需另接 DEM。
  鼓山/楠梓/小港的空分塊多為海面/港區/山地無標註要素，不代表實地空白。
- 站點座標為 OSM 站牌/月台節點位置，與實際停靠點可能差數公尺；
  捷運地下站座標為站體節點近似。
- OSM 資料時間戳見 manifest `osm_timestamp_min/max`；路線/站名異動
  需定期重抓（刪 raw_cache 後重跑即可）。

## 擴大到全高雄 38 區的作法（已實作，分批進行中）

1. `fetch_districts.py` 取得 38 區界（已抓）。每個 500m 分塊以
   **分塊中心** point-in-polygon 歸屬行政區（outer rings 縫合、
   holes 忽略、幾何不切割）。
2. `fetch_district_tiles.py <區名...>`：指定行政區 → 該區全部分塊，
   抓取維持 0.02° 區塊＋raw 快取續跑＋同時最多 2 請求＋鏡像輪替
   退避重試；與既有分塊聯集合併（要素只增不減，程式內 assert），
   失敗區塊使該區標 `incomplete` 並 exit 1，重跑同區只補失敗區塊。
   先看計畫：`fetch_district_tiles.py --plan-only <區名...>`。
   2026-12-13 已分 4 批完成市區核心 11 區（新興/前金/鹽埕/苓雅/前鎮、
   三民/左營/鳳山、鼓山/楠梓、小港），失敗區塊 0。
   後續建議順序：鳥松/仁武/大社/橋頭/岡山（市區鄰接）→
   大寮/林園/燕巢/梓官/永安/彌陀/路竹/湖內/茄萣/阿蓮/田寮/大樹 →
   山區（旗山/美濃/內門/甲仙/杉林/六龜/茂林/桃源/那瑪夏，要素稀疏
   但範圍大，最後抓）。全高雄陸域約 2,952 km² → 500m 分塊約
   11,800 塊（多數山區近空），抓取區塊約 700 個；維持 Overpass
   規格分批抓，或改用 Geofabrik 台灣 extract（.osm.pbf）離線切割
   ——換來源需使用者同意並維持 ODbL 標註。
3. 每區在 manifest `districts` 段有獨立紀錄（分塊/筆數/大小/
   pack_sha256/狀態/時間戳），供 Addressables 分包與預下載顯示大小。

## 預下載分包設計（建議，尚未實作）

- **分包單位 = 行政區**（38 包）＋「核心走廊包」（83＋紅線，本輪
  分塊，隨主程式內建，離線可玩）。Addressables 以區為 group，
  catalog 記錄每包 bytes/sha256/版本（manifest 已備欄位）。
- 首次啟動：只下核心包；選單可預下載其他區（顯示大小與進度、
  可取消/清除、存 persistentDataPath、離線可用）。
- 執行時：500m 分塊視野串流、離開釋放（架構文件既定）；分塊 JSON
  之後可轉二進位（.bytes）縮小體積，manifest 欄位不變。
- 更新：OSM 重抓後以 sha256 比對，只更新有變的分塊/分包；
  版本號寫入 manifest `metadata`，舊版快取自動失效。
- 體積實測（2026-12-13）：走廊選定 292 塊約 8.2 MB；11 區整區包
  合計 17.90 MB（單區 0.33–2.99 MB）；目前全部分塊 926 塊
  19.3 MB。全 38 區完成後山區多為空分塊、體積增幅有限，但仍應
  分包預下載，不可全塞 APK。
