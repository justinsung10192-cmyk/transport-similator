using System.Collections.Generic;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.MapStreaming
{
    /// <summary>
    /// 建築生成規則（硬性）：真實佔地擠出、地基貼地（baseY=0）、不得侵入道路淨空。
    /// 高度（v35 修正，根因：94% 高度未知統一 9m、八五大樓 height=50 誤植
    /// 且被 clamp 160m、地標無專屬建模）：
    /// 1) levels 推估優先於異常 height：height/levels &lt;2.2 或 &gt;5.5 視為
    ///    誤植，改 levels×3.2m（八五 50/85=0.59 屬此類，另有地標覆寫 347.5m）。
    /// 2) height 合理（2.5-400m）時採用；clamp 上限放寬至 400m，
    ///    不再截斷地標/高樓。
    /// 3) 未知高度不再全 9m：依佔地面積+區位（距市中心）+確定性雜湊
    ///    分佈樓層（估計值，誠實標註非實測）。
    /// 淨空：佔地重心落在道路中心線半寬內者略過生成並計數（防呆）。
    /// </summary>
    public static class BuildingGenerator
    {
        public static bool IsGrounded(Bounds b) { return b.min.y <= 0.05f; }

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

        public static float ResolveHeight(TileFeature building)
        {
            return ResolveHeight(building, 200f, Vector2.zero);
        }

        public static float ResolveHeight(TileFeature building,
            float footprintArea, Vector2 centroid)
        {
            float? levels = building.Levels;
            float? height = building.HeightM;
            if (levels.HasValue && levels.Value >= 1f)
            {
                float perLevel = height.HasValue
                    ? height.Value / levels.Value : 0f;
                // height 缺失或與 levels 明顯矛盾（誤植）→ levels 推估
                if (!height.HasValue || perLevel < 2.2f || perLevel > 5.5f)
                    return Mathf.Clamp(levels.Value * 3.2f, 2.5f, 400f);
            }
            if (height.HasValue && height.Value >= 2.5f)
                return Mathf.Clamp(height.Value, 2.5f, 400f);
            if (levels.HasValue && levels.Value >= 1f)
                return Mathf.Clamp(levels.Value * 3.2f, 2.5f, 400f);

            // 未知：面積/區位分佈（估計）。市中心（原點高雄車站往南
            // 三多商圈一帶）樓層較高，東段/外圍透天為主。
            int h = Hash(building.Id, 81000);
            float distCenter = Vector2.Distance(centroid,
                new Vector2(0f, -1600f));
            int downtownBonus = distCenter < 1800f ? 2
                : distCenter < 3200f ? 1 : 0;
            int floors;
            float area = Mathf.Max(footprintArea, 10f);
            if (area < 80f) floors = 2 + h % 3;                    // 2-4F 小透天
            else if (area < 250f) floors = 3 + h % 4;              // 3-6F 透天/公寓
            else if (area < 700f) floors = 4 + h % 5 + downtownBonus; // 4-10F
            else if (area < 2000f)
                floors = (h % 100 < 18 ? 9 + h % 6 : 5 + h % 5) + downtownBonus;
            else floors = 3 + h % 5 + downtownBonus;               // 大佔地低樓層為主
            string kind = building.Tag("building") ?? "";
            if (kind == "school" || kind == "hospital" || kind == "church"
                || kind == "warehouse" || kind == "industrial")
                floors = Mathf.Min(floors, 6);
            if (kind == "house" || kind == "detached" || kind == "terrace")
                floors = Mathf.Min(floors, 5);
            return Mathf.Clamp(floors * 3.15f + ((h >> 8) % 10) * 0.07f,
                2.5f, 400f);
        }

        /// <summary>佔地 AABB（xz），供碰撞註冊與淨空檢測。</summary>
        public static Bounds FootprintBounds(IList<Vector2> ring, float height)
        {
            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < ring.Count; i++)
            {
                minX = Mathf.Min(minX, ring[i].x); maxX = Mathf.Max(maxX, ring[i].x);
                minZ = Mathf.Min(minZ, ring[i].y); maxZ = Mathf.Max(maxZ, ring[i].y);
            }
            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(minX, 0f, minZ), new Vector3(maxX, height, maxZ));
            return bounds;
        }

        /// <summary>點到折線的最短距離（xz）。</summary>
        public static float DistanceToPolyline(Vector2 p, IList<Vector2> line)
        {
            float best = float.MaxValue;
            for (int i = 0; i < line.Count - 1; i++)
            {
                Vector2 a = line[i], b = line[i + 1];
                Vector2 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                float t = lenSq > 1e-9f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq) : 0f;
                float d = (p - (a + ab * t)).magnitude;
                if (d < best) best = d;
            }
            return best;
        }

        /// <summary>
        /// 淨空檢測：重心距任一道路中心線 &lt; 該路半寬+0.3m 視為侵入。
        /// roads 為 (points, halfWidth) 清單，由 TileMeshBuilder 先收集。
        /// </summary>
        public static bool IntrudesRoad(Vector2 centroid,
            List<KeyValuePair<List<Vector2>, float>> roads)
        {
            for (int i = 0; i < roads.Count; i++)
            {
                if (DistanceToPolyline(centroid, roads[i].Key) < roads[i].Value + 0.3f)
                    return true;
            }
            return false;
        }

        /// <summary>點是否侵入任一道路路面（距中心線 &lt; 半寬+margin）。</summary>
        public static bool PointIntrudesRoad(Vector2 p,
            List<KeyValuePair<List<Vector2>, float>> roads, float margin)
        {
            for (int i = 0; i < roads.Count; i++)
                if (DistanceToPolyline(p, roads[i].Key) < roads[i].Value + margin)
                    return true;
            return false;
        }

        static float SegSegDistance(Vector2 p1, Vector2 p2, Vector2 p3, Vector2 p4,
            out Vector2 closestOnSecond)
        {
            // 交點檢查：相交距離 0
            float d1 = (p4.x - p3.x) * (p1.y - p3.y) - (p4.y - p3.y) * (p1.x - p3.x);
            float d2 = (p4.x - p3.x) * (p2.y - p3.y) - (p4.y - p3.y) * (p2.x - p3.x);
            float d3 = (p2.x - p1.x) * (p3.y - p1.y) - (p2.y - p1.y) * (p3.x - p1.x);
            float d4 = (p2.x - p1.x) * (p4.y - p1.y) - (p2.y - p1.y) * (p4.x - p1.x);
            closestOnSecond = p3;
            if ((d1 > 0f) != (d2 > 0f) && (d3 > 0f) != (d4 > 0f)) return 0f;
            float best = float.MaxValue;
            Vector2[] ends = { p1, p2 };
            for (int i = 0; i < 2; i++)
            {
                Vector2 ab = p4 - p3;
                float lenSq = ab.sqrMagnitude;
                float t = lenSq > 1e-9f
                    ? Mathf.Clamp01(Vector2.Dot(ends[i] - p3, ab) / lenSq) : 0f;
                Vector2 q = p3 + ab * t;
                float d = (ends[i] - q).magnitude;
                if (d < best) { best = d; closestOnSecond = q; }
            }
            Vector2[] ends2 = { p3, p4 };
            for (int i = 0; i < 2; i++)
            {
                Vector2 ab = p2 - p1;
                float lenSq = ab.sqrMagnitude;
                float t = lenSq > 1e-9f
                    ? Mathf.Clamp01(Vector2.Dot(ends2[i] - p1, ab) / lenSq) : 0f;
                float d = (ends2[i] - (p1 + ab * t)).magnitude;
                if (d < best) { best = d; closestOnSecond = ends2[i]; }
            }
            return best;
        }

        /// <summary>
        /// v65 道路淨空稽核修復：舊規則只查重心，稽核量測全圖 4,272 棟
        /// 佔地邊/角壓入車行路面（路寬多為等級估計、分隔路雙向各計全寬）。
        /// 新規則逐邊量測：侵入深度 &lt;=7m 者整棟沿「重心離開最近道路點」
        /// 方向推離至路緣外 0.3m（保留街牆不刪房，最多迭代 4 次處理
        /// 路口雙路）；推不開或侵入 &gt;7m（資料異常/雨棚類）略過生成。
        /// 回傳 false 表示應略過；shifted 回報是否曾推離。
        /// </summary>
        public static bool ClearRoadIntrusion(List<Vector2> ring,
            List<KeyValuePair<List<Vector2>, float>> roads, out bool shifted)
        {
            shifted = false;
            float totalShift = 0f;
            for (int iter = 0; iter < 4; iter++)
            {
                Vector2 centroid = Vector2.zero;
                for (int i = 0; i < ring.Count; i++) centroid += ring[i];
                centroid /= ring.Count;
                float radius = 0f;
                for (int i = 0; i < ring.Count; i++)
                    radius = Mathf.Max(radius, (ring[i] - centroid).magnitude);
                float worstDepth = 0f;
                Vector2 worstRoadPoint = Vector2.zero;
                for (int r = 0; r < roads.Count; r++)
                {
                    float half = roads[r].Value;
                    if (DistanceToPolyline(centroid, roads[r].Key)
                        > half + 0.3f + radius) continue;
                    List<Vector2> pts = roads[r].Key;
                    for (int s = 0; s < pts.Count - 1; s++)
                    {
                        for (int e = 0; e < ring.Count; e++)
                        {
                            Vector2 q;
                            float d = SegSegDistance(ring[e],
                                ring[(e + 1) % ring.Count], pts[s], pts[s + 1], out q);
                            float depth = half + 0.3f - d;
                            if (depth > worstDepth)
                            { worstDepth = depth; worstRoadPoint = q; }
                        }
                    }
                }
                if (worstDepth <= 0.02f) return true;
                if (worstDepth > 7f || totalShift + worstDepth > 8f) return false;
                Vector2 away = centroid - worstRoadPoint;
                if (away.sqrMagnitude < 0.01f) return false;
                away.Normalize();
                for (int i = 0; i < ring.Count; i++)
                    ring[i] += away * worstDepth;
                totalShift += worstDepth;
                shifted = true;
            }
            return false;
        }
    }
}
