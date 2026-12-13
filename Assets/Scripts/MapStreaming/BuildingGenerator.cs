using System.Collections.Generic;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.MapStreaming
{
    /// <summary>
    /// 建築生成規則（硬性）：真實佔地擠出、地基貼地（baseY=0）、不得侵入道路淨空。
    /// 高度：height_m（OSM 實測/樓層估計）優先，null 時用 suggested_height_m（估計暫代，
    /// 依 DataPipeline/README 誠實旗標，不得宣稱實測）。淨空：佔地重心落在道路
    /// 中心線半寬內者略過生成並計數（OSM 佔地理應不壓路，此為防呆）。
    /// </summary>
    public static class BuildingGenerator
    {
        public static bool IsGrounded(Bounds b) { return b.min.y <= 0.05f; }

        public static float ResolveHeight(TileFeature building)
        {
            float h = building.HeightM.HasValue ? building.HeightM.Value
                                                : building.SuggestedHeightM;
            return Mathf.Clamp(h, 2.5f, 160f);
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
                // 粗篩：先以道路首尾點距離快速排除遠路（保守半徑 600m 涵蓋分塊內道路）
                if (DistanceToPolyline(centroid, roads[i].Key) < roads[i].Value + 0.3f)
                    return true;
            }
            return false;
        }
    }
}
