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

        public string Tag(string key)
        {
            string v;
            return Tags.TryGetValue(key, out v) ? v : null;
        }

        /// <summary>多邊形環清單：rings 優先，否則 points 視為單環。</summary>
        public List<List<Vector2>> PolygonRings()
        {
            if (Rings != null && Rings.Count > 0) return Rings;
            var list = new List<List<Vector2>>();
            if (Points != null && Points.Count >= 3) list.Add(Points);
            return list;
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
