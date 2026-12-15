using System.Collections.Generic;
using KaohsiungSim.Core;
using KaohsiungSim.MapStreaming;
using KaohsiungSim.Routes;
using UnityEngine;

namespace KaohsiungSim.NPC
{
    /// <summary>
    /// v18 移動車流（公車模式限定）：沿 83 路線 path 的同向/對向汽機車 NPC。
    /// 台灣靠右行駛近似：同向車在中心線右側車道、機車靠右慢車道位置，
    /// 對向車在中心線另一側；車道偏移為固定近似值（path 無路寬資料，
    /// 窄路段可能貼近路緣，誠實標註）。車輛以物件池在玩家前後回收重生，
    /// 同車道跟車減速（前方 14m 內減速保持間距），v20 起依 v19 動態號誌停等（同軸向相位、停止線近似）並亮煞車燈；
    /// v72 起駕駛性格/期望間距跟車/黃燈決策/綠燈起步波/機車紅燈鑽車。
    /// v71 起與玩家公車 OBB 碰撞（被撞減速/停等/橫移），玩家擋道時
    /// 同車道 NPC 減速停等；仍不轉入橫交道路，屬街景活性近似、非交通流模擬。
    /// 捷運模式不生成（地下/高架段無道路車流）。
    /// </summary>
    public class TrafficManager : MonoBehaviour
    {
        sealed class Agent
        {
            public GameObject Go;
            public float S;          // path 累計距離
            public int Sign;         // +1 同向 / -1 對向
            public float Lane;       // 中心線右側偏移（對向自動鏡像）
            public float Speed;      // 目前速度 m/s
            public float Cruise;     // 巡航速度 m/s
            public bool Scooter;
            public Vector3 Forward;      // v20 行進方向（判號誌相位軸向）
            public Material TailMat;     // v20 獨立尾燈材質（煞車亮起）
            public bool Braking;
            public float Shove;      // v71 被撞橫向位移（m，衰減回車道）
            public float StunTimer;  // v71 被撞停等秒數
            public int Profile;      // v72 駕駛性格（NpcBehaviorLogic）
            public float Filter;     // v72 機車鑽車橫向偏移（平滑）
            public float StartWait;  // v72 綠燈起步反應延遲剩餘
            public bool WasHeld;     // v72 本相位曾因號誌停等
            public bool SnapNext;    // v74 重生後朝向直接吸附（不 slerp）
        }

        const int CarCount = 8;
        const int ScooterCount = 6;
        const float BehindRange = 150f;
        const float AheadRange = 280f;

        RouteDirection direction;
        Transform player;
        readonly List<Agent> agents = new List<Agent>();
        System.Random rng;
        float playerS;
        float playerSTimer;
        Vector3 prevPlayerPos; Vector3 playerVel; // v74 估公車速度（擋道跟隨）
        bool logged;
        int testIsolatedId = -1; // v72 撞擊自測隔離：只保留測試車，其餘車流停用
        // v20 號誌停等：附近號誌投影到 path 的停止線快取（2 秒刷新）
        // v74 Dir 為路口臂方向，只對朝路口接近（行進≈-Dir）的車輛生效
        struct StopLine { public float S; public int Phase; public Vector2 Dir; }
        readonly List<StopLine> stopLines = new List<StopLine>();
        float stopLineTimer;
        bool stopLineLogged;
        bool signalStopLogged;

        static readonly Color[] CarColors =
        {
            new Color(0.85f, 0.85f, 0.87f), new Color(0.16f, 0.17f, 0.21f),
            new Color(0.55f, 0.58f, 0.62f), new Color(0.62f, 0.16f, 0.16f),
            new Color(0.20f, 0.34f, 0.60f), new Color(0.92f, 0.90f, 0.86f),
            new Color(0.85f, 0.62f, 0.10f), // 計程車黃（近似）
            new Color(0.30f, 0.50f, 0.42f),
        };
        static readonly Color[] ScooterColors =
        {
            new Color(0.70f, 0.18f, 0.16f), new Color(0.18f, 0.30f, 0.58f),
            new Color(0.88f, 0.88f, 0.90f), new Color(0.22f, 0.22f, 0.24f),
            new Color(0.85f, 0.55f, 0.15f), new Color(0.35f, 0.55f, 0.35f),
        };

