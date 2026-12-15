using System.Collections.Generic;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.MapStreaming
{
    /// <summary>
    /// v35 地標專屬建模：以 OSM 名稱+座標雙重匹配覆寫一般擠出（同名異地不誤觸）。
    /// 參數來源（任務查證值）：八五大樓 347.5m 雙翼合併塔+金字塔冠、粉米色
    /// （OSM height=50 為誤植、levels=85）；大遠百 100.55m 白灰玻璃+招牌
    /// （OSM levels=17/height=54.4 與查證值不一致，採查證值並誠實標註）；
    /// 高雄車站 v36 特區精做（雲朵天棚/綠之丘/帝冠舊站，見 StationDistrictBuilder）；雄中紅樓 2 層紅磚四坡頂拱廊；
    /// 雄女 H 型 5 層米白；苓雅市場 1 層大棚+光電屋頂；輕軌光榮碼頭站
    /// 月台候車亭。形體皆為程序近似（非逐處測繪），佔地/位置依 OSM 要素。
    /// </summary>
    public static class LandmarkBuilder
    {
        struct Label
        {
            public string Text;
            public Vector3 Pos;
            public Vector2 FaceDir;
            public float CharHeight;
            public Color Color;
        }

        static readonly List<Label> PendingLabels = new List<Label>();

        public static void ClearLabels() { PendingLabels.Clear(); }

        internal static void AddLabel(string text, Vector3 pos, Vector2 faceDir,
            float charHeight, Color color)
        {
            PendingLabels.Add(new Label
            {
                Text = text, Pos = pos, FaceDir = faceDir,
                CharHeight = charHeight, Color = color,
            });
        }

        /// <summary>分塊 root 建立後呼叫：把地標招牌文字掛上（隨分塊銷毀）。</summary>
        public static void FlushLabels(Transform parent)
        {
            foreach (Label label in PendingLabels)
            {
                var go = new GameObject("LandmarkLabel_" + label.Text);
                go.transform.SetParent(parent, false);
                go.transform.position = label.Pos;
                Vector2 dir = label.FaceDir.sqrMagnitude > 1e-6f
                    ? label.FaceDir.normalized : new Vector2(0f, -1f);
                go.transform.rotation = Quaternion.LookRotation(
                    new Vector3(dir.x, 0f, dir.y), Vector3.up);
                var textGo = new GameObject("Text");
                textGo.transform.SetParent(go.transform, false);
                // TextMesh 可讀面朝 local -Z，轉 180° 使駕駛側可讀（同招牌 v28）
                textGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                var mesh = textGo.AddComponent<TextMesh>();
                mesh.text = label.Text;
                mesh.font = SimMaterials.UiFont;
                mesh.fontSize = 64;
                // characterSize*fontSize/10 = 字高（m）
                mesh.characterSize = label.CharHeight / 6.4f;
                mesh.anchor = TextAnchor.MiddleCenter;
                mesh.alignment = TextAlignment.Center;
                mesh.color = label.Color;
                var renderer = textGo.GetComponent<MeshRenderer>();
                if (renderer != null && mesh.font != null)
                    renderer.sharedMaterial = SimMaterials.TextMaterial;
            }
            PendingLabels.Clear();
        }

        // v58 delta 量測：包裝 getBucket，首次取桶記錄 baseline，
        // 建置後 LogDelta 回報該地標新增面數（不含共享分桶內
        // 一般幾何，同 StationDistrictBuilder 慣例）。車站/紅樓
        // 由特區自行記錄，不在此包裝避免重複。招牌 TextMesh
        // 文字面不在分桶內，未計入。
        sealed class DeltaTracker
        {
            readonly Dictionary<string, TileMeshBuilder.Bucket> refs
                = new Dictionary<string, TileMeshBuilder.Bucket>();
            readonly Dictionary<string, int> baseline
                = new Dictionary<string, int>();
            public readonly System.Func<string, Color, bool, float,
                TileMeshBuilder.Bucket> GetBucket;

            public DeltaTracker(System.Func<string, Color, bool, float,
                TileMeshBuilder.Bucket> inner)
            {
                GetBucket = (key, color, shadow, smooth) =>
                {
                    TileMeshBuilder.Bucket b =
                        inner(key, color, shadow, smooth);
                    if (!refs.ContainsKey(key))
                    {
                        refs[key] = b;
                        baseline[key] = b.Builder.TriangleCount;
                    }
                    return b;
                };
            }

            public void LogDelta(string where)
            {
                int delta = 0;
                foreach (KeyValuePair<string, TileMeshBuilder.Bucket> kv
                         in refs)
                    delta += kv.Value.Builder.TriangleCount
                        - baseline[kv.Key];
                Debug.Log("[Landmark] " + where + " buckets=" + refs.Count
                    + " deltaTris=" + delta
                    + " (landmark-only, excl. shared generic/text)");
            }
        }

        static bool Near(Vector2 p, float x, float z, float radius)
        {
            float dx = p.x - x, dz = p.y - z;
            return dx * dx + dz * dz <= radius * radius;
        }

        static List<Vector2> ScaleRing(List<Vector2> ring, Vector2 center, float factor)
        {
            var result = new List<Vector2>(ring.Count);
            for (int i = 0; i < ring.Count; i++)
                result.Add(center + (ring[i] - center) * factor);
            return result;
        }

        /// <summary>矩形環：center 為中心、dir 為長軸方向、len 沿 dir、depth 垂直。</summary>
        static List<Vector2> RectRing(Vector2 center, Vector2 dir, float len, float depth)
        {
            Vector2 d = dir.normalized;
            Vector2 p = new Vector2(d.y, -d.x);
            return new List<Vector2>
            {
                center - d * (len * 0.5f) - p * (depth * 0.5f),
                center + d * (len * 0.5f) - p * (depth * 0.5f),
                center + d * (len * 0.5f) + p * (depth * 0.5f),
                center - d * (len * 0.5f) + p * (depth * 0.5f),
            };
        }

        static void Extrude(TileMeshBuilder.Bucket walls, TileMeshBuilder.Bucket roofs,
            List<Vector2> ring, float baseY, float topY)
        {
            walls.Builder.AddExtrudedPolygon(ring, topY - baseY, roofs.Builder, baseY);
        }

        /// <summary>建築類地標覆寫；回傳 true 表示已專屬建模、略過一般擠出。</summary>
        public static bool TryBuildBuilding(TileFeature f,
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket,
            TileMeshBuilder.BuiltTile built)
        {
            List<List<Vector2>> rings = f.PolygonRings();
            if (rings.Count == 0) return false;
            List<Vector2> ring = MeshBuilder.CleanPolygon(rings[0]);
            if (ring.Count < 3) return false;
            Vector2 c = MeshBuilder.Centroid(ring);
            string name = f.Tag("name") ?? "";

            if (name.Contains("八五大樓") && Near(c, -196f, -3152f, 140f))
            {
                var d = new DeltaTracker(getBucket);
                Build85Tower(f, ring, c, d.GetBucket, built);
                d.LogDelta("tower85"); return true;
            }
            if (name.Contains("大遠百") && Near(c, 226f, -2995f, 120f))
            {
                var d = new DeltaTracker(getBucket);
                BuildFarEastern(ring, c, d.GetBucket, built);
                d.LogDelta("far-eastern"); return true;
            }
            if (name == "高雄車站" && f.Tag("building") == "train_station"
                && Near(c, 42f, -57f, 220f))
            { BuildKaohsiungStation(ring, c, getBucket, built); return true; }
            if (name.Contains("舊高雄車站") && Near(c, 40f, -178f, 80f))
            {
                // v39 Meshy GLB 優先（已下載 models 包 > 內建，見
                // ModelPackLogic）；兩者皆無（瘦身階段 4 未下載模型包）
                // 建程序版帝冠舊站，舊站永不消失。
                bool hasDownloaded =
                    DataPackPaths.ResolveDownloadedOldStationModel() != null;
                if (ModelPackSession.ShouldBuildProcedural(hasDownloaded,
                        DataPackPaths.BuiltInOldStationModelIncluded))
                {
                    BuildOldStation(ring, c, getBucket, built);
                    ModelPackSession.MarkProceduralBuilt();
                }
                return true;
            }
            if ((name == "第一棟" || name == "第二棟" || name == "第三棟")
                && c.x > -510f && c.x < -350f && c.y > -200f && c.y < -60f)
            { BuildHongLou(name, ring, c, getBucket, built); return true; }
            if ((name == "東樓" || name == "西樓" || name == "綜合大樓"
                 || name == "教學大樓")
                && c.x > -1040f && c.x < -790f && c.y > -2130f && c.y < -2020f)
            {
                var d = new DeltaTracker(getBucket);
                BuildGirlsSchool(ring, c, d.GetBucket, built);
                d.LogDelta("girls-school " + name); return true;
            }
            return false;
        }

        /// <summary>landuse 類地標（苓雅公有市場大棚）；true 表示已覆寫平面填色。</summary>
        public static bool TryBuildLanduse(TileFeature f,
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket,
            TileMeshBuilder.BuiltTile built)
        {
            string name = f.Tag("name") ?? "";
            if (name != "苓雅公有市場") return false;
            List<List<Vector2>> rings = f.PolygonRings();
            if (rings.Count == 0) return false;
            List<Vector2> ring = MeshBuilder.CleanPolygon(rings[0]);
            if (ring.Count < 3) return false;
            Vector2 c = MeshBuilder.Centroid(ring);
            if (!Near(c, -416f, -2592f, 120f)) return false;
            var delta = new DeltaTracker(getBucket);
            getBucket = delta.GetBucket;

            // 地面鋪面 + 1 層大棚：低牆帶、柱列、淺坡屋頂（frustum 近似）、
            // 屋頂光電板格（深藍板+銀框，程序近似非逐片查證）
            getBucket("market_floor", new Color(0.40f, 0.38f, 0.34f), false, 0.15f)
                .Builder.AddFlatPolygon(ring, 0.03f);
            List<Vector2> inner = ScaleRing(ring, c, 0.94f);
            var wall = getBucket("market_wall", new Color(0.72f, 0.68f, 0.60f), true, 0.15f);
            var roof = getBucket("market_roof", new Color(0.55f, 0.58f, 0.60f), true, 0.35f);
            Extrude(wall, roof, inner, 0f, 3.2f);          // 市場低牆/攤位帶
            // 柱列沿內縮環每 ~14m
            MeshBuilder col = getBucket("market_column",
                new Color(0.45f, 0.46f, 0.47f), true, 0.3f).Builder;
            for (int i = 0; i < inner.Count; i++)
            {
                Vector2 a = inner[i], b = inner[(i + 1) % inner.Count];
                float len = (b - a).magnitude;
                int n = Mathf.Max(1, Mathf.FloorToInt(len / 14f));
                for (int k = 0; k < n; k++)
                {
                    Vector2 p = Vector2.Lerp(a, b, (k + 0.5f) / n);
                    col.AddCylinder(new Vector3(p.x, 0f, p.y), 0.28f, 7.2f, 6);
                }
            }
            // 大棚屋頂：環擠出薄板 + 內縮環抬升的淺坡面（frustum 需矩形，
            // 多邊形改以兩層平板+邊帶近似坡頂）
            List<Vector2> roofRing = ScaleRing(ring, c, 0.99f);
            Extrude(roof, roof, roofRing, 7.0f, 7.7f);
            List<Vector2> ridge = ScaleRing(ring, c, 0.80f);
            Extrude(roof, roof, ridge, 7.7f, 9.0f);
            // 光電板：屋頂平面格狀深藍板（避開邊緣，確定性）
            MeshBuilder pv = getBucket("market_pv", new Color(0.10f, 0.18f, 0.38f),
                false, 0.65f).Builder;
            MeshBuilder pvFrame = getBucket("market_pv_frame",
                new Color(0.75f, 0.77f, 0.78f), false, 0.5f).Builder;
            for (float gx = -42f; gx <= 42f; gx += 7f)
                for (float gz = -36f; gz <= 36f; gz += 6f)
                {
                    Vector2 p = c + new Vector2(gx, gz);
                    if (!PointInPolygon(ridge, p)) continue;
                    pvFrame.AddFlatQuad(new Vector3(p.x, 0f, p.y),
                        new Vector3(0f, 0f, 1f), 6.4f, 5.4f, 9.04f);
                    pv.AddFlatQuad(new Vector3(p.x, 0f, p.y),
                        new Vector3(0f, 0f, 1f), 6.0f, 5.0f, 9.08f);
                }
            AddLabel("苓雅市場", new Vector3(c.x, 5.6f, c.y - 52f),
                new Vector2(0f, -1f), 2.6f, new Color(0.85f, 0.25f, 0.18f));
            built.BuildingBounds.Add(BuildingGenerator.FootprintBounds(ring, 9f));
            built.Landmarks++;
            delta.LogDelta("market");
            return true;
        }

        /// <summary>transit_node 地標（輕軌光榮碼頭站月台候車亭）。</summary>
        public static bool TryBuildTransit(TileFeature f,
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket,
            TileMeshBuilder.BuiltTile built)
        {
            if (!f.Point.HasValue) return false;
            string name = f.Tag("name") ?? "";
            if (name != "光榮碼頭" || f.Tag("railway") != "station") return false;
            Vector2 c = f.Point.Value;
            if (!Near(c, -917f, -2579f, 60f)) return false;
            var delta = new DeltaTracker(getBucket);
            getBucket = delta.GetBucket;

            // 輕軌走向近似：OSM 軌道於本站呈 NNE-SSW（節點 -914,-2576 →
            // -890,-2505），月台沿此軸、雙側側式月台+候車亭（程序近似）
            Vector2 dir = new Vector2(0.32f, 0.95f).normalized;
            Vector2 perp = new Vector2(dir.y, -dir.x);
            float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            MeshBuilder platform = getBucket("lrt_platform",
                new Color(0.52f, 0.51f, 0.48f), false, 0.15f).Builder;
            MeshBuilder edge = getBucket("lrt_edge",
                new Color(0.92f, 0.75f, 0.20f), false, 0.15f).Builder;
            MeshBuilder steel = getBucket("lrt_steel",
                new Color(0.42f, 0.45f, 0.47f), true, 0.5f).Builder;
            MeshBuilder canopy = getBucket("lrt_canopy",
                new Color(0.82f, 0.84f, 0.85f), true, 0.45f).Builder;
            MeshBuilder glass = getBucket("lrt_glass",
                new Color(0.35f, 0.55f, 0.65f), false, 0.65f).Builder;
            for (int s = -1; s <= 1; s += 2)
            {
                Vector2 pc = c + perp * (s * 4.6f);
                platform.AddBox(new Vector3(pc.x, 0.18f, pc.y),
                    new Vector3(3.4f, 0.36f, 62f), yaw);
                Vector2 ec = c + perp * (s * 3.15f);
                edge.AddBox(new Vector3(ec.x, 0.38f, ec.y),
                    new Vector3(0.45f, 0.05f, 62f), yaw);
                // 候車亭：柱列+薄屋頂+玻璃背板（兩段）
                foreach (float along in new[] { -16f, 10f })
                {
                    Vector2 sc = pc + dir * along + perp * (s * 0.9f);
                    canopy.AddBox(new Vector3(sc.x, 3.15f, sc.y),
                        new Vector3(2.6f, 0.16f, 17f), yaw);
                    Vector2 bc = sc + perp * (s * 1.15f);
                    glass.AddBox(new Vector3(bc.x, 1.55f, bc.y),
                        new Vector3(0.08f, 2.3f, 16f), yaw);
                    for (int k = -2; k <= 2; k++)
                    {
                        Vector2 colP = sc + dir * (k * 3.8f);
                        steel.AddCylinder(new Vector3(colP.x, 0.36f, colP.y),
                            0.09f, 2.8f, 6);
                    }
                    // 長椅
                    Vector2 bench = sc + perp * (s * 0.55f);
                    steel.AddBox(new Vector3(bench.x, 0.78f, bench.y),
                        new Vector3(0.5f, 0.09f, 7f), yaw);
                }
            }
            // 站名柱（雙面文字）
            Vector2 signP = c + perp * 7.2f;
            steel.AddCylinder(new Vector3(signP.x, 0f, signP.y), 0.11f, 4.6f, 8);
            getBucket("lrt_sign", new Color(0.08f, 0.42f, 0.38f), false, 0.3f)
                .Builder.AddBox(new Vector3(signP.x, 4.0f, signP.y),
                    new Vector3(0.18f, 1.15f, 5.6f), yaw);
            AddLabel("光榮碼頭", new Vector3(signP.x, 4.0f, signP.y) 
                     + new Vector3(perp.x, 0f, perp.y) * 0.14f,
                perp, 0.85f, Color.white);
            built.Landmarks++;
            delta.LogDelta("lrt-glory-pier");
            return true;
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

        // ---- 八五大樓：347.5m、雙翼（南北）階梯收分合併中央塔+金字塔冠 ----
        static void Build85Tower(TileFeature f, List<Vector2> ring, Vector2 c,
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket,
            TileMeshBuilder.BuiltTile built)
        {
            Color pink = new Color(1.30f, 1.05f, 0.90f); // OSM #E8C9B8 粉米色（>1 補償立面貼圖乘色變暗）
            var facade = getBucket("facade7_" + ColorUtility.ToHtmlStringRGB(pink),
                pink, true, 0.15f);
            var roof = getBucket("roof", SimPalette.Roof, false, 0.15f);
            var glass = getBucket("facade3_" + ColorUtility.ToHtmlStringRGB(
                new Color(0.55f, 0.62f, 0.68f)), new Color(0.55f, 0.62f, 0.68f),
                true, 0.15f);

            // 裙樓：OSM 佔地擠出 14m（商場/基座近似）
            Extrude(facade, roof, ring, 0f, 14f);
            // 雙翼：沿長軸（z）南北兩翼，階梯收分向上合併。
            // 佔地 bbox 約 x 110 × z 158；塔身收至 x~52、雙翼各深 ~44。
            Vector2 axis = new Vector2(0f, 1f);
            float[] tierTop = { 70f, 130f, 185f, 235f };
            float[] tierHalfGap = { 40f, 36f, 30f, 22f };   // 翼中心距塔心
            float[] tierLen = { 52f, 48f, 44f, 40f };       // 沿 z
            float[] tierWid = { 58f, 54f, 50f, 46f };       // 沿 x
            float baseY = 14f;
            for (int t = 0; t < tierTop.Length; t++)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector2 wc = c + axis * (s * tierHalfGap[t]);
                    Extrude(facade, roof,
                        RectRing(wc, axis, tierLen[t], tierWid[t]),
                        baseY, tierTop[t]);
                }
                baseY = tierTop[t];
            }
            // 中央合併塔 235→300m，玻璃帶強調
            Extrude(facade, roof, RectRing(c, axis, 58f, 44f), 235f, 300f);
            // 東西面玻璃帶（薄貼面，不突出塔身輪廓）
            foreach (float sx in new[] { -22.3f, 22.3f })
                glass.Builder.AddBox(new Vector3(c.x + sx, 268f, c.y),
                    new Vector3(0.6f, 48f, 34f), 0f);
            // 金字塔冠 300→347.5m（查證總高）+ 尖頂小塔
            MeshBuilder crown = getBucket("tower85_crown",
                new Color(0.96f, 0.82f, 0.70f), true, 0.2f).Builder;
            crown.AddPyramidFrustum(new Vector3(c.x, 0f, c.y),
                new Vector2(44f, 58f), new Vector2(10f, 14f), 300f, 340f, 0f);
            crown.AddPyramidFrustum(new Vector3(c.x, 0f, c.y),
                new Vector2(10f, 14f), new Vector2(1.2f, 1.2f), 340f, 347.5f, 0f);
            built.BuildingBounds.Add(BuildingGenerator.FootprintBounds(ring, 347.5f));
            built.Landmarks++;
        }

        // ---- 大遠百：100.55m 白灰玻璃、裙樓+收分塔身+招牌 ----
        static void BuildFarEastern(List<Vector2> ring, Vector2 c,
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket,
            TileMeshBuilder.BuiltTile built)
        {
            Color whiteGrey = new Color(0.82f, 0.84f, 0.85f);
            var glass = getBucket("facade3_" + ColorUtility.ToHtmlStringRGB(whiteGrey),
                whiteGrey, true, 0.15f);
            var solid = getBucket("facade5_" + ColorUtility.ToHtmlStringRGB(
                new Color(0.88f, 0.87f, 0.84f)), new Color(0.88f, 0.87f, 0.84f),
                true, 0.15f);
            var roof = getBucket("roof", SimPalette.Roof, false, 0.15f);
            // 裙樓（百貨樓層）0→34m 全佔地；塔身內縮 0.74 倍 34→92m；
            // 冠部收分 92→100.55m（查證總高）
            Extrude(glass, roof, ring, 0f, 34f);
            List<Vector2> tower = ScaleRing(ring, c, 0.74f);
            Extrude(solid, roof, tower, 34f, 92f);
            List<Vector2> crownRing = ScaleRing(ring, c, 0.60f);
            Extrude(glass, roof, crownRing, 92f, 100.55f);
            // 紅色招牌帶+白字（南面，朝三多四路/83 路線）
            float southZ = float.MaxValue;
            for (int i = 0; i < tower.Count; i++) southZ = Mathf.Min(southZ, tower[i].y);
            MeshBuilder band = getBucket("fed_band", new Color(0.78f, 0.12f, 0.14f),
                false, 0.3f).Builder;
            band.AddBox(new Vector3(c.x, 86f, southZ - 0.35f),
                new Vector3(34f, 7.5f, 0.7f), 0f);
            AddLabel("大遠百", new Vector3(c.x, 86f, southZ - 0.85f),
                new Vector2(0f, -1f), 5.6f, Color.white);
            built.BuildingBounds.Add(BuildingGenerator.FootprintBounds(ring, 100.55f));
            built.Landmarks++;
        }

        // ---- 高雄車站：v36 特區精做（雲朵天棚/綠之丘/下沉廣場/站前廣場/
        // 公車站/周邊招牌，見 StationDistrictBuilder 查證註解）----
        static void BuildKaohsiungStation(List<Vector2> ring, Vector2 c,
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket,
            TileMeshBuilder.BuiltTile built)
        {
            StationDistrictBuilder.BuildStation(ring, c, getBucket, built);
        }

        // ---- 舊高雄車站：v36 帝冠式精做（唐破風/車寄/大屋頂）----
        static void BuildOldStation(List<Vector2> ring, Vector2 c,
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket,
            TileMeshBuilder.BuiltTile built)
        {
            StationDistrictBuilder.BuildOldStation(ring, c, getBucket, built);
        }

        // ---- 雄中紅樓：v36 精做（拱廊/校門/操場，見 StationDistrictBuilder）----
        static void BuildHongLou(string name, List<Vector2> ring, Vector2 c,
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket,
            TileMeshBuilder.BuiltTile built)
        {
            StationDistrictBuilder.BuildHongLou(name, ring, c, getBucket, built);
        }

        // ---- 雄女：H 型校舍（東/西樓+綜合/教學大樓）5 層米白 ----
        static void BuildGirlsSchool(List<Vector2> ring, Vector2 c,
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket,
            TileMeshBuilder.BuiltTile built)
        {
            Color cream = new Color(0.90f, 0.86f, 0.76f);
            var walls = getBucket("facade7_" + ColorUtility.ToHtmlStringRGB(cream),
                cream, true, 0.15f);
            var roof = getBucket("roof", SimPalette.Roof, false, 0.15f);
            float h = 17f; // 5 層 × 3.4m
            Extrude(walls, roof, ring, 0f, h);
            // 屋頂女兒牆帶（米白收邊，H 型量體以 OSM 佔地組合呈現）
            var trim = getBucket("girls_trim", new Color(0.80f, 0.74f, 0.64f),
                false, 0.15f);
            Extrude(trim, roof, ScaleRing(ring, c, 1.01f), h, h + 0.7f);
            built.BuildingBounds.Add(BuildingGenerator.FootprintBounds(ring, h + 0.7f));
            built.Landmarks++;
        }
    }
}
