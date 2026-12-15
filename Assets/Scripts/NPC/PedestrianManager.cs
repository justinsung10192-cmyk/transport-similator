using System.Collections.Generic;
using KaohsiungSim.Core;
using KaohsiungSim.MapStreaming;
using KaohsiungSim.Routes;
using UnityEngine;

namespace KaohsiungSim.NPC
{
    /// <summary>
    /// v21 街頭行人（公車模式限定，程序近似人物、非實景人流）：
    /// 1) 人行道行人 6 名：沿 83 路線 path 兩側人行道位置（中心線外 5.4m
    ///    近似）步行，物件池在玩家前後回收，雙腿/雙臂擺動。
    /// 2) 路口穿越行人 4 名：綁定 v20 號誌註冊點，站在路緣等候，
    ///    平行車流相位綠燈（行人綠燈近似）時以約 1.25m/s 穿越；
    ///    v74 穿越線與繪製斑馬線同源（SignalSpot.CrossCenter，
    ///    全寬至兩側人行道），非逐路口實測斑馬線。
    /// v72 起行人性格/路緣張望/公車逼近退回或加速/行人道避讓。
    /// v71 起與玩家公車碰撞（被撞倒地計時後回收）；不與 NPC 車流
    /// 碰撞、不進騎樓；捷運模式不生成。
    /// 暫停（timeScale=0）時同步凍結。
    /// </summary>
    public class PedestrianManager : MonoBehaviour
    {
        sealed class Walker
        {
            public GameObject Go;
            public Transform LegL, LegR, ArmL, ArmR;
            public float S;        // 人行道：path 距離
            public int Sign;       // 步行方向
            public float Side;     // +1/-1 側
            public float Speed;
            public float Phase;
            // 穿越行人
            public bool Crosser;
            public int SpotPhase;
            public Vector3 From, To;
            public float T;        // 0 等候 / 0..1 穿越進度
            public bool Crossing;
            public float WaitTimer;
            public float DownTimer;  // v71 被撞倒地剩餘秒數
            public int Profile;      // v72 行人性格（NpcBehaviorLogic）
            public float Hesitate;   // v72 路緣張望剩餘（-1 未開始）
            public float Avoid;      // v72 行人道避讓橫向偏移（平滑，v74 帶號）
            public bool TestFrozen;  // v72 撞擊自測凍結（不步行/不回收/不避讓）
            public Vector3 SpotCenter; // v74 穿越路口斑馬線中心（去重用）
            public bool HasSpot;
        }

        const int SidewalkCount = 6;
        const int CrosserCount = 4;

        RouteDirection direction;
        Transform player;
        readonly List<Walker> walkers = new List<Walker>();
        System.Random rng;
        float playerS, playerSTimer;
        Vector3 prevPlayerPos; float playerSpeed; // v72 估玩家車速（穿越反應）
        bool logged, crossLogged;

        static readonly Color[] Clothes =
        {
            new Color(0.30f, 0.45f, 0.75f), new Color(0.80f, 0.35f, 0.35f),
            new Color(0.35f, 0.65f, 0.40f), new Color(0.90f, 0.75f, 0.30f),
            new Color(0.55f, 0.40f, 0.70f), new Color(0.85f, 0.85f, 0.85f),
            new Color(0.25f, 0.25f, 0.30f), new Color(0.90f, 0.55f, 0.65f),
            new Color(0.20f, 0.60f, 0.65f), new Color(0.75f, 0.50f, 0.25f),
        };