        public void Initialize(RouteDirection dir, TransportMode mode, Transform playerTransform)
        {
            direction = dir;
            player = playerTransform;
            if (mode != TransportMode.Bus || dir == null || dir.Path.Count < 2)
            {
                Debug.Log("[Traffic] 非公車模式，不生成車流");
                return;
            }
            rng = new System.Random(83017);
            prevPlayerPos = player.position;
            playerS = dir.ClosestPathDistance(
                new Vector2(player.position.x, player.position.z));

            // 初始佈置：玩家前方同向/對向皆有車（出發即見車流，非隨機空場）
            float[] carOffsets = { 42f, 85f, 140f, 210f, -60f, -120f, 260f, -200f };
            for (int i = 0; i < CarCount; i++)
            {
                var a = new Agent
                {
                    Scooter = false,
                    Sign = i % 2 == 0 ? 1 : -1,
                    Lane = 1.9f,
                    Profile = RollProfile(),
                    Cruise = (8.5f + (float)rng.NextDouble() * 3.5f),
                    S = playerS + carOffsets[i],
                    Go = BuildCar(i),
                };
                a.Cruise *= NpcBehaviorLogic.CruiseFactor(a.Profile);
                a.Speed = a.Cruise;
                a.TailMat = lastTailMat;
                agents.Add(a);
            }
            float[] scooterOffsets = { 28f, 62f, 115f, 175f, -45f, -95f };
            for (int i = 0; i < ScooterCount; i++)
            {
                var a = new Agent
                {
                    Scooter = true,
                    Sign = i % 2 == 0 ? 1 : -1,
                    // v72 機車慢車道偏移 3.85：舊 3.1 落在公車車體
                    // 範圍內（右車道中心1.9+半寬1.31=邊緣3.21，
                    // v74 半寬校正後機車左緣 3.85-0.37=3.48 淨空0.27），
                    // 並行時 OBB 推擠會把公車持續推離車道
                    Lane = 3.85f,
                    Profile = RollProfile(),
                    Cruise = 7f + (float)rng.NextDouble() * 3f,
                    S = playerS + scooterOffsets[i],
                    Go = BuildScooter(i),
                };
                a.Cruise *= NpcBehaviorLogic.CruiseFactor(a.Profile);
                a.Speed = a.Cruise;
                a.TailMat = lastTailMat;
                agents.Add(a);
            }
            foreach (Agent a in agents) Place(a, true);
            CollisionWorld.OnVehicleHit = HandleVehicleHit;
            PublishCollision();
            Debug.Log("[Traffic] 車流生成 cars=" + CarCount
                      + " scooters=" + ScooterCount + " playerS=" + playerS.ToString("0"));
        }

