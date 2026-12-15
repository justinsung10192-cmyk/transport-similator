using System;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// v72 NPC 行為純邏輯（無 Unity 相依，可獨立測試）：
    /// 駕駛性格（謹慎/一般/積極）決定巡航倍率、期望跟車間距、
    /// 加減速、綠燈起步延遲與黃燈決策；跟車採期望間距模型
    /// （間距隨速度放大、接近前車時依相對速度提前收油）；
    /// 機車在紅燈車陣中鑽車前進至停止線附近（台灣常見行為近似）；
    /// 行人性格決定步速、路緣猶豫時間，穿越中遇車輛逼近時
    /// 依進度選擇退回或加速通過。參數為行為近似、非實測統計。
    /// </summary>
    public static class NpcBehaviorLogic
    {
        public const int Cautious = 0;
        public const int Normal = 1;
        public const int Assertive = 2;

        // ---- 駕駛性格參數 ----
        public static float CruiseFactor(int profile)
        {
            return profile == Cautious ? 0.85f
                 : profile == Assertive ? 1.12f : 1f;
        }

        /// <summary>靜止期望間距（車頭到前車車尾，m）。</summary>
        public static float BaseHeadway(int profile, bool scooter)
        {
            float b = profile == Cautious ? 6.5f
                    : profile == Assertive ? 3.8f : 5f;
            return scooter ? b * 0.55f : b;
        }

        /// <summary>行進期望間距：靜止間距 + 速度×時距（s）。</summary>
        public static float DesiredGap(int profile, bool scooter, float speed)
        {
            float timeHeadway = profile == Cautious ? 1.5f
                              : profile == Assertive ? 0.8f : 1.1f;
            if (scooter) timeHeadway *= 0.7f;
            return BaseHeadway(profile, scooter)
                   + Math.Max(0f, speed) * timeHeadway;
        }

        public static float AccelRate(int profile, bool scooter)
        {
            float a = profile == Cautious ? 1.6f
                    : profile == Assertive ? 3.2f : 2.3f;
            return scooter ? a * 1.25f : a;
        }

        public static float BrakeRate(int profile, bool scooter)
        {
            float b = profile == Cautious ? 3.2f
                    : profile == Assertive ? 4.6f : 3.9f;
            return scooter ? b * 0.9f : b;
        }

        /// <summary>綠燈亮起後起步反應延遲（s），另加排隊位置波傳遞。</summary>
        public static float StartDelay(int profile, int queueIndex)
        {
            float react = profile == Cautious ? 0.9f
                        : profile == Assertive ? 0.35f : 0.6f;
            return react + Math.Max(0, queueIndex) * 0.45f;
        }

        /// <summary>
        /// 跟車目標速度：間距大於期望值維持巡航；接近期望間距時
        /// 線性收至前車速度；間距小於靜止間距一半時目標為停。
        /// 相對接近速度快時額外提前減速（預判前車煞車）。
        /// </summary>
        public static float FollowTargetSpeed(int profile, bool scooter,
            float cruise, float gap, float leaderSpeed, float ownSpeed)
        {
            if (gap <= 0f) return 0f;
            float desired = DesiredGap(profile, scooter, ownSpeed);
            float minGap = BaseHeadway(profile, scooter) * 0.5f;
            if (gap <= minGap) return 0f;
            if (gap >= desired * 1.6f) return cruise;
            float t = (gap - minGap) / Math.Max(0.1f, desired * 1.6f - minGap);
            float target = leaderSpeed + (cruise - leaderSpeed) * Clamp01(t);
            float closing = ownSpeed - leaderSpeed;
            if (closing > 1f && gap < desired)
                target -= (closing - 1f) * 0.6f;
            return Math.Max(0f, Math.Min(cruise, target));
        }

        /// <summary>
        /// 黃燈決策：能以舒適減速停在停止線前就停，否則續行。
        /// 謹慎駕駛更早停、積極駕駛更晚停（舒適減速門檻不同）。
        /// gapToLine 為車頭距停止線（m），speed 為目前速度。
        /// </summary>
        public static bool ShouldStopOnYellow(int profile, float gapToLine,
                                              float speed)
        {
            if (gapToLine <= 0f) return false;      // 已越線續行
            if (speed < 1f) return true;            // 幾乎靜止就停
            // 謹慎者願以較強減速停下、積極者只在能輕踩煞車時才停
            float comfort = profile == Cautious ? 3.4f
                          : profile == Assertive ? 1.8f : 2.5f;
            float stopDist = speed * speed / (2f * comfort) + 1.5f;
            return gapToLine >= stopDist;
        }

        /// <summary>
        /// 機車紅燈鑽車：車陣靜止/緩慢且距停止線尚遠時，允許以
        /// 低速沿車陣邊緣前進；接近停止線或車陣動起來就停止鑽車。
        /// 回傳鑽車目標速度（0 = 不鑽）。
        /// </summary>
        public static float ScooterFilterSpeed(float gapToStopLine,
                                               float trafficSpeed,
                                               float ownSpeed)
        {
            if (trafficSpeed > 2.5f) return 0f;     // 車陣已動，跟隨車流
            if (gapToStopLine < 4f) return 0f;      // 已近停止線，停等
            if (gapToStopLine > 60f) return 0f;     // 太遠不鑽
            return Math.Min(3.5f, 1.2f + gapToStopLine * 0.05f);
        }

        /// <summary>鑽車時橫向偏移（靠車道外側，m，正值朝路緣）。
        /// v74 由 0.85 降為 0.75：機車半寬校正為 0.37 後，
        /// 3.85+0.85+0.37=5.07 會壓到人行道行人（5.4-0.38=5.02），
        /// 0.75 時外緣 4.97 仍在行人碰撞圓外。</summary>
        public static float ScooterFilterOffset(bool filtering)
        {
            return filtering ? 0.75f : 0f;
        }

        /// <summary>
        /// v74 有效車道偏移（距中心線單側正值）：名義車道＋鑽車
        /// 偏移＋被撞橫移。Place 以 right*(Sign*(Lane+Filter)+Shove)
        /// 定位，故 Shove 換算回單側偏移須乘 Sign。跟車/排隊/重生
        /// 淨空舊版只比名義 Lane，被撞橫移 1.3m 進鄰車道的車輛
        /// 不被後車跟車邏輯看見，後車會直行穿入。
        /// </summary>
        public static float EffectiveLane(float lane, float filter,
                                          float shove, int sign)
        {
            return lane + filter + sign * shove;
        }

        /// <summary>
        /// v74 兩車橫向是否重疊（須跟車）：有效車道差小於半寬和
        /// +0.2m 餘裕。舊版固定門檻 0.6m：汽車(1.9)與被撞橫移至
        /// 2.55 的機車差 0.65m 被判不同車道，但半寬和
        /// 0.93+0.37=1.30m 實際已重疊 0.65m。
        /// 正常汽車/機車車道差 1.95m > 1.50m 不誤跟。
        /// </summary>
        public static bool LaneOverlap(float effLaneA, bool scooterA,
                                       float effLaneB, bool scooterB)
        {
            float sum = CollisionLogic.VehicleHalfW(scooterA)
                      + CollisionLogic.VehicleHalfW(scooterB) + 0.2f;
            return Math.Abs(effLaneA - effLaneB) < sum;
        }

        // ---- v73 整體交通複查修正 ----
        /// <summary>
        /// 號誌接近目標速度：以舒適減速的等減速曲線 sqrt(2·a·gap)
        /// 收速，保證能在停止線前停下。舊線性曲線 cruise·gap/18
        /// 在高速時所需減速超過煞車率，會衝過停止線闖紅燈。
        /// gap 為車頭距停止線（m），&lt;=0.8m 視為已到線停等。
        /// </summary>
        public static float SignalApproachSpeed(int profile, bool scooter,
            float cruise, float gap)
        {
            if (gap <= 0.8f) return 0f;
            float comfort = BrakeRate(profile, scooter) * 0.72f;
            float v = (float)Math.Sqrt(2f * comfort * (gap - 0.8f));
            return Math.Min(cruise, v);
        }

        /// <summary>
        /// 玩家公車擋道時 NPC 目標速度：ahead 為兩車中心沿行進
        /// 方向距離，stopCenterDist 為停等中心距（兩車半長和+
        /// 安全間距），leaderSpeed 為公車沿本車行進方向速度
        /// （同向正、迎面負）。等減速曲線收相對速度至停等點：
        /// target = leader + sqrt(2·a·room)。v73 版漏了 leader，
        /// 公車以 10m/s 行駛時 NPC 平衡點落在中心距約 25m 外
        /// （room=10²/(2·3.12)=16m），永遠跟不上、車流在公車
        /// 後方異常拉開；迎面時 leader 為負，目標更低提早停等。
        /// </summary>
        public static float PlayerBlockTargetSpeed(int profile, bool scooter,
            float cruise, float ahead, float stopCenterDist,
            float leaderSpeed)
        {
            float room = ahead - stopCenterDist;
            if (room <= 0f)
                return Math.Max(0f, Math.Min(cruise, leaderSpeed));
            float comfort = BrakeRate(profile, scooter) * 0.8f;
            float v = leaderSpeed
                      + (float)Math.Sqrt(2f * comfort * room);
            return Math.Max(0f, Math.Min(cruise, v));
        }

        /// <summary>停等玩家公車的中心距：公車半長 + 本車半長
        /// + 1.2m 安全間距（尺寸見 CollisionLogic，v74 校正）。</summary>
        public static float PlayerStopCenterDist(bool scooter)
        {
            return CollisionLogic.BusHalfL
                   + CollisionLogic.VehicleHalfL(scooter) + 1.2f;
        }

        /// <summary>
        /// 重生位置淨空：與同向同車道最近車輛距離須 >= 12m
        /// （避免疊車/貼車憑空出現），與玩家距離須 >= 45m
        /// （避免在視野中央憑空出現）。距離傳絕對值。
        /// </summary>
        public static bool IsSpawnClear(float nearestSameLaneDist,
            float playerDist)
        {
            return nearestSameLaneDist >= 12f && playerDist >= 45f;
        }

        // ---- 行人性格 ----
        public static float WalkSpeed(int profile, float baseSpeed)
        {
            float f = profile == Cautious ? 0.85f
                    : profile == Assertive ? 1.25f : 1f;
            return baseSpeed * f;
        }

        /// <summary>起步穿越前在路緣左右張望的猶豫時間（s）。</summary>
        public static float CurbHesitation(int profile)
        {
            return profile == Cautious ? 1.8f
                 : profile == Assertive ? 0.4f : 1.0f;
        }

        public const int PedContinue = 0;
        public const int PedHurry = 1;
        public const int PedRetreat = 2;

        /// <summary>
        /// 穿越中車輛逼近反應：progress 為穿越進度 0..1，
        /// vehicleEta 為車輛抵達穿越線秒數（無車輛傳大值）。
        /// 剛起步（&lt;0.3）且車輛將至 → 退回路緣；已過半 → 加速；
        /// 中段依性格：謹慎退、積極衝、一般加速。
        /// </summary>
        public static int PedCrossingReaction(int profile, float progress,
                                              float vehicleEta)
        {
            if (vehicleEta > 4.5f) return PedContinue;
            if (progress < 0.3f) return PedRetreat;
            if (progress > 0.55f) return PedHurry;
            return profile == Cautious ? PedRetreat : PedHurry;
        }

        /// <summary>
        /// 行人道避讓（v74 修正）：回傳寫入 Walker.Avoid 的帶號值，
        /// PlaceSidewalk 以 Side*(5.4+Avoid) 定位。靠右通行：
        /// 每人往自己行進方向右側讓，右側在 path 右軸的符號為
        /// Sign，故 Avoid = Side*Sign*量。舊版恆回正值，兩名對向
        /// 行人同側相遇時一起往外移、相對位置不變，仍正面重疊
        /// 穿過彼此。量上限 0.38m：兩人分離 0.76m ≈ 行人寬和
        /// 0.75m（手臂外緣 ±0.375），內側者位置 5.4-0.38=5.02m
        /// 不壓鑽車機車外緣 4.97m。
        /// </summary>
        public static float SidewalkAvoidOffset(float longitudinalGap,
                                                bool oncoming,
                                                float side, int sign)
        {
            if (!oncoming) return 0f;
            float g = Math.Abs(longitudinalGap);
            if (g > 6f) return 0f;
            float amount = 0.38f * (1f - g / 6f);
            return side * sign * amount;
        }

        /// <summary>
        /// v74 人行道行人重生淨空：與同側最近行人距離須 >= 4m，
        /// 避免回收重生與既有行人重疊憑空出現（舊版無檢查）。
        /// </summary>
        public static bool IsPedSpawnClear(float nearestSameSideDist)
        {
            return nearestSameSideDist >= 4f;
        }

        static float Clamp01(float v)
        {
            return v < 0f ? 0f : v > 1f ? 1f : v;
        }
    }
}