        public void Initialize(RouteDirection dir, TransportMode mode,
                               Transform playerTransform)
        {
            direction = dir;
            player = playerTransform;
            if (mode != TransportMode.Bus || dir == null || dir.Path.Count < 2)
            {
                Debug.Log("[Pedestrian] 非公車模式，不生成行人");
                return;
            }
            rng = new System.Random(21083);
            playerS = dir.ClosestPathDistance(
                new Vector2(player.position.x, player.position.z));
            float[] offsets = { 35f, 70f, 120f, -40f, -90f, 180f };
            for (int i = 0; i < SidewalkCount; i++)
            {
                var w = new Walker
                {
                    S = playerS + offsets[i],
                    Sign = i % 2 == 0 ? 1 : -1,
                    Side = i % 3 == 0 ? -1f : 1f,
                    Profile = RollProfile(),
                    Speed = 1.1f + (float)rng.NextDouble() * 0.5f,
                    Phase = (float)rng.NextDouble() * 6.28f,
                };
                w.Speed = NpcBehaviorLogic.WalkSpeed(w.Profile, w.Speed);
                w.Go = BuildPerson(i, w);
                walkers.Add(w);
                PlaceSidewalk(w);
            }
            for (int i = 0; i < CrosserCount; i++)
            {
                var w = new Walker { Crosser = true, WaitTimer = i * 3f,
                                     Profile = RollProfile(),
                                     Hesitate = -1f,
                                     Speed = 1.25f,
                                     Phase = (float)rng.NextDouble() * 6.28f };
                w.Speed = NpcBehaviorLogic.WalkSpeed(w.Profile, w.Speed);
                w.Go = BuildPerson(SidewalkCount + i, w);
                w.Go.SetActive(false);
                walkers.Add(w);
            }
            CollisionWorld.OnPedestrianHit = HandlePedestrianHit;
            PublishCollision();
            Debug.Log("[Pedestrian] 行人生成 sidewalk=" + SidewalkCount
                      + " crossers=" + CrosserCount);
        }