        void Update()
        {
            if (agents.Count == 0 || player == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (dt > 0.001f)
            {
                Vector3 inst = (player.position - prevPlayerPos) / dt;
                inst.y = 0f;
                if (inst.magnitude > 30f) inst = inst.normalized * 30f;
                playerVel = Vector3.Lerp(playerVel, inst, 0.25f);
            }
            prevPlayerPos = player.position;
            playerSTimer -= dt;
            if (playerSTimer <= 0f)
            {
                playerSTimer = 0.5f;
                playerS = direction.ClosestPathDistance(
                    new Vector2(player.position.x, player.position.z));
            }
            stopLineTimer -= dt;
            if (stopLineTimer <= 0f) { stopLineTimer = 2f; RefreshStopLines(); }
            foreach (Agent a in agents)
            {
                if (testIsolatedId >= 0 && agents.IndexOf(a) != testIsolatedId)
                    continue;
                // 同向同車道跟車：前方 14m 內有車則減速至對方速度
                float target = a.Cruise;
                // v20 依號誌停等：前方 28m 內同軸向相位非綠燈 → 減速停於停止線前
                // （黃燈距線 <8m 視為已無法安全停下、續行；近似駕駛行為）
                int axisPhase = Mathf.Abs(a.Forward.x) >= Mathf.Abs(a.Forward.z) ? 0 : 1;
                int lamp = SignalCycle.StateAt(axisPhase, Time.time);
                bool signalBrake = false;
                float nearestLineGap = float.MaxValue;
                if (lamp != 2)
                {
                    foreach (StopLine line in stopLines)
                    {
                        if (line.Phase != axisPhase) continue;
                        // v74 只對接近該路口臂的車輛生效：行進方向
                        // 須朝路口（≈-Dir）。舊版對面臂的停止線也
                        // 會讓已進入路口的車在路口中央減速。
                        if (a.Forward.x * line.Dir.x
                            + a.Forward.z * line.Dir.y > -0.5f) continue;
                        // v74 gap=車頭距繪製停止線（舊版以燈桿投影
                        // -7m，車頭停在停止線前約 4.4m，隊伍異常後退）
                        float gap = (line.S - a.S) * a.Sign
                                    - CollisionLogic.VehicleHalfL(a.Scooter);
                        if (gap < -1f || gap > 34f) continue;
                        // v72 黃燈依性格決策：能停就停、太近續行
                        if (lamp == 1 && !NpcBehaviorLogic.ShouldStopOnYellow(
                                a.Profile, gap, a.Speed)) continue;
                        if (gap < nearestLineGap) nearestLineGap = gap;
                        // v73 等減速曲線（舊線性曲線高速煞不住衝線）
                        float t = NpcBehaviorLogic.SignalApproachSpeed(
                            a.Profile, a.Scooter, a.Cruise, gap);
                        if (t < target) { target = t; signalBrake = true; }
                    }
                }
                // v72 綠燈起步波：曾停等者依性格+排隊位置延遲起步
                if (signalBrake && a.Speed < 0.6f)
                {
                    int queue = 0;
                    foreach (Agent b in agents)
                    {
                        if (b == a || b.Sign != a.Sign) continue;
                        // v73 只計同車道排隊（慢車道機車不拖慢汽車起步波）
                        // v74 以有效車道橫向重疊判定（被撞橫移者計入）
                        if (!NpcBehaviorLogic.LaneOverlap(
                                EffLane(a), a.Scooter, EffLane(b), b.Scooter))
                            continue;
                        float g = (b.S - a.S) * a.Sign;
                        if (g > 0f && g < 40f && b.Speed < 0.6f) queue++;
                    }
                    a.StartWait = NpcBehaviorLogic.StartDelay(a.Profile, queue);
                    a.WasHeld = true;
                }
                if (lamp == 2 && a.WasHeld)
                {
                    if (a.StartWait > 0f) { a.StartWait -= dt; target = 0f; }
                    else a.WasHeld = false;
                }
                if (signalBrake && a.Speed < 0.6f && !signalStopLogged)
                {
                    signalStopLogged = true;
                    Debug.Log("[Traffic] 號誌停等中（紅/黃燈前停車）phase=" + axisPhase);
                }
                // v71 被撞停等：事故現場暫停，之後自行駛離
                if (a.StunTimer > 0f) { a.StunTimer -= dt; target = 0f; }
                // v71 玩家公車擋在前方同車道 → 減速停等，不穿車而過
                // （以車頭方向投影近似；玩家橫停路中亦會讓同向車停等）
                bool playerBlocking = false;
                {
                    Vector3 toPlayer = player.position - a.Go.transform.position;
                    toPlayer.y = 0f;
                    float ahead = Vector3.Dot(toPlayer, a.Forward);
                    float lateral = Mathf.Abs(toPlayer.x * a.Forward.z
                                              - toPlayer.z * a.Forward.x);
                    // v73 橫向門檻=公車半寬+本車半寬+餘裕；
                    // 偵測距離拉到 34m 並用等減速曲線停在接觸距外
                    // （舊版停等中心距 7m < 接觸距車身重疊）
                    // v74 帶入公車沿本車方向速度，行駛中可跟隨
                    float latLimit = CollisionLogic.BusHalfW
                        + CollisionLogic.VehicleHalfW(a.Scooter) + 0.15f;
                    if (ahead > 3f && ahead < 34f && lateral < latLimit)
                    {
                        playerBlocking = true;
                        float leader = Vector3.Dot(playerVel, a.Forward);
                        target = Mathf.Min(target,
                            NpcBehaviorLogic.PlayerBlockTargetSpeed(
                                a.Profile, a.Scooter, a.Cruise, ahead,
                                NpcBehaviorLogic.PlayerStopCenterDist(a.Scooter),
                                leader));
                    }
                }
                // v72 期望間距跟車（性格/相對速度預判，見 NpcBehaviorLogic）
                foreach (Agent b in agents)
                {
                    if (b == a || b.Sign != a.Sign) continue;
                    // v74 有效車道橫向重疊才跟車（被撞橫移進本車道
                    // 的車輛舊版被忽略，後車直行穿入）
                    if (!NpcBehaviorLogic.LaneOverlap(
                            EffLane(a), a.Scooter, EffLane(b), b.Scooter))
                        continue;
                    float gap = (b.S - a.S) * a.Sign
                                - CollisionLogic.VehicleHalfL(a.Scooter)
                                - CollisionLogic.VehicleHalfL(b.Scooter);
                    // v73 gap<0（車身已重疊）仍停等讓前車拉開，
                    // 舊版 gap<=-1 直接忽略會穿車而過
                    if (gap > -5f && gap < 34f)
                        target = Mathf.Min(target,
                            NpcBehaviorLogic.FollowTargetSpeed(
                                a.Profile, a.Scooter, a.Cruise,
                                Mathf.Max(0f, gap), b.Speed, a.Speed));
                }
                // v72 機車紅燈鑽車：沿車陣外側低速前進至停止線附近
                bool filtering = false;
                if (a.Scooter && lamp != 2 && signalBrake
                    && a.StunTimer <= 0f && !playerBlocking
                    && nearestLineGap < float.MaxValue)
                {
                    float trafficSpeed = float.MaxValue;
                    foreach (Agent b in agents)
                    {
                        if (b == a || b.Sign != a.Sign || b.Scooter) continue;
                        float g = (b.S - a.S) * a.Sign;
                        if (g > -4f && g < 30f)
                            trafficSpeed = Mathf.Min(trafficSpeed, b.Speed);
                    }
                    if (trafficSpeed == float.MaxValue) trafficSpeed = 0f;
                    float fs = NpcBehaviorLogic.ScooterFilterSpeed(
                        nearestLineGap, trafficSpeed, a.Speed);
                    if (fs > target) { target = fs; filtering = true; }
                }
                a.Filter = Mathf.MoveTowards(a.Filter,
                    NpcBehaviorLogic.ScooterFilterOffset(filtering), dt * 0.8f);
                bool braking = target < a.Speed - 0.4f || (signalBrake && a.Speed < 0.6f);
                if (braking != a.Braking && a.TailMat != null)
                {
                    a.Braking = braking;
                    Color c = braking ? new Color(1f, 0.10f, 0.08f)
                                      : new Color(0.55f, 0.10f, 0.10f);
                    if (a.TailMat.HasProperty("_BaseColor")) a.TailMat.SetColor("_BaseColor", c);
                    if (a.TailMat.HasProperty("_Color")) a.TailMat.SetColor("_Color", c);
                }
                float rate = target > a.Speed
                    ? NpcBehaviorLogic.AccelRate(a.Profile, a.Scooter)
                    : NpcBehaviorLogic.BrakeRate(a.Profile, a.Scooter);
                a.Speed = Mathf.MoveTowards(a.Speed, target, dt * rate);
                a.S += a.Sign * a.Speed * dt;

                // 超出玩家前後範圍或抵達路線端點 → 回收重生於另一端
                float rel = a.S - playerS;
                if (rel > AheadRange || rel < -BehindRange
                    || a.S < 5f || a.S > direction.PathLength - 5f)
                    Respawn(a);
                a.Shove = Mathf.MoveTowards(a.Shove, 0f, dt * 0.35f);
                Place(a, a.SnapNext);
                a.SnapNext = false;
            }
            PublishCollision();
            if (!logged)
            {
                logged = true;
                int near = 0;
                foreach (Agent a in agents)
                    if (Mathf.Abs(a.S - playerS) < 150f) near++;
                Debug.Log("[Traffic] 首幀更新 near150m=" + near + "/" + agents.Count);
            }
        }

        // v71 玩家撞擊後果：依分級減速/停等，橫向被推開後緩慢回車道
        void HandleVehicleHit(int id, float pushX, float pushZ, int severity)
        {
            if (id < 0 || id >= agents.Count) return;
            Agent a = agents[id];
            a.Speed = CollisionLogic.NpcSpeedAfterHit(a.Speed, severity);
            a.StunTimer = Mathf.Max(a.StunTimer,
                CollisionLogic.NpcStunSeconds(severity));
            // 推擠方向（由公車指向本車）投影到 path 右側軸
            Vector3 fwd = a.Forward * a.Sign;
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            float lateral = pushX * right.x + pushZ * right.z;
            a.Shove = Mathf.Clamp(a.Shove + lateral * 0.45f, -1.3f, 1.3f);
            Debug.Log("[Traffic] 車輛被撞 id=" + id + " severity=" + severity
                      + " scooter=" + a.Scooter);
        }

        /// <summary>
        /// v71 撞擊自測（-crashtest 專用，一般玩家不呼叫）：
        /// 把一輛同向汽車停在玩家前方 aheadM 公尺的同車道，
        /// 供自動駕駛追撞驗證 OBB 碰撞/分級/後果。回傳車輛 id。
        /// </summary>
        public int PlaceTestVehicleAhead(float aheadM)
        {
            if (direction == null || player == null) return -1;
            float ps = direction.ClosestPathDistance(
                new Vector2(player.position.x, player.position.z));
            for (int i = 0; i < agents.Count; i++)
            {
                Agent a = agents[i];
                if (a.Scooter || a.Sign <= 0) continue;
                a.S = ps + aheadM;
                a.Speed = 0f;
                a.Cruise = 0f; // 自測期間保持停等（模擬前方塞車）
                a.Shove = 0f;
                a.StunTimer = 0f;
                // v72 自測隔離：其餘 NPC 車流停用隱藏，避免隨機
                // 車流（鑽車/停等）干擾碰撞驗證的確定性
                testIsolatedId = i;
                for (int j = 0; j < agents.Count; j++)
                    if (j != i) agents[j].Go.SetActive(false);
                Place(a, true);
                PublishCollision();
                Debug.Log("[CrashTest] test vehicle id=" + i
                          + " ahead=" + aheadM.ToString("0.0"));
                return i;
            }
            return -1;
        }

        void PublishCollision()
        {
            CollisionWorld.Vehicles.Clear();
            for (int i = 0; i < agents.Count; i++)
            {
                if (testIsolatedId >= 0 && i != testIsolatedId) continue;
                Agent a = agents[i];
                Vector3 pos = a.Go.transform.position;
                float heading = Mathf.Atan2(a.Forward.x, a.Forward.z)
                                * Mathf.Rad2Deg;
                CollisionWorld.Vehicles.Add(new CollisionWorld.DynVehicle
                {
                    Id = i,
                    Pos = pos,
                    Vel = a.Forward * a.Speed,
                    HeadingDeg = heading,
                    HalfW = CollisionLogic.VehicleHalfW(a.Scooter),
                    HalfL = CollisionLogic.VehicleHalfL(a.Scooter),
                    Scooter = a.Scooter,
                });
            }
        }

        void RefreshStopLines()
        {
            stopLines.Clear();
            Vector2 pp = new Vector2(player.position.x, player.position.z);
            foreach (SignalCycle.SignalSpot spot in SignalCycle.Spots)
            {
                if (Vector2.Distance(spot.StopPos, pp) > 350f) continue;
                // v74 以繪製停止線中心投影（舊版燈桿在路角，投影
                // 縱向差 1.1m 且橫向偏半寬+0.9，停止位置不準）
                float s = direction.ClosestPathDistance(spot.StopPos);
                Vector3 pos, fwd;
                direction.PointAtDistance(s, out pos, out fwd);
                // 停止線離路線 >18m 多半是平行街道，不納入（避免誤停）
                if (Vector2.Distance(spot.StopPos,
                        new Vector2(pos.x, pos.z)) > 18f) continue;
                stopLines.Add(new StopLine
                { S = s, Phase = spot.Phase, Dir = spot.Dir });
            }
            if (!stopLineLogged && stopLines.Count > 0)
            {
                stopLineLogged = true;
                Debug.Log("[Traffic] 號誌停止線快取 lines=" + stopLines.Count
                          + " registered=" + SignalCycle.Spots.Count);
            }
        }

        int RollProfile()
        {
            double r = rng.NextDouble();
            return r < 0.3 ? NpcBehaviorLogic.Cautious
                 : r < 0.8 ? NpcBehaviorLogic.Normal
                 : NpcBehaviorLogic.Assertive;
        }

        void Respawn(Agent a)
        {
            // 同向車多在前方重生（玩家追上/被超車感）、對向車在前方迎面而來；
            // 少數在後方重生形成超車。避開玩家 30m 內避免憑空出現於視野中央。
            float roll = (float)rng.NextDouble();
            float offset;
            if (a.Sign > 0)
                offset = roll < 0.75f
                    ? 120f + (float)rng.NextDouble() * 140f
                    : -(60f + (float)rng.NextDouble() * 70f);
            else
                offset = roll < 0.85f
                    ? 140f + (float)rng.NextDouble() * 130f
                    : -(70f + (float)rng.NextDouble() * 60f);
            // v73 重生淨空：候選位置與同向同車道車輛/玩家太近就
            // 沿行進方向逐步挪移（舊版無檢查會疊車憑空出現）
            float candidate = playerS + offset;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float clamped = Mathf.Clamp(candidate, 8f,
                    direction.PathLength - 8f);
                float nearest = float.MaxValue;
                foreach (Agent b in agents)
                {
                    if (b == a || b.Sign != a.Sign) continue;
                    if (!NpcBehaviorLogic.LaneOverlap(
                            a.Lane, a.Scooter, EffLane(b), b.Scooter))
                        continue;
                    nearest = Mathf.Min(nearest, Mathf.Abs(b.S - clamped));
                }
                if (NpcBehaviorLogic.IsSpawnClear(nearest,
                        Mathf.Abs(clamped - playerS)))
                { candidate = clamped; break; }
                candidate += a.Sign * 18f;
                if (attempt == 9) candidate = clamped;
            }
            a.S = Mathf.Clamp(candidate, 8f, direction.PathLength - 8f);
            a.Profile = RollProfile();
            a.Cruise = (a.Scooter
                ? 7f + (float)rng.NextDouble() * 3f
                : 8.5f + (float)rng.NextDouble() * 3.5f)
                * NpcBehaviorLogic.CruiseFactor(a.Profile);
            a.Speed = a.Cruise;
            // v74 重生重置事故/行為殘留狀態：舊版 Shove/StunTimer
            // 未清，被撞車輛回收後在新位置帶著橫移/停等憑空出現；
            // 朝向吸附避免傳送後 slerp 期間車身斜置
            a.Filter = 0f; a.WasHeld = false; a.StartWait = 0f;
            a.Shove = 0f; a.StunTimer = 0f; a.SnapNext = true;
            if (a.Braking && a.TailMat != null)
            {
                a.Braking = false;
                Color c = new Color(0.55f, 0.10f, 0.10f);
                if (a.TailMat.HasProperty("_BaseColor"))
                    a.TailMat.SetColor("_BaseColor", c);
                if (a.TailMat.HasProperty("_Color"))
                    a.TailMat.SetColor("_Color", c);
            }
        }

