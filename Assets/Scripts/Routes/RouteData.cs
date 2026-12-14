using System.Collections.Generic;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.Routes
{
    public enum TransportMode { Bus, Metro, LightRail, Train, Car }

    /// <summary>
    /// 站點。對應 route JSON stops[] 實際欄位（2026-12-13 抽查實檔）：
    /// seq / name / name_en / lat / lon / x / z / osm_node_id / osm_ref /
    /// coordinate_quality / tags；捷運另有 station_code（R3..RK1，依公開站序標註）。
    /// 83 去程 46 站、返程 45 站（含單邊站）；紅線雙向各 25 站。
    /// </summary>
    public sealed class StopInfo
    {
        public int Seq;
        public string Name;
        public string NameEn;
        public double Lat;
        public double Lon;
        public float X;
        public float Z;
        public string StationCode;   // 捷運站碼，公車為 null
        public string OsmRef;
        public float PathDistance;   // 投影到路線 path 的累計距離（公尺），載入後計算

        /// <summary>v12 紅線高程（查證：R3-R16 地下、R17-R23 高架、R24 地面、RK1 高架）。
        /// 地下 -12m / 高架 +12m 為近似高程，非實測軌面高程。</summary>
        public float ElevationY
        {
            get
            {
                if (string.IsNullOrEmpty(StationCode)) return 0f;
                if (StationCode == "RK1") return 12f;
                if (StationCode == "R24") return 0f;
                int n;
                string digits = StationCode.TrimStart('R').TrimEnd('A');
                if (!int.TryParse(digits, out n)) return 0f;
                return n <= 16 ? -12f : 12f;
            }
        }
        public Vector3 Position { get { return new Vector3(X, ElevationY, Z); } }
        public string DisplayName
        {
            get { return string.IsNullOrEmpty(StationCode) ? Name : StationCode + " " + Name; }
        }
    }

    /// <summary>單一方向：label/from/to/operator/stops/path_local_xz。</summary>
    public sealed class RouteDirection
    {
        public string Key;           // outbound / return / south_to_north / north_to_south
        public string Label;
        public string From;
        public string To;
        public string OperatorName;
        public List<StopInfo> Stops = new List<StopInfo>();
        public List<Vector2> Path = new List<Vector2>(); // xz 平面座標
        public float[] Cumulative;   // 與 Path 等長的累計距離
        public float PathLength;

        public void BuildPathIndex()
        {
            Cumulative = new float[Path.Count];
            float acc = 0f;
            for (int i = 0; i < Path.Count; i++)
            {
                if (i > 0) acc += (Path[i] - Path[i - 1]).magnitude;
                Cumulative[i] = acc;
            }
            PathLength = acc;
            foreach (StopInfo stop in Stops)
                stop.PathDistance = ClosestPathDistance(new Vector2(stop.X, stop.Z));
        }

        /// <summary>path 上距 s 公尺處的位置與行進方向（捷運沿軌行駛用）。</summary>
        public void PointAtDistance(float s, out Vector3 pos, out Vector3 forward)
        {
            pos = Vector3.zero;
            forward = Vector3.forward;
            if (Path.Count < 2) return;
            s = Mathf.Clamp(s, 0f, PathLength);
            int lo = 0, hi = Cumulative.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (Cumulative[mid] < s) lo = mid + 1;
                else hi = mid;
            }
            int i = Mathf.Max(1, lo);
            float segStart = Cumulative[i - 1];
            float segLen = Mathf.Max(0.001f, Cumulative[i] - segStart);
            float t = Mathf.Clamp01((s - segStart) / segLen);
            Vector2 p = Vector2.Lerp(Path[i - 1], Path[i], t);
            Vector2 d = (Path[i] - Path[i - 1]).normalized;
            pos = new Vector3(p.x, ElevationAt(s), p.y);
            forward = new Vector3(d.x, 0f, d.y);
        }

        /// <summary>沿線高程：站間中段平滑過渡（地下↔高架爬坡近似）。</summary>
        public float ElevationAt(float s)
        {
            if (Stops.Count == 0) return 0f;
            if (s <= Stops[0].PathDistance) return Stops[0].ElevationY;
            for (int i = 1; i < Stops.Count; i++)
            {
                if (s <= Stops[i].PathDistance)
                {
                    float a = Stops[i - 1].PathDistance, b = Stops[i].PathDistance;
                    float t = b > a ? (s - a) / (b - a) : 0f;
                    t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.3f) / 0.4f));
                    return Mathf.Lerp(Stops[i - 1].ElevationY, Stops[i].ElevationY, t);
                }
            }
            return Stops[Stops.Count - 1].ElevationY;
        }

        /// <summary>世界點投影到 path 的累計距離（取最近線段）。</summary>
        public float ClosestPathDistance(Vector2 point)
        {
            float bestDist = float.MaxValue;
            float bestS = 0f;
            for (int i = 0; i < Path.Count - 1; i++)
            {
                Vector2 a = Path[i], b = Path[i + 1];
                Vector2 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                float t = lenSq > 1e-9f ? Mathf.Clamp01(Vector2.Dot(point - a, ab) / lenSq) : 0f;
                float d = (point - (a + ab * t)).magnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    bestS = Cumulative[i] + Mathf.Sqrt(lenSq) * t;
                }
            }
            return bestS;
        }

        /// <summary>path 上離指定點最近的位置（公車出生點吸附到道路中心線用）。</summary>
        public Vector3 ClosestPointOnPath(Vector3 world, out Vector3 forward)
        {
            float s = ClosestPathDistance(new Vector2(world.x, world.z));
            Vector3 pos;
            PointAtDistance(s, out pos, out forward);
            return pos;
        }
    }

    /// <summary>路線定義：route_id / name / mode / metadata / directions{...}。</summary>
    public sealed class RouteDefinition
    {
        public string Id;
        public string Name;
        public TransportMode Mode;
        public string Attribution = "© OpenStreetMap contributors";
        public List<RouteDirection> Directions = new List<RouteDirection>();

        public RouteDirection GetDirection(string key)
        {
            foreach (RouteDirection d in Directions)
                if (d.Key == key) return d;
            return Directions.Count > 0 ? Directions[0] : null;
        }
    }

    public static class RouteParser
    {
        public static RouteDefinition Parse(string json)
        {
            JsonValue root = JsonMini.Parse(json);
            if (root == null) return null;
            var route = new RouteDefinition
            {
                Id = root.GetString("route_id"),
                Name = root.GetString("name"),
                Mode = root.GetString("mode") == "mrt" ? TransportMode.Metro : TransportMode.Bus,
            };
            JsonValue meta = root.Get("metadata");
            if (meta != null)
            {
                string attr = meta.GetString("attribution");
                if (!string.IsNullOrEmpty(attr)) route.Attribution = attr;
            }
            JsonValue directions = root.Get("directions");
            if (directions != null && directions.Type == JsonValue.Kind.Object
                && directions.Fields != null)
            {
                // 固定順序輸出，選單顯示穩定（dictionary 本身無序）
                string[] order = { "outbound", "return", "south_to_north", "north_to_south" };
                foreach (string key in order)
                {
                    JsonValue dirJson = directions.Get(key);
                    if (dirJson != null) route.Directions.Add(ParseDirection(key, dirJson));
                }
                foreach (KeyValuePair<string, JsonValue> kv in directions.Fields)
                {
                    bool known = false;
                    foreach (string key in order) if (key == kv.Key) known = true;
                    if (!known) route.Directions.Add(ParseDirection(kv.Key, kv.Value));
                }
            }
            foreach (RouteDirection d in route.Directions) d.BuildPathIndex();
            return route;
        }

        static RouteDirection ParseDirection(string key, JsonValue dir)
        {
            var direction = new RouteDirection
            {
                Key = key,
                Label = dir.GetString("label"),
                From = dir.GetString("from"),
                To = dir.GetString("to"),
                OperatorName = dir.GetString("operator"),
            };
            List<JsonValue> stops = dir.GetArray("stops");
            if (stops != null)
            {
                foreach (JsonValue s in stops)
                {
                    direction.Stops.Add(new StopInfo
                    {
                        Seq = (int)s.GetNumber("seq"),
                        Name = s.GetString("name"),
                        NameEn = s.GetString("name_en"),
                        Lat = s.GetNumber("lat"),
                        Lon = s.GetNumber("lon"),
                        X = (float)s.GetNumber("x"),
                        Z = (float)s.GetNumber("z"),
                        StationCode = s.GetString("station_code"),
                        OsmRef = s.GetString("osm_ref"),
                    });
                }
            }
            direction.Stops.Sort((a, b) => a.Seq.CompareTo(b.Seq));
            List<JsonValue> path = dir.GetArray("path_local_xz");
            if (path != null)
            {
                foreach (JsonValue p in path)
                {
                    if (p.Type == JsonValue.Kind.Array && p.Items != null && p.Items.Count >= 2)
                        direction.Path.Add(new Vector2(
                            (float)p.Items[0].Number, (float)p.Items[1].Number));
                }
            }
            return direction;
        }
    }
}