        void Update()
        {
            if (walkers.Count == 0 || player == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (dt > 0.001f)
            {
                float inst = Vector3.Distance(player.position, prevPlayerPos) / dt;
                playerSpeed = Mathf.Lerp(playerSpeed, Mathf.Min(inst, 30f), 0.25f);
            }
            prevPlayerPos = player.position;
            playerSTimer -= dt;
            if (playerSTimer <= 0f)
            {
                playerSTimer = 0.5f;
                playerS = direction.ClosestPathDistance(
                    new Vector2(player.position.x, player.position.z));
            }
            foreach (Walker w in walkers)
            {
                if (w.TestFrozen && w.DownTimer <= 0f) continue;
                if (w.DownTimer > 0f)
                {
                    // v71 倒地中：計時結束後起身回收（穿越者離場、
                    // 人行道者由下方範圍檢查回收重生）
                    w.DownTimer -= dt;
                    if (w.DownTimer <= 0f)
                    {
                        if (w.Crosser)
                        {
                            w.Go.SetActive(false);
                            w.Crossing = false;
                            w.T = 0f;
                            w.WaitTimer = 4f + (float)rng.NextDouble() * 8f;
                        }
                        else w.S = playerS - 200f; // 觸發回收重生
                    }
                    continue;
                }
                if (w.Crosser) UpdateCrosser(w, dt);
                else
                {
                    w.S += w.Sign * w.Speed * dt;
                    float rel = w.S - playerS;
                    if (rel > 240f || rel < -140f
                        || w.S < 5f || w.S > direction.PathLength - 5f)
                    {
                        // v74 重生淨空：與同側行人太近就換候選位置
                        // （舊版無檢查，可能與既有行人重疊憑空出現）
                        float candidate = w.S;
                        for (int attempt = 0; attempt < 8; attempt++)
                        {
                            candidate = Mathf.Clamp(playerS
                                + (rng.NextDouble() < 0.7
                                    ? 90f + (float)rng.NextDouble() * 140f
                                    : -(50f + (float)rng.NextDouble() * 70f)),
                                8f, direction.PathLength - 8f);
                            float nearest = float.MaxValue;
                            foreach (Walker o in walkers)
                            {
                                if (o == w || o.Crosser) continue;
                                if (Mathf.Abs(o.Side - w.Side) > 0.1f) continue;
                                nearest = Mathf.Min(nearest,
                                    Mathf.Abs(o.S - candidate));
                            }
                            if (NpcBehaviorLogic.IsPedSpawnClear(nearest))
                                break;
                        }
                        w.S = candidate;
                        w.Avoid = 0f;
                    }
                    // v72 與對向行人接近時橫向讓開；v74 靠右帶號
                    // （舊版恆正值，兩人同向外移仍正面重疊）
                    float avoidTarget = 0f;
                    foreach (Walker o in walkers)
                    {
                        if (o == w || o.Crosser || o.Sign == w.Sign) continue;
                        if (Mathf.Abs(o.Side - w.Side) > 0.1f) continue;
                        float cand = NpcBehaviorLogic.SidewalkAvoidOffset(
                            o.S - w.S, true, w.Side, w.Sign);
                        if (Mathf.Abs(cand) > Mathf.Abs(avoidTarget))
                            avoidTarget = cand;
                    }
                    w.Avoid = Mathf.MoveTowards(w.Avoid, avoidTarget, dt * 0.8f);
                    PlaceSidewalk(w);
                    Swing(w, dt, true);
                }
            }
            PublishCollision();
            if (!logged)
            {
                logged = true;
                Debug.Log("[Pedestrian] 首幀更新 walkers=" + walkers.Count);
            }
        }

        // v71 被公車撞擊：倒地（依車速計時），不做傷害模擬；
        // 低速推擠同樣跌倒短暫停留，避免行人穿車而過。
        void HandlePedestrianHit(int id, Vector3 at, float busSpeedMps)
        {
            if (id < 0 || id >= walkers.Count) return;
            Walker w = walkers[id];
            if (w.DownTimer > 0f || !w.Go.activeSelf) return;
            w.DownTimer = CollisionLogic.PedDownSeconds(busSpeedMps);
            Vector3 pos = w.Go.transform.position;
            pos.y = 0.28f;
            w.Go.transform.position = pos;
            // 繞自身右軸躺倒（近似倒地姿態）
            Vector3 right = w.Go.transform.right;
            w.Go.transform.rotation =
                Quaternion.AngleAxis(86f, right) * w.Go.transform.rotation;
            Swing(w, 0f, false);
            Debug.Log("[Pedestrian] 行人被撞 id=" + id
                      + " busSpeed=" + busSpeedMps.ToString("0.0")
                      + " down=" + w.DownTimer.ToString("0") + "s");
        }

        /// <summary>
        /// v71 撞擊自測（-crashtest 專用，一般玩家不呼叫）：
        /// 把一名人行道行人靜止放在玩家前方 aheadM 公尺、
        /// 中心線右側 lateralM 公尺處（車道內），供自動駕駛
        /// 驗證圓-OBB 碰撞與倒地後果。回傳行人 id。
        /// </summary>
        public int PlaceTestPedestrianAhead(float aheadM, float lateralM)
        {
            if (direction == null || player == null
                || walkers.Count == 0) return -1;
            float ps = direction.ClosestPathDistance(
                new Vector2(player.position.x, player.position.z));
            Walker w = walkers[0];
            w.S = ps + aheadM;
            w.Side = lateralM / 5.4f; // PlaceSidewalk 以 Side*5.4 偏移
            w.Sign = 1;
            w.Speed = 0f;
            w.Avoid = 0f;
            w.TestFrozen = true;
            w.DownTimer = 0f;
            w.Go.SetActive(true);
            PlaceSidewalk(w);
            PublishCollision();
            Vector3 tp = w.Go.transform.position;
            Debug.Log("[CrashTest] test pedestrian id=0 ahead="
                      + aheadM.ToString("0.0")
                      + " lateral=" + lateralM.ToString("0.0")
                      + " pos=(" + tp.x.ToString("0.0") + ","
                      + tp.z.ToString("0.0") + ") bus=("
                      + player.position.x.ToString("0.0") + ","
                      + player.position.z.ToString("0.0") + ")");
            return 0;
        }

        void PublishCollision()
        {
            CollisionWorld.Pedestrians.Clear();
            for (int i = 0; i < walkers.Count; i++)
            {
                Walker w = walkers[i];
                if (!w.Go.activeSelf || w.DownTimer > 0f) continue;
                CollisionWorld.Pedestrians.Add(
                    new CollisionWorld.DynPedestrian
                    {
                        Id = i,
                        Pos = w.Go.transform.position,
                        Crossing = w.Crossing,
                    });
            }
        }

        void PlaceSidewalk(Walker w)
        {
            Vector3 pos, forward;
            direction.PointAtDistance(w.S, out pos, out forward);
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);
            pos += right * (w.Side * (5.4f + w.Avoid));
            pos.y = 0.22f; // 人行道面近似
            w.Go.transform.position = pos;
            Vector3 travel = forward * w.Sign;
            if (travel.sqrMagnitude > 0.01f)
                w.Go.transform.rotation = Quaternion.LookRotation(travel, Vector3.up);
        }

