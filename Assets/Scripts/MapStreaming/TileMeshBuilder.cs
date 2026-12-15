using System.Collections.Generic;
using KaohsiungSim.Content;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.MapStreaming
{
    /// <summary>
    /// 把一個分塊的要素合併成少量 mesh（依材質分桶）：
    /// 道路 ribbon（含中心虛線）、建築擠出（牆面依色分桶+屋頂）、綠地/水體/土地利用
    /// 平面多邊形、軌道（道碴+雙鋼軌）、水道/海岸線、站牌節點小柱。
    /// v9 複雜化（皆程序近似、非逐處查證實景）：主要道路路樹/路燈、建築屋頂
    /// 女兒牆/水塔/鐵皮加蓋/樓梯間。全部進既有分桶合併 mesh（不新增 GameObject，
    /// 僅多幾個材質桶），且每 tile 有硬上限守效能/記憶體（見 Max* 常數）。
    /// 高度分層避免 z-fighting：landuse 0.01 / green 0.02 / water 0.03 /
    /// path 0.04 / road 0.05~0.07 / marking 0.09 / rail 0.06~0.12。
    /// 地形高程資料未含（全平面 y=0 假設，見 DataPipeline/README 未完成項）。
    /// </summary>
    public static class TileMeshBuilder
    {
        public sealed class BuiltTile
        {
            public GameObject Root;
            public List<Mesh> Meshes = new List<Mesh>();
            public List<Bounds> BuildingBounds = new List<Bounds>();
            // v76 分隔島碰撞段（ax,az,bx,bz），與視覺同源退縮折線
            public List<Vector4> MedianSegments = new List<Vector4>();
            public int SkippedBuildings;
            public int RoadShiftedBuildings;
            public int SignCount;
            public int TunnelRibs;
            public int Trees;
            public int Lamps;
            public int RoofDetails;
            public int Crosswalks;
            public int ParkedVehicles;
            public int TrafficLights;
            public int Arcades;
            public int Infill;
            public int Landmarks;
        }

        // v9 每 tile 硬上限（500m 分塊）：先到先得、依 feature 順序確定性填滿。
        // 最壞新增頂點粗估：樹 120*(樹幹5段+樹冠7段+樹穴) + 燈 80*(桿5段+3盒)
        // + 屋頂（女兒牆50棟/水塔36/鐵皮32/樓梯間36）約 3.5 萬頂點/tile。
        // v49 街景上限（樹/燈/停放/招牌）單一來源在
        // Content.BuildingTemplateLibrary，依品質級分級
        // （StreetCapsFor），與效能預算規劃共用同一張表。
        // 建築明細上限單一來源在 Content.BuildingTemplateLibrary，
        // v48 起依品質級分級（CapsFor）：效能預算規劃與實際生成
        // 共用同一張表，避免兩處數字漂移。Build 時依
        // ContentRegistry.CurrentTier（GameRoot 在地圖串流前設定）
        // 把上限寫入 TileBudget，生成迴圈只讀 budget。
        internal sealed class TileBudget
        {
            public int Trees, Lamps, Parapets, Tanks, Sheds, Stairwells, Parked, Signals, Arcades;
            public BuildingTemplateLibrary.DetailCaps Caps;
            public BuildingTemplateLibrary.StreetCaps Street;
            // v50 樹冠段數（依品質級，單一來源 BuildingTemplateLibrary）
            public int CanopySegments;
            // v52 人行道伸縮縫間距（依品質級，單一來源同上）
            public float SeamSpacing;
            // v53 軌道環框/橋墩間距（依品質級，單一來源同上）
            public float RailFrameSpacing;
        }

        /// <summary>依 feature id + salt 的確定性雜湊（同資料每次載入結果一致）。</summary>
        static int Hash(string id, int salt)
        {
            int h = salt * 374761393 + 668265263;
            if (id != null)
                for (int i = 0; i < id.Length; i++) h = h * 31 + id[i];
            h ^= h >> 13;
            h *= 1274126177;
            h ^= h >> 16;
            return h & int.MaxValue;
        }

        public sealed class Bucket
        {
            public MeshBuilder Builder = new MeshBuilder();
            public Material Material;
            public bool CastShadow;
        }


        /// <summary>
        /// v36 重做特區抑制區：高雄車站天棚覆蓋（677x340m 十字有機形
        /// 近似橢圓）+站前廣場+雄中校園核心內，通用 OSM 建築與程序
        /// 補房不得穿透天棚/壓住精做量體。回傳 true 且 maxHeight&lt;=0
        /// 表示完全跳過；maxHeight&gt;0 表示限高（外圍過渡帶）。
        /// 地標專屬建模（TryBuildBuilding 命中）在抑制檢查之前，不受影響。
        /// </summary>
        public static bool InStationDistrict(Vector2 p, out float maxHeight)
        {
            maxHeight = -1f;
            // 天棚核心：與 StationDistrictBuilder 相同十字葉瓣形
            // （橢圓會誤殺西南/東南象限的國城/港務/長明等真實建築）
            float q = CanopyLobeQ(p.x, p.y, 42f, -42f, 338f, 108f);
            q = Mathf.Min(q, CanopyLobeQ(p.x, p.y, 42f, -48f, 92f, 168f));
            q = Mathf.Min(q, CanopyLobeQ(p.x, p.y, -28f, -178f, 95f, 58f));
            q = Mathf.Min(q, CanopyLobeQ(p.x, p.y, 112f, -178f, 95f, 58f));
            bool notch = CanopyLobeQ(p.x, p.y, 42f, -204f, 42f, 54f) < 1.0f;
            if (q < 1.02f && !notch) return true;
            // 站前廣場/舊站中軸 + 兩棟大樓南帶（窄帶，不含周邊街廓）
            if (p.x > -35f && p.x < 120f && p.y > -248f && p.y < -148f)
                return true;
            if (p.x > -145f && p.x < 230f && p.y > -248f && p.y < -196f)
                return true;
            // 雄中校園：限高不跳過（保留體育館等校舍量體）
            if (p.x > -520f && p.x < -150f && p.y > -225f && p.y < -25f)
            { maxHeight = 20f; return true; }
            // 過渡帶限高，避免通用高樓貼棚穿透讀感
            if (q < 1.28f && !notch) { maxHeight = 16f; return true; }
            return false;
        }

        static float CanopyLobeQ(float x, float z, float cx, float cz,
            float rx, float rz)
        {
            float dx = Mathf.Abs(x - cx) / rx;
            float dz = Mathf.Abs(z - cz) / rz;
            return Mathf.Pow(dx, 2.6f) + Mathf.Pow(dz, 2.6f);
        }

        public static BuiltTile Build(MapTileData data, Transform parent)
        {
            var built = new BuiltTile();
            var buckets = new Dictionary<string, Bucket>();

            Bucket GetBucket(string key, Color color, bool shadow, float smoothness)
            {
                Bucket b;
                if (!buckets.TryGetValue(key, out b))
                {
                    // v29 立面變體解析修復：舊碼只取一位數，variant 10（透天
                    // 新式）被誤讀為 1，近距重複感加劇；改解析 facade 後至
                    // '_' 前的完整整數。
                    int facadeVariant = 0;
                    if (key.StartsWith("facade"))
                    {
                        int us = key.IndexOf('_');
                        if (us > 6) int.TryParse(key.Substring(6, us - 6), out facadeVariant);
                    }
                    int texVariant = -1;
                    if (key.StartsWith("tex"))
                    {
                        int us2 = key.IndexOf('_');
                        if (us2 > 3) int.TryParse(key.Substring(3, us2 - 3), out texVariant);
                    }
                    b = new Bucket { Material = key.StartsWith("facade") ? SimMaterials.GetFacade(color, facadeVariant) : texVariant >= 0 ? SimMaterials.GetTextured(color, texVariant, smoothness) : SimMaterials.Get(color, false, smoothness), CastShadow = shadow };
                    buckets[key] = b;
                }
                return b;
            }

            // 先收集道路供淨空檢測；建築只淨空車行道路（service/track/
            // 步道多為園區內車道，納入會誤刪大佔地建築，見稽核文件）
            var roads = new List<KeyValuePair<List<Vector2>, float>>();
            var vehicleRoads = new List<KeyValuePair<List<Vector2>, float>>();
            foreach (TileFeature f in data.Features)
            {
                if (f.Category == "road" && f.Points != null && f.Points.Count >= 2)
                {
                    var entry = new KeyValuePair<List<Vector2>, float>(
                        f.Points, Mathf.Clamp(f.WidthM, 1.5f, 45f) * 0.5f);
                    roads.Add(entry);
                    string hw = f.Tag("highway") ?? "";
                    if (hw == "primary" || hw == "secondary" || hw == "tertiary"
                        || hw == "residential" || hw == "unclassified"
                        || hw == "trunk" || hw == "motorway"
                        || hw == "living_street" || hw.EndsWith("_link"))
                        vehicleRoads.Add(entry);
                }
            }

            var budget = new TileBudget
            {
                Caps = BuildingTemplateLibrary.CapsFor(
                    ContentRegistry.CurrentTier),
                Street = BuildingTemplateLibrary.StreetCapsFor(
                    ContentRegistry.CurrentTier),
                CanopySegments =
                    BuildingTemplateLibrary.TreeCanopySegmentsFor(
                        ContentRegistry.CurrentTier),
                SeamSpacing =
                    BuildingTemplateLibrary.SeamSpacingFor(
                        ContentRegistry.CurrentTier),
                RailFrameSpacing =
                    BuildingTemplateLibrary.RailFrameSpacingFor(
                        ContentRegistry.CurrentTier),
            };
            LandmarkBuilder.ClearLabels();
            foreach (TileFeature f in data.Features)
            {
                switch (f.Category)
                {
                    case "road": BuildRoad(f, roads, GetBucket, budget, built); break;
                    case "building": BuildBuilding(f, vehicleRoads, GetBucket, built, budget); break;
                    case "green":
                        foreach (List<Vector2> ring in f.PolygonRings())
                            GetBucket("green", SimPalette.Green, false, 0.15f).Builder.AddFlatPolygon(ring, 0.045f);
                        break;
                    case "water":
                        foreach (List<Vector2> ring in f.PolygonRings())
                        {
                            // v36：幸福川等市區河道加深色護岸邊帶，
                            // 避免水面讀感為亮藍色帶（位置為 OSM 真實水體）
                            GetBucket("water_bank", SimPalette.WaterBank, false, 0.15f)
                                .Builder.AddRibbon(ring, 1.6f, 0.04f);
                            GetBucket("water", SimPalette.Water, false, 0.35f).Builder.AddFlatPolygon(ring, 0.045f);
                        }
                        break;
                    case "landuse":
                        if (!LandmarkBuilder.TryBuildLanduse(f, GetBucket, built))
                            BuildLanduse(f, GetBucket);
                        break;
                    case "railway": BuildRailway(f, GetBucket, built, budget); break;
                    case "waterway":
                        if (f.Points != null)
                            GetBucket("water", SimPalette.Water, false, 0.35f).Builder.AddRibbon(f.Points, 3f, 0.04f);
                        break;
                    case "coastline":
                        if (f.Points != null)
                            GetBucket("water", SimPalette.Water, false, 0.35f).Builder.AddRibbon(f.Points, 8f, 0.02f);
                        break;
                    case "transit_node":
                        if (!LandmarkBuilder.TryBuildTransit(f, GetBucket, built))
                            BuildTransitNode(f, GetBucket);
                        break;
                }
            }

            // v35 程序補房（估計填充）：臨街面透天列/公寓，避淨空/既有佔地
            built.Infill = InfillBuilder.Build(data, GetBucket, built);
            // 斑馬線進 marking 分桶，必須在下方分桶 mesh 建置前完成
            built.Crosswalks = BuildCrosswalks(data, GetBucket, budget);
            built.ParkedVehicles = budget.Parked;
            built.TrafficLights = budget.Signals;

            var root = new GameObject(data.Coord.ToString());
            root.transform.SetParent(parent, false);
            built.Root = root;
            foreach (KeyValuePair<string, Bucket> kv in buckets)
            {
                Mesh mesh = kv.Value.Builder.Build(data.Coord + "_" + kv.Key);
                if (mesh == null) continue;
                built.Meshes.Add(mesh);
                var go = new GameObject(kv.Key);
                go.transform.SetParent(root.transform, false);
                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = kv.Value.Material;
                renderer.shadowCastingMode = kv.Value.CastShadow
                    ? UnityEngine.Rendering.ShadowCastingMode.On
                    : UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = true;
            }
            built.SignCount = ShopSignBuilder.Build(data, roads, root.transform);
            LandmarkBuilder.FlushLabels(root.transform);
            built.Trees = budget.Trees;
            built.Lamps = budget.Lamps;
            built.Arcades = budget.Arcades;
            built.RoofDetails = budget.Parapets + budget.Tanks
                                + budget.Sheds + budget.Stairwells;
            return built;
        }

        static void BuildRoad(TileFeature f,
            List<KeyValuePair<List<Vector2>, float>> roads,
            System.Func<string, Color, bool, float, Bucket> getBucket, TileBudget budget,
            BuiltTile built)
        {
            if (f.Points == null || f.Points.Count < 2) return;
            string highway = f.Tag("highway") ?? "";
            float width = Mathf.Clamp(f.WidthM > 0 ? f.WidthM : 6f, 1.2f, 45f);
            bool isPath = highway == "footway" || highway == "path" || highway == "cycleway"
                          || highway == "pedestrian" || highway == "steps" || highway == "track";
            bool isMajor = highway == "primary" || highway == "trunk" || highway == "motorway"
                           || highway == "secondary" || highway == "tertiary"
                           || highway.EndsWith("_link");
            if (highway == "proposed" || highway == "construction") return; // 未通車不畫
            Color color = isPath ? SimPalette.RoadPath
                        : isMajor ? SimPalette.RoadMajor : SimPalette.RoadMinor;
            float y = isPath ? 0.06f : isMajor ? 0.14f : 0.10f; // v16 拉開層距防 z-fighting
            string key = isPath ? "path" : isMajor ? "road_major" : "road_minor";

            // v10 人行道帶+路緣：路面下先鋪寬一圈人行道（主要路兩側各 1.9m、
            // 次要路 1.2m），再鋪路緣深色邊帶，最後路面。台灣市區道路斷面近似，
            // 非 OSM sidewalk 實測；建築淨空仍以原路寬計算，人行道可能微壓
            // 臨路建築基座（視覺上即騎樓/退縮近似，誠實標註）。
            if (!isPath && width >= 5f)
            {
                float walk = isMajor ? 3.8f : 2.4f;
                getBucket("sidewalk", SimPalette.Sidewalk, false, 0.15f).Builder
                    .AddRibbon(f.Points, width + walk, y - 0.05f);
                getBucket("curb", SimPalette.Curb, false, 0.15f).Builder
                    .AddRibbon(f.Points, width + 0.5f, y - 0.025f);
                // v23 人行道細節：兩側導盲磚黃帶（沿人行道中段）＋每 3m
                // 鋪面伸縮縫橫線，避免大片灰色無紋理（v20 截圖 QA）。
                // 位置為程序近似，非 OSM 導盲磚實測。
                float band = walk * 0.5f;                 // 單側人行道寬
                float tactileOff = width * 0.5f + band * 0.55f;
                MeshBuilder tactile = getBucket("tactile", SimPalette.TactilePaving, false, 0.15f).Builder;
                tactile.AddRibbon(OffsetPolyline(f.Points, tactileOff), 0.24f, y - 0.02f); // v34 縮窄，避免讀成路緣黃線
                tactile.AddRibbon(OffsetPolyline(f.Points, -tactileOff), 0.24f, y - 0.02f);
                MeshBuilder seam = getBucket("sidewalk_seam", SimPalette.SidewalkSeam, false, 0.15f).Builder;
                float seamOff = width * 0.5f + band * 0.5f;
                AddSidewalkSeams(seam, f.Points, seamOff, band, y - 0.03f,
                    budget.SeamSpacing);
                AddSidewalkSeams(seam, f.Points, -seamOff, band, y - 0.03f,
                    budget.SeamSpacing);
            }
            getBucket(key, color, false, 0.15f).Builder.AddRibbon(f.Points, width, y);

            // v69 標線依台灣道路斷面推導（RoadSectionLogic，路寬為
            // 等級估計值、非逐路實測）：主幹道中央分隔島+每向 2 車道、
            // 次幹道雙黃線+快車道+慢車道實線、窄路中心虛線；另加
            // 輪跡磨耗帶與紅/黃路緣線交替段。全部合併分桶。
            if (!isPath && width >= 7f)
            {
                MeshBuilder marking = getBucket("marking", SimPalette.RoadMarking, false, 0.15f).Builder;
                float my = y + 0.05f;
                RoadSectionLogic.Section sec = RoadSectionLogic.For(width, isMajor);
                // 輪跡磨耗：各車道中心深色帶（標線之下、路面之上）
                if (isMajor)
                {
                    MeshBuilder wear = getBucket("asphalt_wear", SimPalette.AsphaltWear, false, 0.15f).Builder;
                    foreach (float c in sec.LaneCenterOffsets)
                    {
                        wear.AddRibbon(OffsetPolyline(f.Points, c), 1.7f, y + 0.015f);
                        wear.AddRibbon(OffsetPolyline(f.Points, -c), 1.7f, y + 0.015f);
                    }
                    if (sec.SlowLaneCenterOffset > 0f)
                    {
                        // 慢車道機車輪跡（窄帶，置於慢車道中心）
                        wear.AddRibbon(OffsetPolyline(f.Points, sec.SlowLaneCenterOffset), 0.9f, y + 0.015f);
                        wear.AddRibbon(OffsetPolyline(f.Points, -sec.SlowLaneCenterOffset), 0.9f, y + 0.015f);
                    }
                }
                if (sec.HasMedian)
                {
                    // 分隔島：緣石台階+植栽帶，兩端退縮讓路口淨空
                    List<Vector2> trimmed = TrimPolyline(f.Points, 7f);
                    if (trimmed != null)
                    {
                        getBucket("median_curb", SimPalette.MedianCurb, false, 0.15f).Builder
                            .AddRibbon(trimmed, sec.MedianHalfWidth * 2f + 0.3f, y + 0.07f);
                        getBucket("median_curb", SimPalette.MedianCurb, false, 0.15f).Builder
                            .AddRibbon(trimmed, sec.MedianHalfWidth * 2f, y + 0.16f);
                        getBucket("median_planting", SimPalette.MedianPlanting, false, 0.15f).Builder
                            .AddRibbon(trimmed, sec.MedianHalfWidth * 2f - 0.6f, y + 0.21f);
                        // v76 碰撞段與視覺同源（同一退縮折線），
                        // 上限防異常 tile 段數爆增（主幹道段本就稀少）
                        for (int i = 0; i + 1 < trimmed.Count
                             && built.MedianSegments.Count < 512; i++)
                            built.MedianSegments.Add(new Vector4(
                                trimmed[i].x, trimmed[i].y,
                                trimmed[i + 1].x, trimmed[i + 1].y));
                    }
                }
                if (sec.DoubleYellow)
                {
                    MeshBuilder yellow = getBucket("center_yellow", SimPalette.CenterYellow, false, 0.15f).Builder;
                    yellow.AddRibbon(OffsetPolyline(f.Points, 0.22f), 0.15f, my);
                    yellow.AddRibbon(OffsetPolyline(f.Points, -0.22f), 0.15f, my);
                }
                if (sec.CenterDash)
                    AddDashes(marking, f.Points, 3f, 6f, 0.15f, my);
                foreach (float d in sec.LaneDividerOffsets)
                {
                    AddDashes(marking, OffsetPolyline(f.Points, d), 3f, 6f, 0.15f, my);
                    AddDashes(marking, OffsetPolyline(f.Points, -d), 3f, 6f, 0.15f, my);
                }
                if (sec.SlowLaneLineOffset > 0f)
                {
                    // 快慢車道分隔實線（台灣 10cm 白實線近似）
                    marking.AddRibbon(OffsetPolyline(f.Points, sec.SlowLaneLineOffset), 0.12f, my);
                    marking.AddRibbon(OffsetPolyline(f.Points, -sec.SlowLaneLineOffset), 0.12f, my);
                }
                if (sec.EdgeLineOffset > 0f)
                {
                    marking.AddRibbon(OffsetPolyline(f.Points, sec.EdgeLineOffset), 0.15f, my);
                    marking.AddRibbon(OffsetPolyline(f.Points, -sec.EdgeLineOffset), 0.15f, my);
                }
                if (isMajor)
                {
                    // 路緣紅線（禁停）與黃線（臨停）交替段，依 id 相位錯開
                    MeshBuilder red = getBucket("curb_red", SimPalette.CurbRed, false, 0.15f).Builder;
                    MeshBuilder curbYellow = getBucket("curb_yellow", SimPalette.CurbYellow, false, 0.15f).Builder;
                    float curbEdge = width * 0.5f + 0.12f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float phase = Hash(f.Id, side < 0 ? 31000 : 32000) % 30;
                        List<Vector2> line = OffsetPolyline(f.Points, curbEdge * side);
                        AddDashes(red, line, 12f, 18f, 0.2f, y + 0.02f, phase);
                        AddDashes(curbYellow, line, 9f, 21f, 0.2f, y + 0.02f, phase + 15f);
                    }
                }
            }

            // v9 街道家具：主要道路（primary/secondary/tertiary 種樹，
            // trunk 另加路燈；motorway/*_link 匝道不放，避免侵入高速路肩近似錯誤）
            // v34：寬次要道路納入街道家具（每 tile 上限不變，效能守恆）。
            // v36 修正：83 起點 tile_10_-9 道路 width_m 一律為依等級估計
            // 的 7/6m，原 >=9m 門檻永不成立、家具全為 0；residential/
            // unclassified 估計寬 7m 即視為主要次要路（6m 巷道仍排除，
            // 避免樹幹壓入騎樓）。路緣停放維持 >=9m，窄路不停車堵道。
            bool wideMinor = (highway == "residential" || highway == "unclassified")
                             && width >= 7f;
            bool treeRoad = highway == "primary" || highway == "secondary"
                            || highway == "tertiary" || wideMinor;
            bool lampRoad = treeRoad || highway == "trunk";
            if (lampRoad && (width >= 8f || wideMinor)
                && (budget.Trees < budget.Street.Trees || budget.Lamps < budget.Street.Lamps))
                BuildStreetFurniture(f, width, treeRoad, roads, getBucket, budget);
            if (!isPath && (isMajor || wideMinor) && width >= 9f && budget.Parked < budget.Street.Parked)
                BuildParkedVehicles(f, width, getBucket, budget);
        }

        /// <summary>
        /// 沿折線畫虛線段（車道線/路緣紅線共用）。以整數週期計算區間，
        /// 避免浮點 cycle 逼近 dash 時 drawLen 趨近 0 造成近無限迴圈
        /// 與記憶體爆增（實測 RSS 衝 4GB，勿改回浮點步進）。
        /// </summary>
        static void AddDashes(MeshBuilder builder, List<Vector2> points,
            float dash, float gap, float lineWidth, float y, float phase = 0f)
        {
            float period = dash + gap;
            float acc = phase;
            for (int i = 0; i < points.Count - 1; i++)
            {
                Vector2 a = points[i], b = points[i + 1];
                float segLen = (b - a).magnitude;
                if (segLen < 0.01f) continue;
                Vector2 dir = (b - a) / segLen;
                int kStart = Mathf.FloorToInt(acc / period);
                int kEnd = Mathf.FloorToInt((acc + segLen) / period);
                for (int k = kStart; k <= kEnd; k++)
                {
                    float s = Mathf.Max(k * period - acc, 0f);
                    float e = Mathf.Min(k * period - acc + dash, segLen);
                    if (e - s < 0.05f) continue;
                    Vector2 mid = a + dir * ((s + e) * 0.5f);
                    builder.AddFlatQuad(new Vector3(mid.x, 0f, mid.y),
                        new Vector3(dir.x, 0f, dir.y), lineWidth, e - s, y);
                }
                acc += segLen;
            }
        }

        /// <summary>
        /// v23 人行道鋪面伸縮縫：沿折線每 spacing 公尺一道橫線
        /// （v52 間距依品質級分級，見 SeamSpacingFor），offset 為縫中心
        /// 距路中心線距離（正負分兩側），bandWidth 為單側人行道寬。
        /// 整數步進避免浮點迴圈問題（同 AddDashes 規則）。
        /// </summary>
        static void AddSidewalkSeams(MeshBuilder builder, List<Vector2> points,
            float offset, float bandWidth, float y, float spacing)
        {
            float acc = 0f;
            for (int i = 0; i < points.Count - 1; i++)
            {
                Vector2 a = points[i], b = points[i + 1];
                float segLen = (b - a).magnitude;
                if (segLen < 0.01f) continue;
                Vector2 dir = (b - a) / segLen;
                Vector2 normal = new Vector2(dir.y, -dir.x);
                int kStart = Mathf.CeilToInt(acc / spacing);
                int kEnd = Mathf.FloorToInt((acc + segLen) / spacing);
                for (int k = kStart; k <= kEnd; k++)
                {
                    float s = k * spacing - acc;
                    Vector2 p = a + dir * s + normal * offset;
                    builder.AddFlatQuad(new Vector3(p.x, 0f, p.y),
                        new Vector3(dir.x, 0f, dir.y), bandWidth, 0.06f, y);
                }
                acc += segLen;
            }
        }

        /// <summary>
        /// 沿路確定性放置路樹（兩側、間距 22m、雜湊缺口）與路燈（交錯兩側、
        /// 間距 30m、燈臂伸向路面）。偏移 = 路半寬 + 路側淨距，避開路面；
        /// 距折線兩端 8m 內不放（路口近似淨空，無交叉路口資料時的保守做法）。
        /// 步進一律整數 step * 整數間距 + 整數相位，避免浮點迴圈逼近問題；
        /// 每 feature 另有迭代硬上限防異常長折線。
        /// 位置為程序近似，非 OSM 樹木/路燈節點實測位置。
        /// </summary>
        static void BuildStreetFurniture(TileFeature f, float width, bool treeRoad,
            List<KeyValuePair<List<Vector2>, float>> roads,
            System.Func<string, Color, bool, float, Bucket> getBucket, TileBudget budget)
        {
            const int TreeSpacing = 22, LampSpacing = 30;
            float half = width * 0.5f;
            float totalLen = 0f;
            for (int i = 0; i < f.Points.Count - 1; i++)
                totalLen += (f.Points[i + 1] - f.Points[i]).magnitude;
            if (totalLen < 24f) return;

            int treePhase = 6 + Hash(f.Id, 11) % TreeSpacing;
            int lampPhase = 4 + Hash(f.Id, 23) % LampSpacing;
            int treeStep = 0, lampStep = 0, guard = 0;
            float acc = 0f;
            for (int i = 0; i < f.Points.Count - 1; i++)
            {
                Vector2 a = f.Points[i], b = f.Points[i + 1];
                float segLen = (b - a).magnitude;
                if (segLen < 0.01f) continue;
                Vector2 dir = (b - a) / segLen;
                Vector2 perp = new Vector2(dir.y, -dir.x);
                float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;

                while (treeRoad && budget.Trees < budget.Street.Trees
                       && treePhase + treeStep * TreeSpacing <= acc + segLen)
                {
                    if (++guard > 600) return;
                    float dist = treePhase + treeStep * TreeSpacing;
                    int step = treeStep++;
                    if (dist < 8f || dist > totalLen - 8f) continue;
                    Vector2 at = a + dir * Mathf.Max(0f, dist - acc);
                    for (int s = 0; s < 2 && budget.Trees < budget.Street.Trees; s++)
                    {
                        int side = s == 0 ? 1 : -1;
                        int h = Hash(f.Id, 1000 + step * 2 + s);
                        if (h % 100 < 18) continue; // 出入口/缺口近似
                        Vector2 p = at + perp * (side * (half + 1.5f));
                        // v65 交叉道路淨空：樹幹不得落在橫交路面
                        if (BuildingGenerator.PointIntrudesRoad(p, roads, 0.4f)) continue;
                        float trunkH = 2.7f + (h % 5) * 0.22f;
                        float canopyR = 1.55f + ((h >> 3) % 5) * 0.22f;
                        getBucket("tree_pit", SimPalette.TreePit, false, 0.15f).Builder
                            .AddFlatQuad(new Vector3(p.x, 0f, p.y),
                                new Vector3(dir.x, 0f, dir.y), 1.35f, 1.35f, 0.085f);
                        getBucket("tree_trunk", SimPalette.TreeTrunk, false, 0.15f).Builder
                            .AddCylinder(new Vector3(p.x, 0f, p.y), 0.15f, trunkH, 5);
                        int variant = h % 3;
                        // v65 行道樹多團葉簇+葉紋（舊版單顆球如棒棒糖）
                        MeshBuilder canopyB = getBucket(
                            "tex7_tree_canopy_" + variant,
                            SimPalette.TreeCanopy(variant), true, 0.0f).Builder;
                        for (int ci = 0; ci < 4; ci++)
                        {
                            float ca = ci * 2.399f + (h % 10) * 0.6f;
                            float cd = ci == 0 ? 0.15f
                                : canopyR * (0.42f + ((h >> ci) % 3) * 0.14f);
                            float cr = canopyR * (0.52f + ((h >> (ci + 2)) % 3) * 0.10f);
                            canopyB.AddCanopy(new Vector3(
                                p.x + Mathf.Cos(ca) * cd,
                                trunkH + canopyR * (0.55f + (ci % 3) * 0.30f),
                                p.y + Mathf.Sin(ca) * cd),
                                cr, cr * 0.74f, budget.CanopySegments);
                        }
                        budget.Trees++;
                    }
                }

                while (budget.Lamps < budget.Street.Lamps
                       && lampPhase + lampStep * LampSpacing <= acc + segLen)
                {
                    if (++guard > 600) return;
                    float dist = lampPhase + lampStep * LampSpacing;
                    int step = lampStep++;
                    if (dist < 6f || dist > totalLen - 6f) continue;
                    int h = Hash(f.Id, 5000 + step);
                    if (h % 100 < 8) continue;
                    int side = (step + (h & 1)) % 2 == 0 ? 1 : -1; // 交錯兩側
                    Vector2 at = a + dir * Mathf.Max(0f, dist - acc);
                    Vector2 p = at + perp * (side * (half + 0.8f));
                    if (BuildingGenerator.PointIntrudesRoad(p, roads, 0.3f)) continue;
                    MeshBuilder pole = getBucket("lamp_pole", SimPalette.LampPole,
                        false, 0.4f).Builder;
                    pole.AddCylinder(new Vector3(p.x, 0f, p.y), 0.07f, 6.2f, 5);
                    pole.AddBox(new Vector3(p.x, 0.22f, p.y),
                        new Vector3(0.38f, 0.44f, 0.38f), yaw);
                    // 燈臂伸向路面中心（-side 方向），燈頭懸於路緣上方
                    Vector2 armC = p - perp * (side * 1.15f);
                    pole.AddBox(new Vector3(armC.x, 6.08f, armC.y),
                        new Vector3(2.5f, 0.12f, 0.12f), yaw);
                    Vector2 headC = p - perp * (side * 2.25f);
                    getBucket("lamp_head", SimPalette.LampHead, false, 0.5f).Builder
                        .AddBox(new Vector3(headC.x, 5.98f, headC.y),
                            new Vector3(0.9f, 0.15f, 0.34f), yaw);
                    budget.Lamps++;
                }
                acc += segLen;
            }
        }

        /// <summary>v12 路邊停放機車/汽車（程序近似、確定性雜湊、上限 90/tile）：
        /// 台灣市區路緣常見景象；停在路緣內側 1.1m，不侵入車道中央。</summary>
        static void BuildParkedVehicles(TileFeature f, float width,
            System.Func<string, Color, bool, float, Bucket> getBucket, TileBudget budget)
        {
            float half = width * 0.5f;
            float totalLen = 0f;
            for (int i = 0; i < f.Points.Count - 1; i++)
                totalLen += (f.Points[i + 1] - f.Points[i]).magnitude;
            if (totalLen < 40f) return;
            Color[] carColors = {
                new Color(0.85f,0.85f,0.87f), new Color(0.15f,0.16f,0.20f),
                new Color(0.55f,0.58f,0.62f), new Color(0.60f,0.15f,0.15f),
                new Color(0.20f,0.32f,0.58f), new Color(0.90f,0.88f,0.84f) };
            int phase = 10 + Hash(f.Id, 41000) % 26;
            int step = 0, guard = 0;
            float acc = 0f;
            for (int i = 0; i < f.Points.Count - 1; i++)
            {
                Vector2 a = f.Points[i], b = f.Points[i + 1];
                float segLen = (b - a).magnitude;
                if (segLen < 0.01f) continue;
                Vector2 dir = (b - a) / segLen;
                Vector2 perp = new Vector2(dir.y, -dir.x);
                float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                while (budget.Parked < budget.Street.Parked && phase + step * 26 <= acc + segLen)
                {
                    if (++guard > 400) return;
                    float dist = phase + step * 26;
                    int s = step++;
                    if (dist < 14f || dist > totalLen - 14f) continue;
                    int h = Hash(f.Id, 42000 + s);
                    if (h % 100 < 45) continue; // 空位/出入口
                    int side = (h >> 3) % 2 == 0 ? 1 : -1;
                    Vector2 at = a + dir * Mathf.Max(0f, dist - acc);
                    if ((h >> 5) % 100 < 55)
                    {   // 機車一排 3-5 台（斜停近似）
                        int n = 3 + (h >> 7) % 3;
                        for (int k = 0; k < n && budget.Parked < budget.Street.Parked; k++)
                        {
                            Vector2 p = at + dir * (k * 0.85f)
                                        + perp * (side * (half - 0.75f));
                            MeshBuilder body = getBucket("scooter_" + ((h + k) % 4),
                                carColors[(h + k) % carColors.Length], true, 0.4f).Builder;
                            body.AddBox(new Vector3(p.x, 0.55f, p.y),
                                new Vector3(0.42f, 0.62f, 1.55f), yaw + side * 18f);
                            getBucket("scooter_seat", new Color(0.12f,0.12f,0.13f), false, 0.3f)
                                .Builder.AddBox(new Vector3(p.x, 0.92f, p.y),
                                    new Vector3(0.36f, 0.16f, 0.85f), yaw + side * 18f);
                            budget.Parked++;
                        }
                    }
                    else
                    {   // 汽車：車身+車頂+玻璃+輪
                        Vector2 p = at + perp * (side * (half - 1.15f));
                        Color c = carColors[h % carColors.Length];
                        MeshBuilder body = getBucket("car_" + (h % carColors.Length), c, true, 0.55f).Builder;
                        body.AddBox(new Vector3(p.x, 0.55f, p.y),
                            new Vector3(1.78f, 0.62f, 4.45f), yaw);
                        getBucket("car_glass", new Color(0.14f,0.20f,0.26f), false, 0.6f)
                            .Builder.AddBox(new Vector3(p.x, 1.08f, p.y),
                                new Vector3(1.62f, 0.52f, 2.35f), yaw);
                        body.AddBox(new Vector3(p.x, 1.38f, p.y),
                            new Vector3(1.66f, 0.10f, 2.45f), yaw);
                        MeshBuilder wheel = getBucket("car_wheel",
                            new Color(0.08f,0.08f,0.09f), false, 0.3f).Builder;
                        foreach (float dz in new[] { -1.45f, 1.45f })
                            foreach (float dx in new[] { -0.82f, 0.82f })
                            {
                                Vector2 wp = p + dir * dz + perp * dx;
                                wheel.AddBox(new Vector3(wp.x, 0.32f, wp.y),
                                    new Vector3(0.22f, 0.64f, 0.64f), yaw);
                            }
                        budget.Parked++;
                    }
                }
                acc += segLen;
            }
        }

        sealed class RoadArm
        {
            public string Id;
            public string Highway;
            public float Width;
            public Vector2 Node;
            public Vector2 Dir;
            public float SegLen;
        }

        /// <summary>
        /// v11 路口斑馬線＋停止線（由 OSM 道路幾何推導，非實測標線資料）：
        /// 道路折線共享座標節點收集各方向「臂」，去重近平行方向後若 ≥3 臂且
        /// 來自 ≥2 條路，判定為路口；在主要道路臂（寬 ≥8m，匝道/高速除外）
        /// 上、依橫交道路半寬外推處畫縱向白條斑馬線（條寬/間隔 0.45m、帶深 3m，
        /// 台灣常見型式近似）與其外側停止線。
        /// 要素以重心歸屬單一 tile，故每臂只由擁有該路段的 tile 繪製、不重複；
        /// 但橫交路段若歸屬其他 tile，本 tile 可能看不到完整路口而漏畫
        /// （離線統計：per-tile 可判定路口約為全域的一半，誠實標註）。
        /// 每 tile 上限 120 臂守頂點成本（離線統計單 tile 最多 97 臂）。
        /// </summary>
        static int BuildCrosswalks(MapTileData data,
            System.Func<string, Color, bool, float, Bucket> getBucket, TileBudget budget)
        {
            var nodes = new Dictionary<long, List<RoadArm>>();
            foreach (TileFeature f in data.Features)
            {
                if (f.Category != "road" || f.Points == null || f.Points.Count < 2) continue;
                string hw = f.Tag("highway") ?? "";
                bool major = hw == "primary" || hw == "secondary"
                             || hw == "tertiary" || hw == "trunk";
                bool minor = hw == "residential" || hw == "unclassified"
                             || hw == "living_street";
                if (!major && !minor) continue; // 匝道/高速/小徑不設斑馬線
                float width = Mathf.Clamp(f.WidthM > 0 ? f.WidthM : 6f, 1.2f, 45f);
                for (int i = 0; i < f.Points.Count; i++)
                {
                    Vector2 p = f.Points[i];
                    long key = ((long)Mathf.RoundToInt(p.x * 2f) << 32)
                               ^ (uint)Mathf.RoundToInt(p.y * 2f);
                    for (int j = i - 1; j <= i + 1; j += 2)
                    {
                        if (j < 0 || j >= f.Points.Count) continue;
                        Vector2 d = f.Points[j] - p;
                        float len = d.magnitude;
                        if (len < 3f) continue;
                        List<RoadArm> arms;
                        if (!nodes.TryGetValue(key, out arms))
                        {
                            arms = new List<RoadArm>();
                            nodes[key] = arms;
                        }
                        arms.Add(new RoadArm
                        {
                            Id = f.Id, Highway = hw, Width = width,
                            Node = p, Dir = d / len, SegLen = len,
                        });
                    }
                }
            }

            var keys = new List<long>(nodes.Keys);
            keys.Sort(); // 確定性順序（上限截斷時結果一致）
            MeshBuilder marking = null;
            int drawn = 0;
            foreach (long key in keys)
            {
                if (drawn >= 120) break;
                // 去重近平行同向臂（雙向分離車道/同路重複段）
                var uniq = new List<RoadArm>();
                foreach (RoadArm arm in nodes[key])
                {
                    bool dup = false;
                    foreach (RoadArm u in uniq)
                        if (Vector2.Dot(arm.Dir, u.Dir) > 0.94f) { dup = true; break; }
                    if (!dup) uniq.Add(arm);
                }
                if (uniq.Count < 3) continue;
                var ids = new HashSet<string>();
                bool anyMajor = false;
                foreach (RoadArm arm in uniq)
                {
                    ids.Add(arm.Id);
                    if (arm.Highway != "residential" && arm.Highway != "unclassified"
                        && arm.Highway != "living_street") anyMajor = true;
                }
                if (ids.Count < 2 || !anyMajor) continue; // 單路彎折不是路口

                foreach (RoadArm arm in uniq)
                {
                    if (drawn >= 120) break;
                    bool major = arm.Highway == "primary" || arm.Highway == "secondary"
                                 || arm.Highway == "tertiary" || arm.Highway == "trunk";
                    if (!major || arm.Width < 8f) continue;
                    // 斑馬線帶中心：橫交（非平行）道路最大半寬 + 帶半深 + 間隔
                    float crossHalf = 3f;
                    foreach (RoadArm other in uniq)
                        if (Mathf.Abs(Vector2.Dot(arm.Dir, other.Dir)) < 0.7f)
                            crossHalf = Mathf.Max(crossHalf, other.Width * 0.5f);
                    float offset = crossHalf + 2.2f;
                    if (offset + 2.6f > arm.SegLen) continue; // 下一節點太近，不硬畫
                    if (marking == null)
                        marking = getBucket("marking", SimPalette.RoadMarking, false, 0.15f).Builder;
                    Vector2 perp = new Vector2(arm.Dir.y, -arm.Dir.x);
                    Vector3 fwd = new Vector3(arm.Dir.x, 0f, arm.Dir.y);
                    float usable = arm.Width - 1.6f;
                    int bars = Mathf.Max(1, Mathf.FloorToInt((usable + 0.45f) / 0.9f));
                    float start = -(bars - 1) * 0.9f * 0.5f;
                    for (int b = 0; b < bars; b++)
                    {
                        Vector2 c = arm.Node + arm.Dir * offset + perp * (start + b * 0.9f);
                        marking.AddFlatQuad(new Vector3(c.x, 0f, c.y), fwd, 0.45f, 3f, 0.19f);
                    }
                    // 停止線（斑馬線外側 0.8m）
                    Vector2 s = arm.Node + arm.Dir * (offset + 2.3f);
                    marking.AddFlatQuad(new Vector3(s.x, 0f, s.y), fwd,
                        arm.Width - 1.2f, 0.4f, 0.19f);
                    // v12 機車待轉格（停止線外側白框，台灣路口近似）；
                    // v69 補齊左右兩側框線（舊版只有前後兩條，讀感像
                    // 兩條雜線而非待轉格）
                    Vector2 boxC = arm.Node + arm.Dir * (offset + 4.6f)
                                   + perp * (arm.Width * 0.28f);
                    float bw = Mathf.Min(4.2f, arm.Width * 0.42f);
                    marking.AddFlatQuad(new Vector3(boxC.x, 0f, boxC.y), fwd, bw, 0.25f, 0.195f);
                    Vector2 boxB = boxC + arm.Dir * 2.4f;
                    marking.AddFlatQuad(new Vector3(boxB.x, 0f, boxB.y), fwd, bw, 0.25f, 0.195f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector2 boxS = boxC + arm.Dir * 1.2f + perp * (bw * 0.5f * side);
                        marking.AddFlatQuad(new Vector3(boxS.x, 0f, boxS.y), fwd, 0.25f, 2.65f, 0.195f);
                    }
                    // v69 車道方向箭頭（直行）：來車側（-perp）各車道中心、
                    // 停止線後方，箭頭朝路口（-Dir）。位置由斷面推導，
                    // 非實測標線；路段太短不硬畫。
                    if (offset + 10f <= arm.SegLen)
                    {
                        RoadSectionLogic.Section armSec =
                            RoadSectionLogic.For(arm.Width, true);
                        Vector3 head = new Vector3(-arm.Dir.x, 0f, -arm.Dir.y);
                        foreach (float lc in armSec.LaneCenterOffsets)
                        {
                            Vector2 ac = arm.Node + arm.Dir * (offset + 8.2f)
                                         - perp * lc;
                            marking.AddFlatQuad(new Vector3(ac.x, 0f, ac.y),
                                head, 0.45f, 2.4f, 0.195f);
                            Vector2 tip = ac - arm.Dir * 1.2f;
                            for (int side = -1; side <= 1; side += 2)
                            {
                                Vector2 hd = (-arm.Dir * 0.64f
                                              + perp * (0.77f * side)).normalized;
                                Vector2 hc = tip - hd * 0.55f;
                                marking.AddFlatQuad(new Vector3(hc.x, 0f, hc.y),
                                    new Vector3(hd.x, 0f, hd.y), 0.4f, 1.1f, 0.195f);
                            }
                        }
                    }
                    // v70 台灣版號誌（橫式燈箱+懸臂+遮光罩+行人小綠人倒數，
                    // 見 BuildTaiwanSignal；位置近似非逐路口實測）
                    if (budget.Signals < 40)
                    {
                        BuildTaiwanSignal(arm, offset, perp, getBucket);
                        budget.Signals++;
                    }
                    drawn++;
                }
            }
            return drawn;
        }


        /// <summary>
        /// v70 台灣版交通號誌（程序近似、非逐路口實測）：
        /// - 車行：懸臂伸至來車道上方橫式燈箱（駕駛視角左紅中黃右綠），
        ///   附背板與遮光罩（上罩+兩側頰板）；桿上另有直式輔助燈箱。
        ///   燈面朝 +Dir（來車在路口外側沿 -Dir 接近，舊版燈面朝 -Dir
        ///   等於朝離開路口的車流，本版修正）。
        /// - 行人：桿下行人燈箱朝斑馬線對側（-perp），小紅人/小綠人
        ///   人形段（站立/跨步）+ 兩位數七段倒數，材質由 SignalCycle
        ///   依 SignalTimingLogic 切換（閃爍/倒數）。
        /// 相位依臂方向分雙相位（東西 0 / 南北 1，全圖同步近似）。
        /// 成本：倒數 28 段各一材質桶（僅含號誌的 tile），v73 複查
        /// draw call 時評估。
        /// </summary>
        static void BuildTaiwanSignal(RoadArm arm, float offset, Vector2 perp,
            System.Func<string, Color, bool, float, Bucket> getBucket)
        {
            // 桿位：來車近側右角（駕駛朝 -Dir，右手側為 -perp），
            // 台灣慣例；舊版在 +perp 遠側左邊，近景自測發現後修正
            Vector2 sp = arm.Node + arm.Dir * (offset + 1.2f)
                         - perp * (arm.Width * 0.5f + 0.9f);
            int phase = Mathf.Abs(arm.Dir.x) >= Mathf.Abs(arm.Dir.y) ? 0 : 1;
            // v74 一併登記斑馬線/停止線幾何（與上方繪製公式同源：
            // 斑馬線帶中心 offset、停止線 offset+2.3，皆在臂中心線）
            SignalCycle.RegisterSpot(sp, phase, arm.Dir, arm.Node,
                arm.Node + arm.Dir * offset,
                arm.Node + arm.Dir * (offset + 2.3f),
                arm.Width * 0.5f); // v20 車流停等用
            float syaw = Mathf.Atan2(arm.Dir.x, arm.Dir.y) * Mathf.Rad2Deg;
            MeshBuilder pole = getBucket("signal_pole",
                new Color(0.32f, 0.34f, 0.34f), false, 0.4f).Builder;
            MeshBuilder housing = getBucket("signal_housing",
                new Color(0.13f, 0.13f, 0.14f), false, 0.4f).Builder;
            pole.AddCylinder(new Vector3(sp.x, 0f, sp.y), 0.10f, 6.3f, 6);
            pole.AddBox(new Vector3(sp.x, 0.25f, sp.y),
                new Vector3(0.42f, 0.5f, 0.42f), syaw); // 基座

            string[] lampNames = { "signal_red", "signal_yellow", "signal_green" };
            // 懸臂：由右角桿頂伸至來車道（-perp 半幅）上方，長約 0.28w+0.9
            Vector2 hc = arm.Node + arm.Dir * (offset + 1.2f)
                         - perp * (arm.Width * 0.22f);
            pole.AddBeam(new Vector3(sp.x, 6.1f, sp.y),
                         new Vector3(hc.x, 6.1f, hc.y), 0.14f);
            pole.AddBeam(new Vector3(hc.x, 6.1f, hc.y),
                         new Vector3(hc.x, 5.82f, hc.y), 0.09f); // 吊桿
            // 橫式燈箱 + 背板（燈面朝 +Dir 來車）
            housing.AddBox(new Vector3(hc.x, 5.55f, hc.y),
                new Vector3(1.34f, 0.44f, 0.34f), syaw);
            Vector2 back = hc - arm.Dir * 0.18f;
            housing.AddBox(new Vector3(back.x, 5.55f, back.y),
                new Vector3(1.46f, 0.56f, 0.04f), syaw);
            // 駕駛視角左=perp 側：紅(+0.44) 黃(0) 綠(-0.44)
            float[] lampOff = { 0.44f, 0f, -0.44f };
            for (int l = 0; l < 3; l++)
            {
                Vector2 lp = hc + perp * lampOff[l] + arm.Dir * 0.19f;
                getBucket(lampNames[l] + phase, SignalCycle.LampColor(phase, l),
                          false, 0.3f).Builder.AddBox(
                    new Vector3(lp.x, 5.55f, lp.y),
                    new Vector3(0.30f, 0.30f, 0.07f), syaw);
                // 遮光罩：上罩 + 兩側頰板（朝來車伸出）
                Vector2 visor = hc + perp * lampOff[l] + arm.Dir * 0.32f;
                housing.AddBox(new Vector3(visor.x, 5.76f, visor.y),
                    new Vector3(0.38f, 0.05f, 0.36f), syaw);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 cheek = visor + perp * (0.17f * side);
                    housing.AddBox(new Vector3(cheek.x, 5.55f, cheek.y),
                        new Vector3(0.04f, 0.36f, 0.34f), syaw);
                }
            }
            // 直式輔助燈箱（桿上，燈面同朝 +Dir；舊版朝向錯誤一併修正）
            housing.AddBox(new Vector3(sp.x, 4.55f, sp.y),
                new Vector3(0.42f, 1.18f, 0.30f), syaw);
            float[] lampY = { 4.92f, 4.55f, 4.18f };
            for (int l = 0; l < 3; l++)
            {
                Vector2 lp = sp + arm.Dir * 0.17f;
                getBucket(lampNames[l] + phase, SignalCycle.LampColor(phase, l),
                          false, 0.3f).Builder.AddBox(
                    new Vector3(lp.x, lampY[l], lp.y),
                    new Vector3(0.26f, 0.26f, 0.07f), syaw);
                Vector2 visor = sp + arm.Dir * 0.28f;
                housing.AddBox(new Vector3(visor.x, lampY[l] + 0.17f, visor.y),
                    new Vector3(0.34f, 0.05f, 0.30f), syaw);
            }

            // 行人燈箱：朝斑馬線對側（+perp，給對側等待行人看），
            // 小紅人/小綠人 + 倒數。觀者在 +perp 側朝 -perp 看，
            // 觀者左 = -Dir，故 u 沿 Dir 時左側為負（下方座標已鏡像）
            Vector2 pc = sp + perp * 0.30f;
            housing.AddBox(new Vector3(pc.x, 2.75f, pc.y),
                new Vector3(0.22f, 0.62f, 1.04f), syaw);
            Vector2 face = pc + perp * 0.13f;
            // 燈箱平面座標：u 沿 Dir（觀者左=-Dir）、v 垂直
            System.Action<MeshBuilder, float, float, float, float> segBox =
                (b, u, v, w, h) =>
                {
                    Vector2 c = face + arm.Dir * u;
                    b.AddBox(new Vector3(c.x, 2.75f + v, c.y),
                             new Vector3(0.05f, h, w), syaw);
                };
            // 小紅人（觀者左，u=-0.32）：站立人形
            MeshBuilder pedRed = getBucket("signal_ped_red" + phase,
                SignalCycle.PedLampColor(phase, 0), false, 0.3f).Builder;
            segBox(pedRed, -0.32f, 0.20f, 0.11f, 0.11f);         // 頭
            segBox(pedRed, -0.32f, 0.02f, 0.10f, 0.24f);         // 軀幹
            segBox(pedRed, -0.275f, -0.20f, 0.05f, 0.22f);       // 左腿
            segBox(pedRed, -0.365f, -0.20f, 0.05f, 0.22f);       // 右腿
            // 小綠人（u=-0.08）：跨步人形（前後腿錯開近似行走）
            MeshBuilder pedGreen = getBucket("signal_ped_green" + phase,
                SignalCycle.PedLampColor(phase, 1), false, 0.3f).Builder;
            segBox(pedGreen, -0.10f, 0.20f, 0.11f, 0.11f);       // 頭
            segBox(pedGreen, -0.08f, 0.02f, 0.10f, 0.24f);       // 軀幹
            segBox(pedGreen, -0.16f, -0.18f, 0.05f, 0.24f);      // 前腿
            segBox(pedGreen, 0.01f, -0.20f, 0.05f, 0.22f);       // 後腿
            segBox(pedGreen, -0.17f, 0.04f, 0.04f, 0.18f);       // 擺臂
            // 兩位數七段倒數（觀者右側：十位 u=+0.16、個位 u=+0.38）
            // 段序 a b c d e f g（SignalTimingLogic.SevenSegmentMask）；
            // b/c 為觀者右段（u 較大）、e/f 為觀者左段（u 較小）
            float[] segU = { 0f, 0.075f, 0.075f, 0f, -0.075f, -0.075f, 0f };
            float[] segV = { 0.15f, 0.075f, -0.075f, -0.15f, -0.075f, 0.075f, 0f };
            float[] digitU = { 0.16f, 0.38f };
            for (int d = 0; d < 2; d++)
                for (int sg = 0; sg < 7; sg++)
                {
                    bool horiz = sg == 0 || sg == 3 || sg == 6;
                    MeshBuilder b = getBucket(
                        "signal_cd" + phase + "_" + d + "_" + sg,
                        SignalCycle.CountdownSegColor(phase, d, sg),
                        false, 0.3f).Builder;
                    segBox(b, digitU[d] + segU[sg], segV[sg],
                           horiz ? 0.15f : 0.035f, horiz ? 0.035f : 0.15f);
                }
        }

        static void BuildBuilding(TileFeature f,
            List<KeyValuePair<List<Vector2>, float>> roads,
            System.Func<string, Color, bool, float, Bucket> getBucket, BuiltTile built,
            TileBudget budget)
        {
            // v35 地標專屬建模覆寫（名稱+座標匹配），命中略過一般擠出。
            // 必須在淨空略過之前：地標量體由專屬建模控制不壓路面，
            // 若先看 ClearSkip，高雄車站大佔地會被誤刪、整個特區消失
            // （v65 使用者實測車站空一大塊根因）。
            if (LandmarkBuilder.TryBuildBuilding(f, getBucket, built)) return;
            // v65 淨空預計算：侵入過深的一般建築略過
            if (f.ClearSkip) { built.SkippedBuildings++; return; }
            List<List<Vector2>> preRings = f.PolygonRings();
            float preArea = preRings.Count > 0
                ? Mathf.Abs(MeshBuilder.SignedArea(
                    MeshBuilder.CleanPolygon(preRings[0]))) : 200f;
            Vector2 preCentroid = preRings.Count > 0
                ? MeshBuilder.Centroid(MeshBuilder.CleanPolygon(preRings[0]))
                : Vector2.zero;
            float height = BuildingGenerator.ResolveHeight(f, preArea, preCentroid);
            // v36 特區抑制：區內通用建築跳過、過渡帶限高（防穿透天棚）
            float districtCap;
            if (InStationDistrict(preCentroid, out districtCap))
            {
                if (districtCap <= 0f) { built.SkippedBuildings++; return; }
                height = Mathf.Min(height, districtCap);
            }
            Color wall = SimPalette.BuildingWall(f.Id);
            int variant = SimPalette.FacadeVariant(f.Id, height);
            string wallKey = "facade" + variant + "_" + ColorUtility.ToHtmlStringRGB(wall);
            MeshBuilder walls = getBucket(wallKey, wall, true, 0.15f).Builder;
            MeshBuilder roofs = getBucket("roof", SimPalette.Roof, false, 0.15f).Builder;
            List<List<Vector2>> rings = f.PolygonRings();
            for (int r = 0; r < rings.Count; r++)
            {
                List<Vector2> clean = MeshBuilder.CleanPolygon(rings[r]);
                if (clean.Count < 3) continue;
                // 大型佔地縮回路緣內（保留建築，不移除）
                if (f.ClearScale > 0f && f.ClearScale < 1f)
                {
                    Vector2 cc = MeshBuilder.Centroid(clean);
                    for (int i = 0; i < clean.Count; i++)
                        clean[i] = cc + (clean[i] - cc) * f.ClearScale;
                }
                // v65 套用全域預計算位移，再逐邊檢查同分塊道路防呆
                if (f.ClearDx != 0f || f.ClearDz != 0f)
                {
                    for (int i = 0; i < clean.Count; i++)
                        clean[i] += new Vector2(f.ClearDx, f.ClearDz);
                    built.RoadShiftedBuildings++;
                }
                bool shifted;
                if (!BuildingGenerator.ClearRoadIntrusion(clean, roads, out shifted))
                {
                    built.SkippedBuildings++;
                    continue;
                }
                if (shifted && f.ClearDx == 0f && f.ClearDz == 0f) built.RoadShiftedBuildings++;
                Vector2 centroid = MeshBuilder.Centroid(clean);
                walls.AddExtrudedPolygon(clean, height, roofs, 0f); // 貼地
                built.BuildingBounds.Add(BuildingGenerator.FootprintBounds(clean, height));
                BuildRoofDetail(f, clean, centroid, height, r, getBucket, budget);
                BuildArcade(f, clean, centroid, height, roads, getBucket, budget);
            }
        }


        /// <summary>
        /// v15 騎樓（台灣臨路建築特徵，程序近似非逐棟查證）：找最靠近寬路（半寬>=3.5m）
        /// 的建築面，面寬>=7m、樓高 6-40m、面距路緣 1.2-7m 時，沿面加柱列（約4.5m一柱）、
        /// 3.45m 頂板、正面楣樑帶、暗色店面帶與騎樓地坪。深度 = min(2.4, 距路緣-0.5)，
        /// 柱列與頂板不侵入道路淨空（距中心線 >= 半寬+0.5）。每 tile 上限 36 棟守效能。
        /// 真實騎樓為一樓退縮、二樓以上出挑；本模型建築為實心擠出，以柱列+頂板+暗色
        /// 店面帶近似街面讀感，誠實標註非結構還原。
        /// </summary>
        static void BuildArcade(TileFeature f, List<Vector2> clean, Vector2 centroid,
            float height, List<KeyValuePair<List<Vector2>, float>> roads,
            System.Func<string, Color, bool, float, Bucket> getBucket, TileBudget budget)
        {
            if (budget.Arcades >= budget.Caps.Arcades) return;
            if (height < 6f || height > 40f) return;
            if (Mathf.Abs(MeshBuilder.SignedArea(clean)) < 80f) return;
            if (Hash(f.Id, 9100) % 100 >= 65) return;
            // 最近的寬路（以重心距粗選，避免逐邊掃全部道路）
            List<Vector2> bestRoad = null; float bestHalf = 0f, bestDist = float.MaxValue;
            for (int i = 0; i < roads.Count; i++)
            {
                if (roads[i].Value < 3.5f) continue;
                float d = BuildingGenerator.DistanceToPolyline(centroid, roads[i].Key);
                if (d < bestDist) { bestDist = d; bestRoad = roads[i].Key; bestHalf = roads[i].Value; }
            }
            if (bestRoad == null || bestDist > bestHalf + 30f) return;
            // 找距該路最近的建築邊（臨路面）
            Vector2 bp0 = Vector2.zero, bp1 = Vector2.zero;
            float bestGap = float.MaxValue;
            for (int i = 0; i < clean.Count; i++)
            {
                Vector2 p0 = clean[i], p1 = clean[(i + 1) % clean.Count];
                if ((p1 - p0).magnitude < 7f) continue;
                Vector2 mid = (p0 + p1) * 0.5f;
                float gap = BuildingGenerator.DistanceToPolyline(mid, bestRoad) - bestHalf;
                if (gap < bestGap) { bestGap = gap; bp0 = p0; bp1 = p1; }
            }
            if (bestGap < 1.2f || bestGap > 7f) return;
            Vector2 edge = bp1 - bp0;
            float len = edge.magnitude;
            Vector2 dir = edge / len;
            Vector2 mid2 = (bp0 + bp1) * 0.5f;
            Vector2 outward = new Vector2(dir.y, -dir.x);
            if (Vector2.Dot(outward, mid2 - centroid) < 0f) outward = -outward;
            // 外法線須朝向道路，否則此面非臨路面
            if (BuildingGenerator.DistanceToPolyline(mid2 + outward * 2f, bestRoad)
                > BuildingGenerator.DistanceToPolyline(mid2, bestRoad)) return;
            float depth = Mathf.Min(2.4f, bestGap - 0.5f);
            if (depth < 1.2f) return;
            float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            MeshBuilder slab = getBucket("arcade_slab", new Color(0.42f, 0.40f, 0.37f), true, 0.15f).Builder;
            Vector2 slabC = mid2 + outward * (depth * 0.5f);
            slab.AddBox(new Vector3(slabC.x, 3.45f, slabC.y), new Vector3(depth, 0.35f, len), yaw);
            // 正面楣樑帶（招牌底帶近似， muted 色非真實店名）
            Vector2 fasciaC = mid2 + outward * (depth - 0.09f);
            getBucket("arcade_fascia", new Color(0.30f, 0.34f, 0.38f), false, 0.3f).Builder
                .AddBox(new Vector3(fasciaC.x, 3.05f, fasciaC.y), new Vector3(0.18f, 0.75f, len), yaw);
            // 柱列
            MeshBuilder col = getBucket("arcade_column", new Color(0.50f, 0.47f, 0.42f), true, 0.15f).Builder;
            int cols = Mathf.Max(2, Mathf.RoundToInt(len / 4.5f) + 1);
            for (int i = 0; i < cols; i++)
            {
                float t = cols == 1 ? 0.5f : (float)i / (cols - 1);
                Vector2 at = Vector2.Lerp(bp0, bp1, 0.04f + 0.92f * t) + outward * (depth - 0.35f);
                col.AddBox(new Vector3(at.x, 1.65f, at.y), new Vector3(0.45f, 3.3f, 0.45f), yaw);
            }
            // 暗色店面帶（玻璃/騎樓內側陰影近似）
            Vector2 shopC = mid2 + outward * 0.07f;
            getBucket("storefront", new Color(0.10f, 0.13f, 0.16f), false, 0.6f).Builder
                .AddBox(new Vector3(shopC.x, 1.5f, shopC.y), new Vector3(0.14f, 3.0f, len * 0.96f), yaw);
            // 騎樓地坪
            Vector2 floorC = mid2 + outward * (depth * 0.5f);
            getBucket("arcade_floor", new Color(0.44f, 0.42f, 0.39f), false, 0.15f).Builder
                .AddFlatQuad(new Vector3(floorC.x, 0f, floorC.y),
                    new Vector3(dir.x, 0f, dir.y), depth, len, 0.085f);
            budget.Arcades++;
        }

        /// <summary>
        /// v9 屋頂細節（程序近似，非實測屋頂）：女兒牆沿佔地邊緣、水塔（不鏽鋼筒+錐蓋）、
        /// 鐵皮加蓋（依 id 雜湊選藍灰/鏽/銀灰）、樓梯間小屋。依 id 雜湊 + 面積/高度門檻
        /// 決定，位置取多邊形內部點並檢查距邊淨距，凹多邊形不放出屋外；
        /// 每類有每 tile 上限（Max*PerTile），全部進合併分桶。
        /// </summary>
        static void BuildRoofDetail(TileFeature f, List<Vector2> clean, Vector2 centroid,
            float height, int ringIndex,
            System.Func<string, Color, bool, float, Bucket> getBucket, TileBudget budget)
        {
            float area = Mathf.Abs(MeshBuilder.SignedArea(clean));
            if (area < 60f) return;
            int h = Hash(f.Id, 7000 + ringIndex * 131);
            MeshBuilder trim = getBucket("roof_trim", SimPalette.RoofTrim, false, 0.15f).Builder;

            // 女兒牆：沿每條邊的矮牆（邊數過多的大型佔地略過，守頂點成本）
            if (area >= 70f && height >= 5.5f && clean.Count <= 20
                && budget.Parapets < budget.Caps.Parapets && h % 100 < 75)
            {
                for (int i = 0; i < clean.Count; i++)
                {
                    Vector2 p0 = clean[i], p1 = clean[(i + 1) % clean.Count];
                    Vector2 edge = p1 - p0;
                    float len = edge.magnitude;
                    if (len < 1.2f) continue;
                    Vector2 dir = edge / len;
                    Vector2 mid = (p0 + p1) * 0.5f;
                    float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                    // AddBox 本地 x 為 dir 的垂直向、z 沿 dir：厚度放 x、長度放 z
                    trim.AddBox(new Vector3(mid.x, height + 0.27f, mid.y),
                        new Vector3(0.28f, 0.55f, len + 0.28f), yaw);
                }
                budget.Parapets++;
            }

            Vector2 interior;
            if (!InteriorPoint(clean, centroid, out interior)) return;

            // 最長邊方向：水塔/加蓋沿此軸錯開，避免互相重疊
            Vector2 longDir = Vector2.right;
            float longLen = 0f;
            for (int i = 0; i < clean.Count; i++)
            {
                Vector2 edge = clean[(i + 1) % clean.Count] - clean[i];
                if (edge.magnitude > longLen) { longLen = edge.magnitude; longDir = edge.normalized; }
            }
            float roofYaw = Mathf.Atan2(longDir.x, longDir.y) * Mathf.Rad2Deg;
            float spread = Mathf.Min(3.2f, Mathf.Sqrt(area) * 0.14f);

            // 水塔：偏向一側，筒身+錐蓋+基座
            if (area >= 110f && budget.Tanks < budget.Caps.Tanks && (h >> 4) % 100 < 42)
            {
                Vector2 at = interior - longDir * spread;
                if (!InsideWithClearance(clean, at, 1.6f)) at = interior;
                float clear = MinEdgeDistance(clean, at);
                if (clear >= 1.5f)
                {
                    float radius = Mathf.Clamp(clear * 0.45f, 0.75f, 1.25f);
                    trim.AddBox(new Vector3(at.x, height + 0.25f, at.y),
                        new Vector3(radius * 1.5f, 0.5f, radius * 1.5f), roofYaw);
                    MeshBuilder tank = getBucket("water_tank", SimPalette.WaterTank,
                        true, 0.65f).Builder;
                    tank.AddCylinder(new Vector3(at.x, height + 0.5f, at.y), radius, 1.5f, 10);
                    tank.AddCanopy(new Vector3(at.x, height + 2.15f, at.y),
                        radius * 1.08f, 0.38f, 10);
                    budget.Tanks++;
                }
            }

            // 鐵皮加蓋：偏向另一側，尺寸受距邊淨距保守限制
            bool shedPlaced = false;
            if (area >= 170f && budget.Sheds < budget.Caps.Sheds && (h >> 8) % 100 < 38)
            {
                Vector2 at = interior + longDir * spread;
                if (!InsideWithClearance(clean, at, 2.4f)) at = interior;
                float clear = MinEdgeDistance(clean, at);
                if (clear >= 2.4f)
                {
                    float w = Mathf.Clamp(clear * 1.1f, 2.6f, 5.2f);
                    float len = Mathf.Min(Mathf.Clamp(w * 1.35f, 3f, 7f), clear * 1.7f);
                    int variant = (h >> 12) % 3;
                    MeshBuilder shed = getBucket("sheet_metal_" + variant,
                        SimPalette.SheetMetalRoof(variant), true, 0.35f).Builder;
                    shed.AddBox(new Vector3(at.x, height + 1.15f, at.y),
                        new Vector3(w, 2.3f, len), roofYaw);
                    shed.AddBox(new Vector3(at.x, height + 2.37f, at.y),
                        new Vector3(w + 0.35f, 0.14f, len + 0.35f), roofYaw);
                    // 門（深色，朝最長邊垂直向外側）
                    Vector2 doorOff = new Vector2(longDir.y, -longDir.x) * (w * 0.5f + 0.03f);
                    getBucket("roof_door", new Color(0.22f, 0.22f, 0.24f), false, 0.15f).Builder
                        .AddBox(new Vector3(at.x + doorOff.x, height + 0.95f, at.y + doorOff.y),
                            new Vector3(0.06f, 1.9f, 0.9f), roofYaw);
                    budget.Sheds++;
                    shedPlaced = true;
                }
            }

            // 樓梯間小屋：無鐵皮加蓋的中型屋頂補一座（與水塔錯軸）
            if (!shedPlaced && area >= 90f && budget.Stairwells < budget.Caps.Stairwells
                && (h >> 16) % 100 < 35)
            {
                Vector2 perp = new Vector2(longDir.y, -longDir.x);
                Vector2 at = interior + perp * Mathf.Min(2.4f, spread);
                if (!InsideWithClearance(clean, at, 1.8f)) at = interior;
                if (MinEdgeDistance(clean, at) >= 1.7f)
                {
                    trim.AddBox(new Vector3(at.x, height + 1.25f, at.y),
                        new Vector3(2.4f, 2.5f, 3.0f), roofYaw);
                    trim.AddBox(new Vector3(at.x, height + 2.57f, at.y),
                        new Vector3(2.7f, 0.14f, 3.3f), roofYaw);
                    budget.Stairwells++;
                }
            }
        }

        static bool InsideWithClearance(List<Vector2> poly, Vector2 p, float clearance)
        {
            return PointInPolygon(poly, p) && MinEdgeDistance(poly, p) >= clearance;
        }

        /// <summary>找多邊形內部點：重心優先，否則朝頂點內縮試探（有界次數）。</summary>
        static bool InteriorPoint(List<Vector2> poly, Vector2 centroid, out Vector2 result)
        {
            result = centroid;
            if (PointInPolygon(poly, centroid)) return true;
            int tries = Mathf.Min(poly.Count, 16);
            for (int i = 0; i < tries; i++)
            {
                Vector2 candidate = Vector2.Lerp(centroid, poly[i], 0.55f);
                if (PointInPolygon(poly, candidate)) { result = candidate; return true; }
            }
            return false;
        }

        static bool PointInPolygon(List<Vector2> poly, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if ((a.y > p.y) != (b.y > p.y)
                    && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        static float MinEdgeDistance(List<Vector2> poly, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Count];
                Vector2 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                float t = lenSq > 1e-9f
                    ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq) : 0f;
                float d = (p - (a + ab * t)).magnitude;
                if (d < best) best = d;
            }
            return best;
        }

        static void BuildLanduse(TileFeature f,
            System.Func<string, Color, bool, float, Bucket> getBucket)
        {
            string use = f.Tag("landuse") ?? "";
            Color color;
            string key;
            switch (use)
            {
                case "commercial": case "retail": color = SimPalette.LandCommercial; key = "land_com"; break;
                case "industrial": case "railway": color = SimPalette.LandIndustrial; key = "land_ind"; break;
                case "farmland": case "farmyard": case "meadow": color = SimPalette.LandFarm; key = "land_farm"; break;
                case "forest": case "grass": case "recreation_ground":
                    color = SimPalette.GreenDark; key = "green_dark"; break;
                default: color = SimPalette.LandResidential; key = "land_res"; break;
            }
            foreach (List<Vector2> ring in f.PolygonRings())
                getBucket(key, color, false, 0.15f).Builder.AddFlatPolygon(ring, 0.01f);
        }

        static void BuildRailway(TileFeature f,
            System.Func<string, Color, bool, float, Bucket> getBucket,
            BuiltTile built, TileBudget budget)
        {
            if (f.Points == null || f.Points.Count < 2) return;
            // 軌道無高程資料：列車貼地行駛；OSM tunnel/bridge/layer 標籤用來呈現
            // 隧道環框與高架橋墩氛圍（近似，非真實高程，誠實標註）。
            bool tunnel = f.Tag("tunnel") == "yes";
            bool viaduct = !tunnel && (f.Tag("bridge") != null
                || (f.Tag("layer") != null && f.Tag("layer").StartsWith("1")));
            getBucket(tunnel ? "tunnel_floor" : "ballast",
                tunnel ? new Color(0.16f, 0.16f, 0.18f) : SimPalette.RailBallast,
                false, 0.15f).Builder.AddRibbon(f.Points, tunnel ? 7.5f : 4.6f, 0.06f);
            MeshBuilder steel = getBucket("rail_steel", SimPalette.RailSteel, false, 0.7f).Builder;
            steel.AddRibbon(OffsetPolyline(f.Points, 0.72f), 0.14f, 0.12f);
            steel.AddRibbon(OffsetPolyline(f.Points, -0.72f), 0.14f, 0.12f);
            if (!tunnel && !viaduct) return;
            // 沿線每組環框/橋墩間距依品質級（v53，High 36m 全量）
            MeshBuilder frame = getBucket(tunnel ? "tunnel_frame" : "viaduct",
                tunnel ? new Color(0.30f, 0.31f, 0.34f) : new Color(0.62f, 0.62f, 0.60f),
                tunnel, 0.15f).Builder;
            float acc = 0f, nextAt = 0f;
            for (int i = 0; i < f.Points.Count - 1; i++)
            {
                Vector2 a = f.Points[i], b = f.Points[i + 1];
                float len = (b - a).magnitude;
                if (len < 0.01f) continue;
                Vector2 dir = (b - a) / len;
                while (nextAt <= acc + len)
                {
                    Vector2 at = a + dir * Mathf.Max(0f, nextAt - acc);
                    Vector2 perp = new Vector2(dir.y, -dir.x);
                    float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                    if (tunnel)
                    {
                        // 隧道環框：兩側牆柱+頂樑（開放式，追車視角可穿）
                        foreach (float side in new[] { -3.6f, 3.6f })
                        {
                            Vector2 w = at + perp * side;
                            frame.AddBox(new Vector3(w.x, 2.6f, w.y),
                                new Vector3(0.45f, 5.2f, 0.45f), yaw);
                        }
                        frame.AddBox(new Vector3(at.x, 5.35f, at.y),
                            new Vector3(7.7f, 0.5f, 0.45f), yaw);
                        built.TunnelRibs++;
                    }
                    else
                    {
                        // 高架橋墩：中央單柱+帽樑（軌道貼地近似，墩柱示意高架段）
                        frame.AddBox(new Vector3(at.x, 1.4f, at.y),
                            new Vector3(1.1f, 2.8f, 1.1f), yaw);
                        frame.AddBox(new Vector3(at.x, 2.95f, at.y),
                            new Vector3(5.2f, 0.35f, 1.0f), yaw);
                    }
                    nextAt += budget.RailFrameSpacing;
                }
                acc += len;
            }
        }

        /// <summary>
        /// v69 折線兩端各退縮 trim 公尺（分隔島路口淨空用）。
        /// 總長不足退縮兩倍加最小島長 8m 時回傳 null 不畫，
        /// 規則與 RoadSectionLogic.MedianTrim 一致。
        /// </summary>
        static List<Vector2> TrimPolyline(List<Vector2> points, float trim)
        {
            float total = 0f;
            for (int i = 0; i < points.Count - 1; i++)
                total += (points[i + 1] - points[i]).magnitude;
            float t;
            if (!RoadSectionLogic.MedianTrim(total, out t)) return null;
            var result = new List<Vector2>();
            float acc = 0f;
            for (int i = 0; i < points.Count - 1; i++)
            {
                Vector2 a = points[i], b = points[i + 1];
                float len = (b - a).magnitude;
                if (len < 0.01f) continue;
                float s0 = Mathf.Max(trim - acc, 0f);
                float s1 = Mathf.Min(total - trim - acc, len);
                if (s1 > s0)
                {
                    Vector2 dir = (b - a) / len;
                    if (result.Count == 0) result.Add(a + dir * s0);
                    result.Add(a + dir * s1);
                }
                acc += len;
            }
            return result.Count >= 2 ? result : null;
        }

        static List<Vector2> OffsetPolyline(List<Vector2> points, float offset)
        {
            var result = new List<Vector2>(points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                Vector2 dir;
                if (i == 0) dir = points[1] - points[0];
                else if (i == points.Count - 1) dir = points[i] - points[i - 1];
                else dir = points[i + 1] - points[i - 1];
                if (dir.sqrMagnitude < 1e-6f) dir = Vector2.up;
                dir.Normalize();
                result.Add(points[i] + new Vector2(dir.y, -dir.x) * offset);
            }
            return result;
        }

        static void BuildTransitNode(TileFeature f,
            System.Func<string, Color, bool, float, Bucket> getBucket)
        {
            if (!f.Point.HasValue) return;
            Vector2 p = f.Point.Value;
            MeshBuilder b = getBucket("transit_pole", new Color(0.25f, 0.45f, 0.35f), false, 0.15f).Builder;
            b.AddCylinder(new Vector3(p.x, 0f, p.y), 0.05f, 2.6f, 6);
            b.AddBox(new Vector3(p.x, 2.5f, p.y), new Vector3(0.55f, 0.7f, 0.06f));
        }
    }
}
