using System;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// v71 車輛/行人碰撞純邏輯（無 UnityEngine 依賴，
    /// 見 tools/collision_test.py）。xz 平面 OBB（有向包圍盒）
    /// SAT 重疊測試與最小穿透向量（MTV），供玩家公車對
    /// NPC 車輛（OBB-OBB）與行人（圓-OBB）碰撞推擠；
    /// 建築碰撞沿用 CollisionWorld 的 AABB 圓推擠。
    ///
    /// 座標慣例與 Unity 一致：heading 0 = 朝 +z，
    /// forward=(sin,cos)、right=(cos,-sin)（xz 分量）。
    /// 撞擊分級以法線方向相對接近速度計：
    /// &lt;0.5 擦碰不計、&lt;2 輕微、&lt;5 中度、其餘嚴重；
    /// 速度保留率為遊戲近似（非事故重建），目的在
    /// 讓碰撞有明確後果且不把車黏死在接觸面上。
    /// </summary>
    public static class CollisionLogic
    {
        // v74 車輛/行人碰撞尺寸集中定義（半寬/半長，m），與視覺
        // 模型外廓對齊，避免舊版各處寫死且小於模型造成視覺穿透：
        // 公車車體 2.5×11m、窗帶/裙邊寬 2.54、窗柱外緣 ±1.305、
        // 保險桿 ±5.61（後照鏡外緣 ±1.56 不入碰撞，鏡可折疊近似）；
        // 汽車車體 1.78×4.45、車輪外緣 ±0.93、燈具 ±2.27；
        // 機車騎士手臂外緣 ±0.365、車輪前後緣 ±0.98；
        // 行人手臂外緣 ±0.375。舊值公車 1.27/5.4、機車 0.28/0.85
        // 分別短少 0.22m/0.13m，撞擊前視覺已重疊。
        public const float BusHalfW = 1.31f;
        public const float BusHalfL = 5.62f;
        public const float CarHalfW = 0.93f;
        public const float CarHalfL = 2.27f;
        public const float ScooterHalfW = 0.37f;
        public const float ScooterHalfL = 0.98f;
        public const float PedRadius = 0.38f;

        public static float VehicleHalfW(bool scooter)
        { return scooter ? ScooterHalfW : CarHalfW; }
        public static float VehicleHalfL(bool scooter)
        { return scooter ? ScooterHalfL : CarHalfL; }

        public struct Obb
        {
            public float Cx, Cz;       // 中心
            public float HalfW;        // 半寬（right 方向）
            public float HalfL;        // 半長（forward 方向）
            public float HeadingRad;
        }

        public static void Axes(Obb b, out float fx, out float fz,
                                out float rx, out float rz)
        {
            fx = (float)Math.Sin(b.HeadingRad);
            fz = (float)Math.Cos(b.HeadingRad);
            rx = fz;
            rz = -fx;
        }

        /// <summary>
        /// OBB a 對 OBB b 重疊測試。重疊時 (nx,nz) 為把 a
        /// 推出 b 的單位法線（由 b 指向 a），depth 為穿透深度。
        /// </summary>
        public static bool TryObbOverlap(Obb a, Obb b,
            out float nx, out float nz, out float depth)
        {
            nx = 0f; nz = 0f; depth = 0f;
            float afx, afz, arx, arz, bfx, bfz, brx, brz;
            Axes(a, out afx, out afz, out arx, out arz);
            Axes(b, out bfx, out bfz, out brx, out brz);
            float dx = a.Cx - b.Cx, dz = a.Cz - b.Cz;
            float best = float.MaxValue, bnx = 0f, bnz = 0f;
            // 四個分離軸：a/b 各自的 right 與 forward
            for (int i = 0; i < 4; i++)
            {
                float ax, az;
                if (i == 0) { ax = arx; az = arz; }
                else if (i == 1) { ax = afx; az = afz; }
                else if (i == 2) { ax = brx; az = brz; }
                else { ax = bfx; az = bfz; }
                float ra = a.HalfW * Math.Abs(arx * ax + arz * az)
                         + a.HalfL * Math.Abs(afx * ax + afz * az);
                float rb = b.HalfW * Math.Abs(brx * ax + brz * az)
                         + b.HalfL * Math.Abs(bfx * ax + bfz * az);
                float dist = dx * ax + dz * az;
                float overlap = ra + rb - Math.Abs(dist);
                if (overlap <= 0f) return false;
                if (overlap < best)
                {
                    best = overlap;
                    float sign = dist < 0f ? -1f : 1f;
                    bnx = ax * sign; bnz = az * sign;
                }
            }
            nx = bnx; nz = bnz; depth = best;
            return true;
        }

        /// <summary>
        /// 圓（行人）對 OBB（公車）重疊測試。(nx,nz) 為把圓
        /// 推出 OBB 的單位法線，depth 為穿透深度。
        /// </summary>
        public static bool TryCircleObbOverlap(float cx, float cz, float r,
            Obb b, out float nx, out float nz, out float depth)
        {
            nx = 0f; nz = 0f; depth = 0f;
            float fx, fz, rx, rz;
            Axes(b, out fx, out fz, out rx, out rz);
            float dx = cx - b.Cx, dz = cz - b.Cz;
            float localR = dx * rx + dz * rz;   // right 分量
            float localF = dx * fx + dz * fz;   // forward 分量
            float clampR = Clamp(localR, -b.HalfW, b.HalfW);
            float clampF = Clamp(localF, -b.HalfL, b.HalfL);
            float diffR = localR - clampR, diffF = localF - clampF;
            float distSq = diffR * diffR + diffF * diffF;
            if (distSq > r * r) return false;
            if (distSq > 1e-8f)
            {
                float dist = (float)Math.Sqrt(distSq);
                float inv = 1f / dist;
                nx = (rx * diffR + fx * diffF) * inv;
                nz = (rz * diffR + fz * diffF) * inv;
                depth = r - dist;
                return true;
            }
            // 圓心在盒內：沿最小穿透軸推出
            float pushR = b.HalfW - Math.Abs(localR);
            float pushF = b.HalfL - Math.Abs(localF);
            if (pushR < pushF)
            {
                float s = localR < 0f ? -1f : 1f;
                nx = rx * s; nz = rz * s; depth = pushR + r;
            }
            else
            {
                float s = localF < 0f ? -1f : 1f;
                nx = fx * s; nz = fz * s; depth = pushF + r;
            }
            return true;
        }

        /// <summary>
        /// 圓對線段膠囊（v76 中央分隔島：線段為島中心線、
        /// capsuleR 為緣石半寬）重疊測試。(nx,nz) 為把圓推出
        /// 膠囊的單位法線，depth 為穿透深度。圓心恰在中心線上
        /// 時沿線段左法線推出（確定性，避免零向量）。
        /// </summary>
        public static bool TryCircleSegmentOverlap(float cx, float cz, float r,
            float ax, float az, float bx, float bz, float capsuleR,
            out float nx, out float nz, out float depth)
        {
            nx = 0f; nz = 0f; depth = 0f;
            float abx = bx - ax, abz = bz - az;
            float lenSq = abx * abx + abz * abz;
            float t = lenSq > 1e-8f
                ? Clamp(((cx - ax) * abx + (cz - az) * abz) / lenSq, 0f, 1f)
                : 0f;
            float px = ax + abx * t, pz = az + abz * t;
            float dx = cx - px, dz = cz - pz;
            float distSq = dx * dx + dz * dz;
            float reach = r + capsuleR;
            if (distSq >= reach * reach) return false;
            if (distSq > 1e-8f)
            {
                float dist = (float)Math.Sqrt(distSq);
                nx = dx / dist; nz = dz / dist;
                depth = reach - dist;
                return true;
            }
            float len = (float)Math.Sqrt(lenSq);
            if (len > 1e-4f) { nx = -abz / len; nz = abx / len; }
            else { nx = 1f; nz = 0f; }
            depth = reach;
            return true;
        }

        /// <summary>法線方向相對接近速度（m/s，正值=正在接近）。</summary>
        public static float ClosingSpeed(
            float avx, float avz, float bvx, float bvz, float nx, float nz)
        {
            // n 由 b 指向 a：a 相對 b 沿 n 的速度為負表示接近
            return -((avx - bvx) * nx + (avz - bvz) * nz);
        }

        /// <summary>撞擊分級：0 擦碰 / 1 輕微 / 2 中度 / 3 嚴重。</summary>
        public static int ImpactSeverity(float closingMps)
        {
            if (closingMps < 0.5f) return 0;
            if (closingMps < 2f) return 1;
            if (closingMps < 5f) return 2;
            return 3;
        }

        /// <summary>玩家公車撞車後速度保留率（依分級）。</summary>
        public static float BusSpeedRetention(int severity)
        {
            if (severity <= 0) return 1f;
            if (severity == 1) return 0.80f;
            if (severity == 2) return 0.45f;
            return 0.15f;
        }

        /// <summary>NPC 車輛被撞後速度（依分級；嚴重撞擊停車）。</summary>
        public static float NpcSpeedAfterHit(float speedMps, int severity)
        {
            if (severity <= 0) return speedMps;
            if (severity == 1) return speedMps * 0.6f;
            if (severity == 2) return speedMps * 0.25f;
            return 0f;
        }

        /// <summary>NPC 被撞後停等秒數（事故現場近似，之後自行駛離）。</summary>
        public static float NpcStunSeconds(int severity)
        {
            if (severity <= 0) return 0f;
            if (severity == 1) return 0.6f;
            if (severity == 2) return 2.0f;
            return 4.0f;
        }

        /// <summary>
        /// 公車撞行人後速度保留率：低速推擠減半，
        /// 高速撞擊近乎停車（專業模擬後果，行人倒地見
        /// PedestrianManager；非傷害模擬）。
        /// </summary>
        public static float BusRetentionAfterPedHit(float busSpeedMps)
        {
            float s = Math.Abs(busSpeedMps);
            if (s < 1.5f) return 0.5f;
            if (s < 5f) return 0.30f;
            return 0.12f;
        }

        /// <summary>行人被撞倒地秒數（依公車速度；之後起身離場回收）。</summary>
        public static float PedDownSeconds(float busSpeedMps)
        {
            float s = Math.Abs(busSpeedMps);
            if (s < 1.5f) return 2f;
            if (s < 5f) return 6f;
            return 10f;
        }

        static float Clamp(float v, float lo, float hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }
}
