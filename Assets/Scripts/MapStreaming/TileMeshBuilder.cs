using System.Collections.Generic;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.MapStreaming
{
    /// <summary>
    /// 把一個分塊的要素合併成少量 mesh（依材質分桶）：
    /// 道路 ribbon（含中心虛線）、建築擠出（牆面依色分桶+屋頂）、綠地/水體/土地利用
    /// 平面多邊形、軌道（道碴+雙鋼軌）、水道/海岸線、站牌節點小柱。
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
            public int SkippedBuildings;
            public int SignCount;
            public int TunnelRibs;
        }

        sealed class Bucket
        {
            public MeshBuilder Builder = new MeshBuilder();
            public Material Material;
            public bool CastShadow;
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
                    b = new Bucket { Material = key.StartsWith("facade_") ? SimMaterials.GetFacade(color) : SimMaterials.Get(color, false, smoothness), CastShadow = shadow };
                    buckets[key] = b;
                }
                return b;
            }

            // 先收集道路供建築淨空檢測
            var roads = new List<KeyValuePair<List<Vector2>, float>>();
            foreach (TileFeature f in data.Features)
            {
                if (f.Category == "road" && f.Points != null && f.Points.Count >= 2)
                    roads.Add(new KeyValuePair<List<Vector2>, float>(
                        f.Points, Mathf.Clamp(f.WidthM, 1.5f, 45f) * 0.5f));
            }

            foreach (TileFeature f in data.Features)
            {
                switch (f.Category)
                {
                    case "road": BuildRoad(f, GetBucket); break;
                    case "building": BuildBuilding(f, roads, GetBucket, built); break;
                    case "green":
                        foreach (List<Vector2> ring in f.PolygonRings())
                            GetBucket("green", SimPalette.Green, false, 0.15f).Builder.AddFlatPolygon(ring, 0.02f);
                        break;
                    case "water":
                        foreach (List<Vector2> ring in f.PolygonRings())
                            GetBucket("water", SimPalette.Water, false, 0.6f).Builder.AddFlatPolygon(ring, 0.03f);
                        break;
                    case "landuse": BuildLanduse(f, GetBucket); break;
                    case "railway": BuildRailway(f, GetBucket, built); break;
                    case "waterway":
                        if (f.Points != null)
                            GetBucket("water", SimPalette.Water, false, 0.6f).Builder.AddRibbon(f.Points, 3f, 0.025f);
                        break;
                    case "coastline":
                        if (f.Points != null)
                            GetBucket("water", SimPalette.Water, false, 0.6f).Builder.AddRibbon(f.Points, 8f, 0.015f);
                        break;
                    case "transit_node": BuildTransitNode(f, GetBucket); break;
                }
            }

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
            return built;
        }

        static void BuildRoad(TileFeature f,
            System.Func<string, Color, bool, float, Bucket> getBucket)
        {
            if (f.Points == null || f.Points.Count < 2) return;
            string highway = f.Tag("highway") ?? "";
            float width = Mathf.Clamp(f.WidthM > 0 ? f.WidthM : 6f, 1.2f, 45f);
            bool isPath = highway == "footway" || highway == "path" || highway == "cycleway"
                          || highway == "pedestrian" || highway == "steps" || highway == "track";
            bool isMajor = highway == "primary" || highway == "trunk" || highway == "motorway"
                           || highway == "secondary" || highway.EndsWith("_link");
            if (highway == "proposed" || highway == "construction") return; // 未通車不畫
            Color color = isPath ? SimPalette.RoadPath
                        : isMajor ? SimPalette.RoadMajor : SimPalette.RoadMinor;
            float y = isPath ? 0.04f : isMajor ? 0.07f : 0.055f;
            string key = isPath ? "path" : isMajor ? "road_major" : "road_minor";
            getBucket(key, color, false, 0.15f).Builder.AddRibbon(f.Points, width, y);

            // 車道中心虛線（寬路才畫，守成本）
            if (!isPath && width >= 7f)
            {
                MeshBuilder marking = getBucket("marking", SimPalette.RoadMarking, false, 0.15f).Builder;
                float dash = 3f, gap = 6f, acc = 0f;
                for (int i = 0; i < f.Points.Count - 1; i++)
                {
                    Vector2 a = f.Points[i], b = f.Points[i + 1];
                    float segLen = (b - a).magnitude;
                    if (segLen < 0.01f) continue;
                    Vector2 dir = (b - a) / segLen;
                    // 以整數週期計算虛線區間，避免浮點 cycle 逼近 dash 時
                    // drawLen 趨近 0 造成近無限迴圈與記憶體爆增（實測 RSS 衝 4GB）。
                    float period = dash + gap;
                    int kStart = Mathf.FloorToInt(acc / period);
                    int kEnd = Mathf.FloorToInt((acc + segLen) / period);
                    for (int k = kStart; k <= kEnd; k++)
                    {
                        float dashStart = k * period - acc;
                        float dashEnd = dashStart + dash;
                        float s = Mathf.Max(dashStart, 0f);
                        float e = Mathf.Min(dashEnd, segLen);
                        if (e - s < 0.05f) continue;
                        Vector2 mid = a + dir * ((s + e) * 0.5f);
                        marking.AddFlatQuad(new Vector3(mid.x, 0f, mid.y),
                            new Vector3(dir.x, 0f, dir.y), 0.15f, e - s, y + 0.02f);
                    }
                    acc += segLen;
                }
            }
        }

        static void BuildBuilding(TileFeature f,
            List<KeyValuePair<List<Vector2>, float>> roads,
            System.Func<string, Color, bool, float, Bucket> getBucket, BuiltTile built)
        {
            float height = BuildingGenerator.ResolveHeight(f);
            Color wall = SimPalette.BuildingWall(f.Id);
            string wallKey = "facade_" + ColorUtility.ToHtmlStringRGB(wall);
            MeshBuilder walls = getBucket(wallKey, wall, true, 0.15f).Builder;
            MeshBuilder roofs = getBucket("roof", SimPalette.Roof, false, 0.15f).Builder;
            foreach (List<Vector2> ring in f.PolygonRings())
            {
                List<Vector2> clean = MeshBuilder.CleanPolygon(ring);
                if (clean.Count < 3) continue;
                Vector2 centroid = MeshBuilder.Centroid(clean);
                if (BuildingGenerator.IntrudesRoad(centroid, roads))
                {
                    built.SkippedBuildings++;
                    continue;
                }
                walls.AddExtrudedPolygon(clean, height, roofs, 0f); // 貼地
                built.BuildingBounds.Add(BuildingGenerator.FootprintBounds(clean, height));
            }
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
            System.Func<string, Color, bool, float, Bucket> getBucket, BuiltTile built)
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
            // 沿線每約 36m 一組環框/橋墩（整數步進，避免浮點迴圈問題）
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
                    nextAt += 36f;
                }
                acc += len;
            }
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
