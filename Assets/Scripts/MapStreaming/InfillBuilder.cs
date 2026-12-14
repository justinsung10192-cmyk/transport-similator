using System.Collections.Generic;
using KaohsiungSim.Content;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.MapStreaming
{
    /// <summary>
    /// v35 程序補房（估計填充，非實測建築）：OSM 沿 83 建築稀疏（中位數
    /// 31.5 棟/tile、東段多站間臨路覆蓋 0%），沿道路臨街面生成台灣透天列/
    /// 公寓填充。規則：確定性雜湊（同 tile 每次載入一致）、避開道路淨空
    /// （候選矩形四角距任一道路中心線 >= 半寬+0.8m）、避開既有建築佔地、
    /// 綠地/水體/學校/公園/停車場等排除多邊形與鐵軌廊道；候選中心須落在
    /// 本 tile 內防跨 tile 重複；每 tile 硬上限（v51 tier 分級）守效能。
    /// 稀疏 tile（既有建築少，如 83 東段）保留率高、密集市中心保留率低，
    /// 避免市中心過度塞滿。立面用既有台灣立面變體+店面帶+招牌 fascia+
    /// 女兒牆/鐵皮加蓋近似。補房為估計量體，不得宣稱為真實建物。
    /// </summary>
    public static class InfillBuilder
    {
        // v51：上限單一來源 BuildingTemplateLibrary（tier 分級），
        // Build 時依 ContentRegistry.CurrentTier 取值。
        const float Cell = 60f; // 空間格網（m）

        sealed class Poly
        {
            public List<Vector2> Ring;
            public Bounds Box; // xz 用 x/z，y 忽略
        }

        sealed class Seg
        {
            public Vector2 A, B;
            public float HalfWidth;
            public Bounds Box;
        }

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

        static Bounds RingBounds(List<Vector2> ring, float pad)
        {
            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < ring.Count; i++)
            {
                minX = Mathf.Min(minX, ring[i].x); maxX = Mathf.Max(maxX, ring[i].x);
                minZ = Mathf.Min(minZ, ring[i].y); maxZ = Mathf.Max(maxZ, ring[i].y);
            }
            var b = new Bounds();
            b.SetMinMax(new Vector3(minX - pad, -1f, minZ - pad),
                        new Vector3(maxX + pad, 1f, maxZ + pad));
            return b;
        }

        static long CellKey(int cx, int cz)
        {
            return ((long)cx << 32) ^ (uint)cz;
        }

        static void AddToGrid<T>(Dictionary<long, List<T>> grid, Bounds box, T item)
        {
            int x0 = Mathf.FloorToInt(box.min.x / Cell);
            int x1 = Mathf.FloorToInt(box.max.x / Cell);
            int z0 = Mathf.FloorToInt(box.min.z / Cell);
            int z1 = Mathf.FloorToInt(box.max.z / Cell);
            if ((x1 - x0 + 1) * (z1 - z0 + 1) > 400) return; // 超大要素另行全域檢查
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    long key = CellKey(x, z);
                    List<T> list;
                    if (!grid.TryGetValue(key, out list))
                    {
                        list = new List<T>();
                        grid[key] = list;
                    }
                    list.Add(item);
                }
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

        static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            float t = lenSq > 1e-9f
                ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq) : 0f;
            return (p - (a + ab * t)).magnitude;
        }

        static bool IsExclusion(TileFeature f)
        {
            if (f.Category == "green" || f.Category == "water") return true;
            string amenity = f.Tag("amenity") ?? "";
            if (amenity == "school" || amenity == "hospital"
                || amenity == "parking" || amenity == "marketplace")
                return true;
            if (f.Category == "landuse")
            {
                string use = f.Tag("landuse") ?? "";
                if (use == "forest" || use == "grass" || use == "meadow"
                    || use == "farmland" || use == "farmyard"
                    || use == "recreation_ground" || use == "cemetery"
                    || use == "railway" || use == "military")
                    return true;
                string leisure = f.Tag("leisure") ?? "";
                if (leisure == "park" || leisure == "pitch"
                    || leisure == "playground" || leisure == "stadium")
                    return true;
            }
            return false;
        }

        static bool IsInfillRoad(string highway, float width)
        {
            if (width < 5f || width > 40f) return false;
            return highway == "primary" || highway == "secondary"
                || highway == "tertiary" || highway == "residential"
                || highway == "unclassified" || highway == "living_street";
        }

        public static int Build(MapTileData data,
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket,
            TileMeshBuilder.BuiltTile built)
        {
            // 收集既有建築/排除多邊形/道路段/鐵軌段並建格網
            var polys = new List<Poly>();
            var bigPolys = new List<Poly>(); // 超大（車站天棚等）全域檢查
            var segs = new List<Seg>();
            var roads = new List<TileFeature>();
            int existingBuildings = 0;
            foreach (TileFeature f in data.Features)
            {
                if (f.Category == "building")
                {
                    existingBuildings++;
                    foreach (List<Vector2> ring in f.PolygonRings())
                    {
                        List<Vector2> clean = MeshBuilder.CleanPolygon(ring);
                        if (clean.Count < 3) continue;
                        polys.Add(new Poly { Ring = clean, Box = RingBounds(clean, 1.5f) });
                    }
                }
                else if (IsExclusion(f))
                {
                    foreach (List<Vector2> ring in f.PolygonRings())
                    {
                        List<Vector2> clean = MeshBuilder.CleanPolygon(ring);
                        if (clean.Count < 3) continue;
                        polys.Add(new Poly { Ring = clean, Box = RingBounds(clean, 1f) });
                    }
                }
                else if (f.Category == "road" && f.Points != null && f.Points.Count >= 2)
                {
                    float width = Mathf.Clamp(f.WidthM > 0 ? f.WidthM : 6f, 1.2f, 45f);
                    string hw = f.Tag("highway") ?? "";
                    if (hw == "proposed" || hw == "construction") continue;
                    for (int i = 0; i < f.Points.Count - 1; i++)
                    {
                        var seg = new Seg
                        {
                            A = f.Points[i], B = f.Points[i + 1],
                            HalfWidth = width * 0.5f,
                        };
                        seg.Box = RingBounds(new List<Vector2> { seg.A, seg.B },
                            seg.HalfWidth + 16f);
                        segs.Add(seg);
                    }
                    if (IsInfillRoad(hw, width)) roads.Add(f);
                }
                else if (f.Category == "railway" && f.Points != null && f.Points.Count >= 2)
                {
                    if (f.Tag("tunnel") == "yes") continue; // 地下軌不擋地面補房
                    for (int i = 0; i < f.Points.Count - 1; i++)
                    {
                        var seg = new Seg
                        {
                            A = f.Points[i], B = f.Points[i + 1], HalfWidth = 5.5f,
                        };
                        seg.Box = RingBounds(new List<Vector2> { seg.A, seg.B }, 22f);
                        segs.Add(seg);
                    }
                }
            }
            if (roads.Count == 0) return 0;

            var polyGrid = new Dictionary<long, List<Poly>>();
            foreach (Poly p in polys)
            {
                int cells = (Mathf.FloorToInt(p.Box.max.x / Cell)
                             - Mathf.FloorToInt(p.Box.min.x / Cell) + 1)
                          * (Mathf.FloorToInt(p.Box.max.z / Cell)
                             - Mathf.FloorToInt(p.Box.min.z / Cell) + 1);
                if (cells > 400) bigPolys.Add(p);
                else AddToGrid(polyGrid, p.Box, p);
            }
            var segGrid = new Dictionary<long, List<Seg>>();
            foreach (Seg s in segs) AddToGrid(segGrid, s.Box, s);

            // 保留率：稀疏 tile 高、市中心密集低（83 東段優先補滿）
            float keepProb = existingBuildings < 60 ? 0.94f
                : existingBuildings < 120 ? 0.82f
                : existingBuildings < 220 ? 0.55f : 0.30f;

            // 道路排序：寬路/主要路優先，確保上限先給臨主要街面
            roads.Sort((a, b) =>
            {
                int wa = RoadRank(a), wb = RoadRank(b);
                if (wa != wb) return wa - wb;
                return string.CompareOrdinal(a.Id ?? "", b.Id ?? "");
            });

            int maxInfill = BuildingTemplateLibrary.InfillCapFor(
                ContentRegistry.CurrentTier);
            float tileMinX = data.Coord.X * TileCoord.Size;
            float tileMinZ = data.Coord.Z * TileCoord.Size;
            var placed = new List<Bounds>(); // 已補房 bbox 防互相重疊
            int count = 0;

            foreach (TileFeature road in roads)
            {
                if (count >= maxInfill) break;
                float width = Mathf.Clamp(road.WidthM > 0 ? road.WidthM : 6f, 5f, 40f);
                float half = width * 0.5f;
                string hw = road.Tag("highway") ?? "";
                bool major = hw == "primary" || hw == "secondary" || hw == "tertiary";
                float totalLen = 0f;
                for (int i = 0; i < road.Points.Count - 1; i++)
                    totalLen += (road.Points[i + 1] - road.Points[i]).magnitude;
                if (totalLen < 30f) continue;

                // 沿路步進：透天列面寬約 10-12m 一單位（約兩戶），整數步進
                int stepLen = major ? 12 : 11;
                int phase = 4 + Hash(road.Id, 71000) % stepLen;
                int step = 0;
                float acc = 0f;
                for (int i = 0; i < road.Points.Count - 1 && count < maxInfill; i++)
                {
                    Vector2 a = road.Points[i], b = road.Points[i + 1];
                    float segLen = (b - a).magnitude;
                    if (segLen < 0.01f) continue;
                    Vector2 dir = (b - a) / segLen;
                    Vector2 perp = new Vector2(dir.y, -dir.x);
                    while (phase + step * stepLen <= acc + segLen
                           && count < maxInfill)
                    {
                        float dist = phase + step * stepLen;
                        int s = step++;
                        if (dist < 9f || dist > totalLen - 9f) continue;
                        Vector2 at = a + dir * Mathf.Max(0f, dist - acc);
                        for (int sideI = 0; sideI < 2 && count < maxInfill; sideI++)
                        {
                            int side = sideI == 0 ? 1 : -1;
                            int h = Hash(road.Id, 72000 + s * 2 + sideI);
                            if (h % 1000 >= keepProb * 1000f) continue;
                            if (TryPlace(at, dir, perp, side, half, major, h,
                                    tileMinX, tileMinZ, polyGrid, bigPolys,
                                    segGrid, placed, getBucket, built))
                                count++;
                            // 第二排（稀疏區加深街廓，保留率打折）
                            if (count < maxInfill
                                && existingBuildings < 120
                                && (h >> 9) % 100 < 38)
                            {
                                int h2 = Hash(road.Id, 73000 + s * 2 + sideI);
                                if (TryPlace(at + perp * (side * 17f), dir, perp,
                                        side, half + 17f, major, h2,
                                        tileMinX, tileMinZ, polyGrid, bigPolys,
                                        segGrid, placed, getBucket, built))
                                    count++;
                            }
                        }
                    }
                    acc += segLen;
                }
            }
            return count;
        }

        static int RoadRank(TileFeature road)
        {
            switch (road.Tag("highway") ?? "")
            {
                case "primary": return 0;
                case "secondary": return 1;
                case "tertiary": return 2;
                case "residential": return 3;
                case "unclassified": return 4;
                default: return 5;
            }
        }

        static bool TryPlace(Vector2 at, Vector2 dir, Vector2 perp, int side,
            float frontOffset, bool major, int h,
            float tileMinX, float tileMinZ,
            Dictionary<long, List<Poly>> polyGrid, List<Poly> bigPolys,
            Dictionary<long, List<Seg>> segGrid, List<Bounds> placed,
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket,
            TileMeshBuilder.BuiltTile built)
        {
            bool apartment = (h >> 5) % 100 < (major ? 26 : 15);
            float frontW = apartment ? 15f + (h % 5) : 9.5f + (h % 3); // 沿街面寬
            float depth = apartment ? 12f + ((h >> 3) % 4) : 9.5f + ((h >> 3) % 4);
            // 前緣退縮：人行道/騎樓約 1.6m，中心 = 路緣+退縮+深度/2
            float centerOff = frontOffset + 1.6f + depth * 0.5f;
            Vector2 center = at + perp * (side * centerOff);
            // v36 特區抑制：補房不得進入車站天棚/雄中精做區
            float districtCap;
            if (TileMeshBuilder.InStationDistrict(center, out districtCap))
                return false;
            // 中心須在本 tile 內（防跨 tile 重複）
            if (center.x < tileMinX || center.x >= tileMinX + TileCoord.Size
                || center.y < tileMinZ || center.y >= tileMinZ + TileCoord.Size)
                return false;

            Vector2 d = dir, p = perp;
            var corners = new[]
            {
                center - d * (frontW * 0.5f) - p * (depth * 0.5f),
                center + d * (frontW * 0.5f) - p * (depth * 0.5f),
                center + d * (frontW * 0.5f) + p * (depth * 0.5f),
                center - d * (frontW * 0.5f) + p * (depth * 0.5f),
            };
            var ring = new List<Vector2>(corners);
            Bounds box = RingBounds(ring, 0.6f);
            foreach (Bounds other in placed)
                if (box.Intersects(other)) return false;

            // 既有建築/排除區：候選角點+中心落入，或對方頂點落入候選
            var testPts = new List<Vector2>(corners) { center };
            long key = CellKey(Mathf.FloorToInt(center.x / Cell),
                               Mathf.FloorToInt(center.y / Cell));
            List<Poly> nearPolys;
            var candidates = new List<Poly>(bigPolys);
            if (polyGrid.TryGetValue(key, out nearPolys)) candidates.AddRange(nearPolys);
            foreach (Poly poly in candidates)
            {
                if (!box.Intersects(poly.Box)) continue;
                foreach (Vector2 tp in testPts)
                    if (PointInPolygon(poly.Ring, tp)) return false;
                foreach (Vector2 vp in poly.Ring)
                    if (vp.x > box.min.x && vp.x < box.max.x
                        && vp.y > box.min.z && vp.y < box.max.z
                        && PointInPolygon(ring, vp)) return false;
            }

            // 道路/鐵軌淨空：四角+邊中點距任一段 >= 半寬+0.8
            List<Seg> nearSegs;
            if (segGrid.TryGetValue(key, out nearSegs))
            {
                var edgePts = new List<Vector2>(testPts);
                for (int i = 0; i < 4; i++)
                    edgePts.Add((corners[i] + corners[(i + 1) % 4]) * 0.5f);
                foreach (Seg seg in nearSegs)
                {
                    if (!box.Intersects(seg.Box)) continue;
                    foreach (Vector2 tp in edgePts)
                        if (DistToSegment(tp, seg.A, seg.B) < seg.HalfWidth + 0.8f)
                            return false;
                }
            }

            // 高度：透天 3-5 層、公寓 5-9 層（主要路略高），確定性雜湊
            int floors = apartment ? 5 + (h >> 7) % 5 : 3 + (h >> 7) % 3;
            if (major && (h >> 11) % 100 < 22) floors += 2;
            float height = floors * 3.15f + ((h >> 13) % 10) * 0.06f;

            Color wall = SimPalette.BuildingWall("infill" + h);
            int variant = apartment
                ? new[] { 0, 7, 5, 9 }[h % 4]
                : new[] { 1, 2, 6, 9, 10, 4 }[h % 6];
            string wallKey = "facade" + variant + "_"
                             + ColorUtility.ToHtmlStringRGB(wall);
            var walls = getBucket(wallKey, wall, true, 0.15f);
            var roofs = getBucket("roof", SimPalette.Roof, false, 0.15f);
            walls.Builder.AddExtrudedPolygon(ring, height, roofs.Builder, 0f);

            float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            // 店面帶+招牌 fascia（臨路面，台灣街屋近似；無假店名）
            Vector2 frontC = center - perp * (side * (depth * 0.5f + 0.07f));
            getBucket("storefront", new Color(0.10f, 0.13f, 0.16f), false, 0.6f)
                .Builder.AddBox(new Vector3(frontC.x, 1.5f, frontC.y),
                    new Vector3(0.14f, 3.0f, frontW * 0.96f), yaw);
            Color fascia = new[]
            {
                new Color(0.72f, 0.22f, 0.18f), new Color(0.14f, 0.38f, 0.66f),
                new Color(0.12f, 0.52f, 0.32f), new Color(0.88f, 0.55f, 0.12f),
                new Color(0.42f, 0.40f, 0.38f),
            }[(h >> 15) % 5];
            getBucket("infill_fascia_" + ((h >> 15) % 5), fascia, false, 0.3f)
                .Builder.AddBox(new Vector3(frontC.x, 3.35f, frontC.y),
                    new Vector3(0.18f, 0.7f, frontW * 0.96f), yaw);
            // 女兒牆前緣+鐵皮加蓋（部分）
            MeshBuilder trim = getBucket("roof_trim", SimPalette.RoofTrim,
                false, 0.15f).Builder;
            Vector2 parapetC = center - perp * (side * (depth * 0.5f - 0.15f));
            trim.AddBox(new Vector3(parapetC.x, height + 0.3f, parapetC.y),
                new Vector3(0.3f, 0.6f, frontW), yaw);
            if ((h >> 17) % 100 < 34)
            {
                int sv = (h >> 19) % 3;
                getBucket("sheet_metal_" + sv, SimPalette.SheetMetalRoof(sv),
                    true, 0.35f).Builder.AddBox(
                    new Vector3(center.x, height + 1.1f, center.y),
                    new Vector3(depth * 0.55f, 2.2f, frontW * 0.6f), yaw);
            }

            placed.Add(box);
            built.BuildingBounds.Add(
                BuildingGenerator.FootprintBounds(ring, height));
            return true;
        }
    }
}