        static float EffLane(Agent a)
        {
            return NpcBehaviorLogic.EffectiveLane(
                a.Lane, a.Filter, a.Shove, a.Sign);
        }

        void Place(Agent a, bool snap)
        {
            Vector3 pos, forward;
            direction.PointAtDistance(a.S, out pos, out forward);
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);
            // 靠右行駛：同向偏右 +Lane、對向偏左 -Lane（即對向車的右側）
            pos += right * (a.Sign * (a.Lane + a.Filter) + a.Shove);
            pos.y = 0.14f; // 主要道路路面高（v16 分層）
            Vector3 travel = forward * a.Sign;
            a.Forward = travel;
            a.Go.transform.position = pos;
            Quaternion rot = Quaternion.LookRotation(travel, Vector3.up);
            a.Go.transform.rotation = snap
                ? rot
                : Quaternion.Slerp(a.Go.transform.rotation, rot,
                    Mathf.Min(1f, Time.deltaTime * 6f));
        }

        static GameObject Box(Transform parent, string name, Vector3 pos,
            Vector3 size, Color color, float smoothness = 0.4f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            go.GetComponent<MeshRenderer>().sharedMaterial =
                SimMaterials.Get(color, false, smoothness);
            return go;
        }

        Material lastTailMat; // 建車時產生的尾燈材質（Initialize 隨即取走）