        void UpdateCrosser(Walker w, float dt)
        {
            if (!w.Go.activeSelf)
            {
                w.WaitTimer -= dt;
                if (w.WaitTimer > 0f) return;
                AssignSpot(w);
                return;
            }
            if (!w.Crossing)
            {
                // 平行車流綠燈 ≈ 行人綠燈：穿越方向與號誌臂軸向垂直，
                // 平行相位為另一相位（1-SpotPhase）。剩餘綠燈須足夠
                // 走完全寬（15m 路約 17.4m，步速 1.06–1.56m/s 需
                // 11–16s＋2s 緩衝，綠燈 26s 內可行）才起步，避免
                // 綠末起步、穿越中途變紅燈擋在路中。緩衝 2s 亦涵蓋
                // 路緣張望最長 1.8s。
                float need = Vector3.Distance(w.From, w.To) / w.Speed + 2f;
                bool greenOk = SignalCycle.GreenRemaining(
                    1 - w.SpotPhase, Time.time) >= need;
                // v72 路緣張望猶豫：綠燈足夠後先左右看再起步
                if (greenOk && w.Hesitate < 0f)
                    w.Hesitate = NpcBehaviorLogic.CurbHesitation(w.Profile);
                if (!greenOk) w.Hesitate = -1f;
                if (greenOk && w.Hesitate > 0f)
                {
                    w.Hesitate -= dt;
                    // 張望：頭部左右轉（以身體小幅轉向近似）
                    Vector3 crossDir = (w.To - w.From).normalized;
                    float look = Mathf.Sin(Time.time * 2.2f + w.Phase) * 35f;
                    w.Go.transform.rotation = Quaternion.LookRotation(crossDir, Vector3.up)
                        * Quaternion.Euler(0f, look, 0f);
                    Swing(w, dt, false);
                    return;
                }
                if (greenOk)
                {
                    w.Crossing = true;
                    w.Hesitate = -1f;
                    if (!crossLogged)
                    {
                        crossLogged = true;
                        Debug.Log("[Pedestrian] 路口行人開始穿越（平行相位綠燈）");
                    }
                }
                Swing(w, dt, false);
                return;
            }
            float dist = Vector3.Distance(w.From, w.To);
            // 平行相位轉黃/紅時小跑加速離開路口（近似真人反應）
            float pace = SignalCycle.StateAt(1 - w.SpotPhase, Time.time) == 2
                ? w.Speed : w.Speed * 1.6f;
            // v72 玩家公車逼近反應：剛起步退回路緣、已深入加速通過
            Vector3 cur = Vector3.Lerp(w.From, w.To, w.T);
            float eta = playerSpeed > 2f
                ? Vector3.Distance(player.position, cur) / playerSpeed
                : 99f;
            int react = NpcBehaviorLogic.PedCrossingReaction(
                w.Profile, w.T, eta);
            if (react == NpcBehaviorLogic.PedRetreat)
            {
                w.T -= dt * w.Speed * 1.3f / Mathf.Max(1f, dist);
                if (w.T <= 0f)
                {
                    w.T = 0f;
                    w.Crossing = false;
                    w.Hesitate = -1f;
                    w.Go.transform.position = w.From;
                }
                else
                {
                    w.Go.transform.position = Vector3.Lerp(w.From, w.To, w.T);
                    Vector3 back = (w.From - w.To).normalized;
                    w.Go.transform.rotation =
                        Quaternion.LookRotation(back, Vector3.up);
                    Swing(w, dt, true);
                }
                return;
            }
            if (react == NpcBehaviorLogic.PedHurry) pace *= 1.7f;
            w.T += dt * pace / Mathf.Max(1f, dist);
            if (w.T >= 1f)
            {
                w.Go.SetActive(false);
                w.Crossing = false;
                w.T = 0f;
                w.WaitTimer = 4f + (float)rng.NextDouble() * 8f;
                return;
            }
            w.Go.transform.position = Vector3.Lerp(w.From, w.To, w.T);
            Vector3 dirv = (w.To - w.From).normalized;
            w.Go.transform.rotation = Quaternion.LookRotation(dirv, Vector3.up);
            Swing(w, dt, true);
        }

