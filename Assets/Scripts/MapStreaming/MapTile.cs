using System.Collections.Generic;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.MapStreaming
{
    /// <summary>500m 分塊座標，串流載入/釋放單位。檔名 tile_{x}_{z}.json（x/z 可為負）。</summary>
    public struct TileCoord : System.IEquatable<TileCoord>
    {
        public int X;
        public int Z;
        public const float Size = 500f;

        public TileCoord(int x, int z) { X = x; Z = z; }

        public static TileCoord FromWorld(Vector3 w)
        {
            return new TileCoord(Mathf.FloorToInt(w.x / Size), Mathf.FloorToInt(w.z / Size));
        }

        public string FileName { get { return "tile_" + X + "_" + Z + ".json"; } }
        public Vector3 Center { get { return new Vector3((X + 0.5f) * Size, 0f, (Z + 0.5f) * Size); } }

        public bool Equals(TileCoord other) { return X == other.X && Z == other.Z; }
        public override bool Equals(object obj) { return obj is TileCoord && Equals((TileCoord)obj); }
        public override int GetHashCode() { return X * 1000003 ^ Z; }
        public override string ToString() { return "tile_" + X + "_" + Z; }
    }

    /// <summary>
    /// 單一地圖要素，對應 tile JSON features[] 實際欄位（2026-12-13 抽查實檔）：
    /// id / category / tags / points[[x,z]] 或 rings[[[x,z]]] 或 point[x,z] / closed /
    /// road: width_m, width_source；building: height_m（可 null）, height_source, levels, suggested_height_m。
    /// </summary>
    public sealed class TileFeature
    {
        public string Id;
        public string Category;
        public Dictionary<string, string> Tags = new Dictionary<string, string>();
        public List<Vector2> Points;                 // points（線或單環多邊形）
        public List<List<Vector2>> Rings;            // rings（relation 多環，outer rings）
        public Vector2? Point;                       // point（transit_node）
        public bool Closed;
        public float WidthM;                         // road
        public float? HeightM;                       // building（null = 未知）
        public float? Levels;                        // building:levels（null = 未知）
        public float SuggestedHeightM = 9f;          // building 估計暫代值
        public string HeightSource;
        public float ClearDx;   // v65 道路淨空預計算位移（tools/apply_road_clearance.py）
        public float ClearDz;
        public bool ClearSkip;  // 推不開且縮不開才略過（原則上保留建築）
        public float ClearScale = 1f;  // 大型佔地縮回路緣內比例

        public string Tag(string key)
        {
            string v;
            return Tags.TryGetValue(key, out v) ? v : null;
        }

        List<List<Vector2>> stitchedRings;

        /// <summary>多邊形環清單：rings 優先，否則 points 視為單環。
        /// v38 根因修復：relation 的 rings 是未拼接的 outer member way
        /// 分段（愛河 12 段、landuse 多數未閉合），直接當閉合多邊形填滿
        /// 會把分段兩端連線包住的陸地整片填色（西側亮藍水面）。
        /// 先依端點拼接成閉合環，只回傳成功閉合者；拼不起來（抓取範圍
        /// 外缺段）寧可不填，也不溢出。</summary>
        public List<List<Vector2>> PolygonRings()
        {
            if (Rings != null && Rings.Count > 0)
            {
                if (stitchedRings == null) stitchedRings = StitchRings(Rings);
                return stitchedRings;
            }
            var list = new List<List<Vector2>>();
            if (Points != null && Points.Count >= 3) list.Add(Points);
            return list;
        }

        static bool EndsMeet(Vector2 a, Vector2 b)
        {
            return Mathf.Abs(a.x - b.x) < 1f && Mathf.Abs(a.y - b.y) < 1f;
        }

        static List<List<Vector2>> StitchRings(List<List<Vector2>> segments)
        {
            var pool = new List<List<Vector2>>();
            foreach (List<Vector2> seg in segments)
                if (seg != null && seg.Count >= 2) pool.Add(seg);
            var result = new List<List<Vector2>>();
            while (pool.Count > 0)
            {
                var cur = new List<Vector2>(pool[0]);
                pool.RemoveAt(0);
                bool changed = true;
                while (changed && !EndsMeet(cur[0], cur[cur.Count - 1]))
                {
                    changed = false;
                    for (int i = 0; i < pool.Count; i++)
                    {
                        List<Vector2> seg = pool[i];
                        if (EndsMeet(cur[cur.Count - 1], seg[0]))
                            cur.AddRange(seg.GetRange(1, seg.Count - 1));
                        else if (EndsMeet(cur[cur.Count - 1], seg[seg.Count - 1]))
                            for (int k = seg.Count - 2; k >= 0; k--) cur.Add(seg[k]);
                        else if (EndsMeet(cur[0], seg[seg.Count - 1]))
                            cur.InsertRange(0, seg.GetRange(0, seg.Count - 1));
                        else if (EndsMeet(cur[0], seg[0]))
                        {
                            var rev = new List<Vector2>();
                            for (int k = seg.Count - 1; k >= 1; k--) rev.Add(seg[k]);
                            cur.InsertRange(0, rev);
                        }
                        else continue;
                        pool.RemoveAt(i);
                        changed = true;
                        break;
                    }
                }
                if (cur.Count >= 4 && EndsMeet(cur[0], cur[cur.Count - 1]))
                    result.Add(cur);
            }
            return result;
        }
    }

    public sealed class MapTileData
    {
        public TileCoord Coord;
        public List<TileFeature> Features = new List<TileFeature>();
    }

    /// <summary>manifest.json 解析結果：可用分塊集合與授權標註。</summary>
    public sealed class MapManifest
    {
        public HashSet<TileCoord> Tiles = new HashSet<TileCoord>();
        public string Attribution = "© OpenStreetMap contributors";
        public int TileSizeM = 500;
        public int TotalFeatures;
    }

    public static class MapDataParser
    {
        public static MapManifest ParseManifest(string json)
        {
            var manifest = new MapManifest();
            JsonValue root = JsonMini.Parse(json);
            if (root == null) return manifest;
            manifest.TileSizeM = (int)root.GetNumber("tile_size_m", 500);
            manifest.TotalFeatures = (int)root.GetNumber("total_feature_count", 0);
            JsonValue meta = root.Get("metadata");
            if (meta != null)
            {
                string attr = meta.GetString("attribution");
                if (!string.IsNullOrEmpty(attr)) manifest.Attribution = attr;
            }
            List<JsonValue> tiles = root.GetArray("tiles");
            if (tiles != null)
            {
                foreach (JsonValue t in tiles)
                {
                    int x = (int)t.GetNumber("x");
                    int z = (int)t.GetNumber("z");
                    manifest.Tiles.Add(new TileCoord(x, z));
                }
            }
            return manifest;
        }

        public static MapTileData ParseTile(string json)
        {
            JsonValue root = JsonMini.Parse(json);
            if (root == null) return null;
            var data = new MapTileData();
            JsonValue tile = root.Get("tile");
            if (tile != null)
                data.Coord = new TileCoord((int)tile.GetNumber("x"), (int)tile.GetNumber("z"));
            List<JsonValue> features = root.GetArray("features");
            if (features == null) return data;
            foreach (JsonValue f in features)
            {
                var feat = new TileFeature
                {
                    Id = f.GetString("id"),
                    Category = f.GetString("category"),
                    Tags = f.GetStringMap("tags"),
                    Closed = f.GetBool("closed"),
                    WidthM = (float)f.GetNumber("width_m", 0),
                    SuggestedHeightM = (float)f.GetNumber("suggested_height_m", 9),
                    HeightSource = f.GetString("height_source"),
                    ClearDx = (float)f.GetNumber("clear_dx", 0),
                    ClearDz = (float)f.GetNumber("clear_dz", 0),
                    ClearSkip = f.GetNumber("clear_skip", 0) > 0,
                    ClearScale = (float)f.GetNumber("clear_scale", 1),
                };
                if (f.HasNumber("height_m")) feat.HeightM = (float)f.GetNumber("height_m");
                if (f.HasNumber("levels")) feat.Levels = (float)f.GetNumber("levels");
                feat.Points = ParsePointList(f.GetArray("points"));
                List<JsonValue> rings = f.GetArray("rings");
                if (rings != null)
                {
                    feat.Rings = new List<List<Vector2>>();
                    foreach (JsonValue ring in rings)
                    {
                        if (ring.Type == JsonValue.Kind.Array)
                        {
                            List<Vector2> pts = ParsePointList(ring.Items);
                            if (pts != null && pts.Count >= 2) feat.Rings.Add(pts);
                        }
                    }
                }
                List<JsonValue> point = f.GetArray("point");
                if (point != null && point.Count >= 2)
                    feat.Point = new Vector2((float)point[0].Number, (float)point[1].Number);
                if (feat.Category != null) data.Features.Add(feat);
            }
            return data;
        }

        /// <summary>[[x,z],...] → List&lt;Vector2&gt;（Vector2.y 存世界 z）。</summary>
        public static List<Vector2> ParsePointList(List<JsonValue> arr)
        {
            if (arr == null) return null;
            var list = new List<Vector2>(arr.Count);
            foreach (JsonValue p in arr)
            {
                if (p.Type == JsonValue.Kind.Array && p.Items != null && p.Items.Count >= 2)
                    list.Add(new Vector2((float)p.Items[0].Number, (float)p.Items[1].Number));
            }
            return list.Count > 0 ? list : null;
        }
    }
}