        GameObject BuildCar(int index)
        {
            var root = new GameObject("TrafficCar" + index);
            root.transform.SetParent(transform, false);
            Color body = CarColors[index % CarColors.Length];
            var glass = new Color(0.14f, 0.20f, 0.26f);
            var dark = new Color(0.09f, 0.09f, 0.10f);
            Box(root.transform, "Body", new Vector3(0f, 0.58f, 0f),
                new Vector3(1.78f, 0.62f, 4.45f), body, 0.55f);
            Box(root.transform, "Cabin", new Vector3(0f, 1.10f, -0.15f),
                new Vector3(1.62f, 0.52f, 2.35f), glass, 0.6f);
            Box(root.transform, "Roof", new Vector3(0f, 1.40f, -0.15f),
                new Vector3(1.66f, 0.10f, 2.45f), body, 0.55f);
            Box(root.transform, "HeadL", new Vector3(-0.62f, 0.72f, 2.24f),
                new Vector3(0.42f, 0.20f, 0.06f), new Color(0.95f, 0.92f, 0.75f), 0.5f);
            Box(root.transform, "HeadR", new Vector3(0.62f, 0.72f, 2.24f),
                new Vector3(0.42f, 0.20f, 0.06f), new Color(0.95f, 0.92f, 0.75f), 0.5f);
            var tailMat = new Material(SimMaterials.Get(
                new Color(0.55f, 0.10f, 0.10f), false, 0.5f));
            lastTailMat = tailMat;
            foreach (float dx in new[] { -0.62f, 0.62f })
            {
                var tail = Box(root.transform, "Tail", new Vector3(dx, 0.78f, -2.24f),
                    new Vector3(0.42f, 0.18f, 0.06f), new Color(0.55f, 0.10f, 0.10f), 0.5f);
                tail.GetComponent<MeshRenderer>().sharedMaterial = tailMat;
            }
            foreach (float dz in new[] { -1.45f, 1.45f })
                foreach (float dx in new[] { -0.82f, 0.82f })
                    Box(root.transform, "Wheel", new Vector3(dx, 0.32f, dz),
                        new Vector3(0.22f, 0.64f, 0.64f), dark, 0.3f);
            return root;
        }