        int RollProfile()
        {
            double r = rng.NextDouble();
            return r < 0.3 ? NpcBehaviorLogic.Cautious
                 : r < 0.8 ? NpcBehaviorLogic.Normal
                 : NpcBehaviorLogic.Assertive;
        }

        void AssignSpot(Walker w)
        {
            // 挑玩家周邊 35–170m 內的號誌路口臂（v74 以斑馬線
            // 中心計距、偏好玩家前方、排除其他穿越者已佔路口，
            // 舊版多名穿越者可能同點重疊同行）
            SignalCycle.SignalSpot best = default(SignalCycle.SignalSpot);
            bool found = false;
            float bestScore = float.MaxValue;
            Vector2 pp = new Vector2(player.position.x, player.position.z);
            Vector2 pf = new Vector2(player.forward.x, player.forward.z);
            foreach (SignalCycle.SignalSpot spot in SignalCycle.Spots)
            {
                float d = Vector2.Distance(spot.CrossCenter, pp);
                if (d < 35f || d > 170f) continue;
                bool occupied = false;
                foreach (Walker o in walkers)
                {
                    if (o == w || !o.Crosser || !o.HasSpot) continue;
                    if (!o.Go.activeSelf) continue;
                    float dx = o.SpotCenter.x - spot.CrossCenter.x;
                    float dz = o.SpotCenter.z - spot.CrossCenter.y;
                    if (dx * dx + dz * dz < 25f * 25f) { occupied = true; break; }
                }
                if (occupied) continue;
                float score = Mathf.Abs(d - 90f)
                              + (float)rng.NextDouble() * 30f;
                // 玩家後方路口加罰分（穿越發生在視野外屬浪費）
                if (Vector2.Dot(spot.CrossCenter - pp, pf) < 0f)
                    score += 60f;
                if (score < bestScore) { bestScore = score; best = spot; found = true; }
            }
            if (!found) { w.WaitTimer = 3f; return; }
            w.SpotPhase = best.Phase;
            // v74 穿越幾何：沿斑馬線帶中心、垂直路口臂方向，
            // 端點在兩側人行道（半寬+1.2m）。舊版以燈桿（路角）
            // 為中心 ±6.5m 軸向穿越，端點落在車道內與街廓內，
            // 行人走到路中就消失、起點埋在建築裡。
            Vector2 perp = new Vector2(best.Dir.y, -best.Dir.x);
            if (rng.NextDouble() < 0.5) perp = -perp;
            Vector3 cross = new Vector3(perp.x, 0f, perp.y);
            Vector3 center = new Vector3(
                best.CrossCenter.x, 0.20f, best.CrossCenter.y);
            float half = best.HalfWidth + 1.2f;
            w.From = center - cross * half;
            w.To = center + cross * half;
            w.SpotCenter = center;
            w.HasSpot = true;
            w.T = 0f;
            w.Crossing = false;
            w.Hesitate = -1f;
            w.Go.transform.position = w.From;
            w.Go.transform.rotation = Quaternion.LookRotation(cross, Vector3.up);
            w.Go.SetActive(true);
        }

