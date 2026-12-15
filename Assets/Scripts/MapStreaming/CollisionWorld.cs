using System.Collections.Generic;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.MapStreaming
{
    /// <summary>
    /// 輕量碰撞世界：已載入分塊的建築 AABB（xz 平面）註冊於此，
    /// 公車自由駕駛時做圓 vs AABB 推擠。AABB 是佔地多邊形的近似（旋轉建築會略大），
    /// 雛形可接受；精細化階段可改多邊形碰撞。分塊釋放時同步註銷。
    /// </summary>
    public static class CollisionWorld
    {
        struct Box { public float MinX, MaxX, MinZ, MaxZ; }

        static readonly Dictionary<TileCoord, List<Box>> ByTile =
            new Dictionary<TileCoord, List<Box>>();

        // v76 中央分隔島膠囊段（中心線段 + 緣石半寬，Vector4 =
        // ax,az,bx,bz）。v69 只畫島未給碰撞，公車可開上植栽帶；
        // 段與視覺同源（TrimPolyline 退縮後折線），路口淨空一致。
        static readonly Dictionary<TileCoord, List<Vector4>> MediansByTile =
            new Dictionary<TileCoord, List<Vector4>>();
        public const float MedianCapsuleHalfWidth = 0.95f; // 緣石帶半寬

        public static void RegisterTile(TileCoord coord, List<Bounds> buildingBounds,
            List<Vector4> medianSegments = null)
        {
            var boxes = new List<Box>(buildingBounds.Count);
            foreach (Bounds b in buildingBounds)
            {
                boxes.Add(new Box
                {
                    MinX = b.min.x, MaxX = b.max.x,
                    MinZ = b.min.z, MaxZ = b.max.z,
                });
            }
            ByTile[coord] = boxes;
            if (medianSegments != null && medianSegments.Count > 0)
                MediansByTile[coord] = medianSegments;
            else
                MediansByTile.Remove(coord);
        }

        public static void UnregisterTile(TileCoord coord)
        {
            ByTile.Remove(coord);
            MediansByTile.Remove(coord);
        }

        public static void Clear() { ByTile.Clear(); MediansByTile.Clear(); }

        // ---- v71 動態碰撞體：NPC 車輛與行人 ----
        // TrafficManager / PedestrianManager 每幀發布快照，
        // BusController 以 CollisionLogic OBB/圓測試推擠，
        // 撞擊後果經 callback 回報各管理器（減速/停等/倒地）。
        public struct DynVehicle
        {
            public int Id;
            public Vector3 Pos;
            public Vector3 Vel;
            public float HeadingDeg;
            public float HalfW, HalfL;
            public bool Scooter;
        }

        public struct DynPedestrian
        {
            public int Id;
            public Vector3 Pos;
            public bool Crossing;
        }

        public static readonly List<DynVehicle> Vehicles = new List<DynVehicle>();
        public static readonly List<DynPedestrian> Pedestrians =
            new List<DynPedestrian>();

        /// <summary>玩家撞 NPC 車輛：(id, 推擠方向 xz, 分級 0..3)。</summary>
        public static System.Action<int, float, float, int> OnVehicleHit;
        /// <summary>玩家撞行人：(id, 撞擊點, 公車速度 m/s 帶號)。</summary>
        public static System.Action<int, Vector3, float> OnPedestrianHit;

        /// <summary>
        /// 圓形（xz）與附近建築推擠：回傳修正後位置，hit 表示有碰撞。
        /// 只查圓心所在與相鄰分塊，成本與全圖規模無關。
        /// </summary>
        public static Vector3 ResolveCircle(Vector3 pos, float radius, out bool hit)
        {
            hit = false;
            TileCoord center = TileCoord.FromWorld(pos);
            for (int tx = center.X - 1; tx <= center.X + 1; tx++)
            for (int tz = center.Z - 1; tz <= center.Z + 1; tz++)
            {
                List<Box> boxes;
                if (!ByTile.TryGetValue(new TileCoord(tx, tz), out boxes)) continue;
                for (int i = 0; i < boxes.Count; i++)
                {
                    Box b = boxes[i];
                    float closestX = Mathf.Clamp(pos.x, b.MinX, b.MaxX);
                    float closestZ = Mathf.Clamp(pos.z, b.MinZ, b.MaxZ);
                    float dx = pos.x - closestX;
                    float dz = pos.z - closestZ;
                    float distSq = dx * dx + dz * dz;
                    if (distSq >= radius * radius) continue;
                    hit = true;
                    if (distSq > 1e-6f)
                    {
                        float dist = Mathf.Sqrt(distSq);
                        pos.x = closestX + dx / dist * radius;
                        pos.z = closestZ + dz / dist * radius;
                    }
                    else
                    {
                        // 圓心在盒內：沿最小穿透軸推出
                        float pushLeft = pos.x - b.MinX + radius;
                        float pushRight = b.MaxX - pos.x + radius;
                        float pushBack = pos.z - b.MinZ + radius;
                        float pushFwd = b.MaxZ - pos.z + radius;
                        float min = Mathf.Min(Mathf.Min(pushLeft, pushRight),
                                              Mathf.Min(pushBack, pushFwd));
                        if (min == pushLeft) pos.x = b.MinX - radius;
                        else if (min == pushRight) pos.x = b.MaxX + radius;
                        else if (min == pushBack) pos.z = b.MinZ - radius;
                        else pos.z = b.MaxZ + radius;
                    }
                }
                List<Vector4> medians;
                if (!MediansByTile.TryGetValue(new TileCoord(tx, tz), out medians))
                    continue;
                for (int i = 0; i < medians.Count; i++)
                {
                    Vector4 s = medians[i];
                    float nx, nz, depth;
                    if (!CollisionLogic.TryCircleSegmentOverlap(
                            pos.x, pos.z, radius, s.x, s.y, s.z, s.w,
                            MedianCapsuleHalfWidth, out nx, out nz, out depth))
                        continue;
                    hit = true;
                    pos.x += nx * depth;
                    pos.z += nz * depth;
                }
            }
            return pos;
        }
    }
}
