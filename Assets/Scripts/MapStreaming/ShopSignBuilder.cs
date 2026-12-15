using System.Collections.Generic;
using KaohsiungSim.Content;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.MapStreaming
{
    /// <summary>
    /// OSM 店名招牌：具名建築（shop/amenity/tourism/office/leisure 或有 name）
    /// 在臨路側立台灣常見直式燈箱招牌（桿+彩色燈箱+直排店名）。
    /// 每分塊上限 28 面守效能；招牌隨分塊 root 銷毀。
    /// 店名為 OSM 真實標註（© OpenStreetMap contributors, ODbL），
    /// 位置為建築重心朝最近道路偏移的近似，非逐店查證位置。
    /// </summary>
    public static class ShopSignBuilder
    {
        // v49 招牌上限單一來源在 Content.BuildingTemplateLibrary
        // （StreetCapsFor 依品質級分級），與預算規劃共用同一張表。

        static readonly Color[] SignColors =
        {
            new Color(0.85f, 0.20f, 0.18f), new Color(0.10f, 0.45f, 0.75f),
            new Color(0.10f, 0.60f, 0.35f), new Color(0.95f, 0.60f, 0.10f),
            new Color(0.55f, 0.25f, 0.65f), new Color(0.90f, 0.85f, 0.15f),
        };

        public static int Build(MapTileData data,
            List<KeyValuePair<List<Vector2>, float>> roads, Transform parent)
        {
            var candidates = new List<TileFeature>();
            foreach (TileFeature f in data.Features)
            {
                if (f.Category != "building") continue;
                string name = f.Tag("name");
                if (string.IsNullOrEmpty(name) || name.Length < 2) continue;
                bool commercial = f.Tag("shop") != null || f.Tag("amenity") != null
                    || f.Tag("tourism") != null || f.Tag("office") != null
                    || f.Tag("leisure") != null;
                if (!commercial && name.Length < 4) continue;
                candidates.Add(f);
            }
            // 商業類優先，其次依 id 穩定排序（同分塊每次載入招牌一致）
            candidates.Sort((a, b) =>
            {
                int ca = a.Tag("shop") != null || a.Tag("amenity") != null ? 0 : 1;
                int cb = b.Tag("shop") != null || b.Tag("amenity") != null ? 0 : 1;
                if (ca != cb) return ca - cb;
                return string.CompareOrdinal(a.Id ?? "", b.Id ?? "");
            });

            int maxSigns = BuildingTemplateLibrary
                .StreetCapsFor(ContentRegistry.CurrentTier).Signs;
            int built = 0;
            var seen = new HashSet<string>();
            foreach (TileFeature f in candidates)
            {
                if (built >= maxSigns) break;
                string name = f.Tag("name").Trim();
                if (!seen.Add(name)) continue;
                List<List<Vector2>> rings = f.PolygonRings();
                if (rings.Count == 0) continue;
                Vector2 centroid = MeshBuilder.Centroid(
                    MeshBuilder.CleanPolygon(rings[0]));
                // v36 特區內招牌由 StationDistrictBuilder 貼附立面統一處理，
                // 通用浮立燈箱跳過（防浮空招牌穿棚）
                float districtCap;
                if (TileMeshBuilder.InStationDistrict(centroid, out districtCap)
                    && districtCap <= 0f) continue;
                Vector2 roadPoint; float roadHalf;
                if (!NearestRoadPoint(centroid, roads, out roadPoint, out roadHalf)) continue;
                Vector2 toRoad = roadPoint - centroid;
                float dist = toRoad.magnitude;
                if (dist < 3f || dist > 90f) continue;
                Vector2 dir = toRoad / dist;
                // 招牌立在建築與道路之間、靠近建築側（騎樓外緣近似）
                // v65 淨空：招牌距路中心線須 >= 半寬+0.6m，不得立在路面
                float offset = Mathf.Min(dist * 0.55f, 14f);
                if (dist - offset < roadHalf + 0.6f)
                    offset = dist - roadHalf - 0.6f;
                if (offset < 1.5f) continue;
                Vector2 at = centroid + dir * offset;
                if (BuildingGenerator.PointIntrudesRoad(at, roads, 0.6f)) continue;
                BuildSign(parent, name, at, dir, f);
                built++;
            }
            return built;
        }

        static bool NearestRoadPoint(Vector2 from,
            List<KeyValuePair<List<Vector2>, float>> roads, out Vector2 best,
            out float bestHalf)
        {
            best = Vector2.zero; bestHalf = 0f;
            float bestSq = float.MaxValue;
            foreach (KeyValuePair<List<Vector2>, float> road in roads)
            {
                List<Vector2> pts = road.Key;
                for (int i = 0; i < pts.Count - 1; i++)
                {
                    Vector2 a = pts[i], b = pts[i + 1];
                    Vector2 ab = b - a;
                    float lenSq = ab.sqrMagnitude;
                    float t = lenSq > 1e-9f
                        ? Mathf.Clamp01(Vector2.Dot(from - a, ab) / lenSq) : 0f;
                    Vector2 p = a + ab * t;
                    float d = (from - p).sqrMagnitude;
                    if (d < bestSq) { bestSq = d; best = p; bestHalf = road.Value; }
                }
            }
            return bestSq < float.MaxValue;
        }

        static void BuildSign(Transform parent, string name, Vector2 at,
            Vector2 faceDir, TileFeature f)
        {
            string display = name.Length > 8 ? name.Substring(0, 8) : name;
            int h = 0;
            for (int i = 0; i < name.Length; i++) h = h * 31 + name[i];
            Color color = SignColors[(h & int.MaxValue) % SignColors.Length];
            if (f.Tag("shop") == "convenience") color = SignColors[2];
            else if (f.Tag("amenity") == "bank") color = SignColors[1];
            else if (f.Tag("amenity") == "place_of_worship")
                color = new Color(0.75f, 0.55f, 0.15f);

            var go = new GameObject("Sign_" + display);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(at.x, 0f, at.y);
            // 燈箱面朝道路（駕駛看得到）
            go.transform.rotation = Quaternion.LookRotation(
                new Vector3(faceDir.x, 0f, faceDir.y), Vector3.up);

            float boxH = 0.55f + display.Length * 0.52f;
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.transform.SetParent(go.transform, false);
            pole.transform.localPosition = new Vector3(0f, 1.6f, -0.12f);
            pole.transform.localScale = new Vector3(0.07f, 1.6f, 0.07f);
            DestroyCollider(pole);
            pole.GetComponent<MeshRenderer>().sharedMaterial =
                SimMaterials.Get(new Color(0.35f, 0.35f, 0.37f));

            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.SetParent(go.transform, false);
            box.transform.localPosition = new Vector3(0f, 1.1f + boxH * 0.5f, 0f);
            box.transform.localScale = new Vector3(0.62f, boxH, 0.14f);
            DestroyCollider(box);
            // 燈箱微自發光感：unlit 材質
            box.GetComponent<MeshRenderer>().sharedMaterial =
                SimMaterials.Get(color, true);

            // 直排店名（台灣直式招牌）
            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(go.transform, false);
            labelGo.transform.localPosition =
                new Vector3(0f, 1.1f + boxH * 0.5f, 0.09f);
            // v28 TextMesh 可讀面朝 local -Z，招牌面朝道路（+Z）須轉 180°，
            // 否則駕駛看到鏡像店名（同站牌修正）。
            labelGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var mesh = labelGo.AddComponent<TextMesh>();
            mesh.text = string.Join("\n", display.ToCharArray());
            mesh.font = SimMaterials.UiFont;
            mesh.fontSize = 64;
            mesh.characterSize = 0.052f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = Color.white;
            var renderer = labelGo.GetComponent<MeshRenderer>();
            if (renderer != null && mesh.font != null)
                renderer.sharedMaterial = SimMaterials.TextMaterial; // v29 深度測試，防穿透

            // v13 橫式招牌板（台灣店面常見：直式燈箱 + 橫式壓克力招牌並存）
            float boardW = 0.7f + display.Length * 0.52f;
            var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.transform.SetParent(go.transform, false);
            board.transform.localPosition =
                new Vector3(boardW * 0.28f, 1.35f + boxH, -0.10f);
            board.transform.localScale = new Vector3(boardW, 0.58f, 0.12f);
            DestroyCollider(board);
            board.GetComponent<MeshRenderer>().sharedMaterial =
                SimMaterials.Get(color, true);
            var boardLabelGo = new GameObject("BoardLabel");
            boardLabelGo.transform.SetParent(go.transform, false);
            boardLabelGo.transform.localPosition =
                new Vector3(boardW * 0.28f, 1.35f + boxH, -0.02f);
            boardLabelGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var boardMesh = boardLabelGo.AddComponent<TextMesh>();
            boardMesh.text = display;
            boardMesh.font = SimMaterials.UiFont;
            boardMesh.fontSize = 64;
            boardMesh.characterSize = 0.052f;
            boardMesh.anchor = TextAnchor.MiddleCenter;
            boardMesh.alignment = TextAlignment.Center;
            boardMesh.color = Color.white;
            var boardRenderer = boardLabelGo.GetComponent<MeshRenderer>();
            if (boardRenderer != null && boardMesh.font != null)
                boardRenderer.sharedMaterial = SimMaterials.TextMaterial; // v29 深度測試，防穿透
        }

        static void DestroyCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);
        }
    }
}