        void Swing(Walker w, float dt, bool walking)
        {
            if (walking) w.Phase += dt * 7f;
            float a = walking ? Mathf.Sin(w.Phase) * 28f : 0f;
            if (w.LegL != null) w.LegL.localRotation = Quaternion.Euler(a, 0f, 0f);
            if (w.LegR != null) w.LegR.localRotation = Quaternion.Euler(-a, 0f, 0f);
            if (w.ArmL != null) w.ArmL.localRotation = Quaternion.Euler(-a * 0.7f, 0f, 0f);
            if (w.ArmR != null) w.ArmR.localRotation = Quaternion.Euler(a * 0.7f, 0f, 0f);
        }

        static GameObject Box(Transform parent, string name, Vector3 pos,
                              Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            go.GetComponent<MeshRenderer>().sharedMaterial =
                SimMaterials.Get(color, false, 0.25f);
            return go;
        }

        GameObject BuildPerson(int index, Walker w)
        {
            var root = new GameObject("Pedestrian" + index);
            root.transform.SetParent(transform, false);
            Color clothes = Clothes[index % Clothes.Length];
            Color pants = new Color(0.22f, 0.24f, 0.32f);
            Color skin = new Color(0.92f, 0.76f, 0.62f);
            Box(root.transform, "Torso", new Vector3(0f, 1.08f, 0f),
                new Vector3(0.42f, 0.62f, 0.26f), clothes);
            LowPolyPrimitives.CreateSphere("Head", root.transform,
                new Vector3(0f, 1.62f, 0f),
                new Vector3(0.32f, 0.36f, 0.34f),
                SimMaterials.Get(skin, false, 0.25f));
            // 頭髮蓋（近似）
            Box(root.transform, "Hair", new Vector3(0f, 1.76f, -0.02f),
                new Vector3(0.34f, 0.14f, 0.36f), new Color(0.12f, 0.10f, 0.09f));
            w.LegL = Limb(root.transform, "LegL", -0.12f, 0.78f, pants, 0.72f);
            w.LegR = Limb(root.transform, "LegR", 0.12f, 0.78f, pants, 0.72f);
            w.ArmL = Limb(root.transform, "ArmL", -0.30f, 1.32f, clothes, 0.58f);
            w.ArmR = Limb(root.transform, "ArmR", 0.30f, 1.32f, clothes, 0.58f);
            if (index % 3 == 0) // 背包（學生/通勤近似）
                Box(root.transform, "Pack", new Vector3(0f, 1.10f, -0.24f),
                    new Vector3(0.34f, 0.46f, 0.16f),
                    new Color(0.20f, 0.35f, 0.65f));
            return root;
        }

        static Transform Limb(Transform parent, string name, float x, float pivotY,
                              Color color, float len)
        {
            var pivot = new GameObject(name + "Pivot");
            pivot.transform.SetParent(parent, false);
            pivot.transform.localPosition = new Vector3(x, pivotY, 0f);
            Box(pivot.transform, name, new Vector3(0f, -len * 0.5f, 0f),
                new Vector3(0.15f, len, 0.17f), color);
            return pivot.transform;
        }
    }
}