        GameObject BuildScooter(int index)
        {
            var root = new GameObject("TrafficScooter" + index);
            root.transform.SetParent(transform, false);
            Color body = ScooterColors[index % ScooterColors.Length];
            var dark = new Color(0.12f, 0.12f, 0.13f);
            // 車身：踏板+座墊+前斜板（台灣速克達近似）
            Box(root.transform, "Floor", new Vector3(0f, 0.32f, 0.15f),
                new Vector3(0.40f, 0.14f, 0.85f), body, 0.45f);
            Box(root.transform, "Seat", new Vector3(0f, 0.78f, -0.35f),
                new Vector3(0.42f, 0.18f, 0.80f), dark, 0.3f);
            Box(root.transform, "RearBody", new Vector3(0f, 0.55f, -0.45f),
                new Vector3(0.44f, 0.42f, 0.75f), body, 0.45f);
            var sTailMat = new Material(SimMaterials.Get(
                new Color(0.55f, 0.10f, 0.10f), false, 0.5f));
            lastTailMat = sTailMat;
            var sTail = Box(root.transform, "Tail", new Vector3(0f, 0.72f, -0.84f),
                new Vector3(0.26f, 0.14f, 0.06f), new Color(0.55f, 0.10f, 0.10f), 0.5f);
            sTail.GetComponent<MeshRenderer>().sharedMaterial = sTailMat;
            var shield = Box(root.transform, "Shield", new Vector3(0f, 0.72f, 0.62f),
                new Vector3(0.46f, 0.75f, 0.14f), body, 0.45f);
            shield.transform.localRotation = Quaternion.Euler(-14f, 0f, 0f);
            Box(root.transform, "WheelF", new Vector3(0f, 0.26f, 0.72f),
                new Vector3(0.12f, 0.52f, 0.52f), dark, 0.3f);
            Box(root.transform, "WheelR", new Vector3(0f, 0.26f, -0.72f),
                new Vector3(0.12f, 0.52f, 0.52f), dark, 0.3f);
            // 騎士：軀幹+安全帽頭+手臂（程序近似人物）
            Color jacket = ScooterColors[(index + 3) % ScooterColors.Length];
            var torso = Box(root.transform, "RiderTorso", new Vector3(0f, 1.18f, -0.28f),
                new Vector3(0.44f, 0.62f, 0.28f), jacket, 0.25f);
            torso.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
            LowPolyPrimitives.CreateSphere("Helmet", root.transform,
                new Vector3(0f, 1.66f, -0.20f),
                new Vector3(0.34f, 0.36f, 0.36f),
                SimMaterials.Get(body, false, 0.5f));
            foreach (float dx in new[] { -0.30f, 0.30f })
            {
                var arm = Box(root.transform, "Arm", new Vector3(dx, 1.22f, 0.12f),
                    new Vector3(0.13f, 0.13f, 0.72f), jacket, 0.25f);
                arm.transform.localRotation = Quaternion.Euler(18f, 0f, 0f);
                Box(root.transform, "Leg", new Vector3(dx * 0.75f, 0.62f, 0.05f),
                    new Vector3(0.16f, 0.55f, 0.20f), dark, 0.25f);
            }
            return root;
        }
    }
}
