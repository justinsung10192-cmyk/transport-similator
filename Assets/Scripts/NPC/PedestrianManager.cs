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
    ///    平行車流相位綠燈（行人綠燈近似）時以約 1.25m/s 穿越約 13m；
    ///    穿越線位置由號誌點推導近似，非逐路口實測斑馬線。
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
        }

        const int SidewalkCount = 6;
        const int CrosserCount = 4;

        RouteDirection direction;
        Transform player;
        readonly List<Walker> walkers = new List<Walker>();
        System.Random rng;
        float playerS, playerSTimer;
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
                    Speed = 1.1f + (float)rng.NextDouble() * 0.5f,
                    Phase = (float)rng.NextDouble() * 6.28f,
                };
                w.Go = BuildPerson(i, w);
                walkers.Add(w);
                PlaceSidewalk(w);
            }
            for (int i = 0; i < CrosserCount; i++)
            {
                var w = new Walker { Crosser = true, WaitTimer = i * 3f,
                                     Speed = 1.25f,
                                     Phase = (float)rng.NextDouble() * 6.28f };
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
            playerSTimer -= dt;
            if (playerSTimer <= 0f)
            {
                playerSTimer = 0.5f;
                playerS = direction.ClosestPathDistance(
                    new Vector2(player.position.x, player.position.z));
            }
            foreach (Walker w in walkers)
            {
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
                        w.S = Mathf.Clamp(playerS
                            + (rng.NextDouble() < 0.7
                                ? 90f + (float)rng.NextDouble() * 140f
                                : -(50f + (float)rng.NextDouble() * 70f)),
                            8f, direction.PathLength - 8f);
                    }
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
            w.DownTimer = 0f;
            w.Go.SetActive(true);
            PlaceSidewalk(w);
            PublishCollision();
            Debug.Log("[CrashTest] test pedestrian id=0 ahead="
                      + aheadM.ToString("0.0")
                      + " lateral=" + lateralM.ToString("0.0"));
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
            pos += right * (w.Side * 5.4f);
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
                // 走完約 13m（10.4s＋2s 緩衝）才起步，避免綠末起步、
                // 穿越中途變紅燈擋在路中。
                float need = Vector3.Distance(w.From, w.To) / w.Speed + 2f;
                if (SignalCycle.GreenRemaining(1 - w.SpotPhase, Time.time) >= need)
                {
                    w.Crossing = true;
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

        void AssignSpot(Walker w)
        {
            // 挑玩家前方 40–160m 內的號誌點（沿 path 距離近似）
            SignalCycle.SignalSpot best = default(SignalCycle.SignalSpot);
            bool found = false;
            float bestScore = float.MaxValue;
            Vector2 pp = new Vector2(player.position.x, player.position.z);
            foreach (SignalCycle.SignalSpot spot in SignalCycle.Spots)
            {
                float d = Vector2.Distance(spot.Pos, pp);
                if (d < 35f || d > 170f) continue;
                float score = Mathf.Abs(d - 90f) + (float)rng.NextDouble() * 30f;
                if (score < bestScore) { bestScore = score; best = spot; found = true; }
            }
            if (!found) { w.WaitTimer = 3f; return; }
            w.SpotPhase = best.Phase;
            // 相位0=東西向臂：穿越方向南北向；相位1 反之（軸向近似）
            Vector3 cross = best.Phase == 0
                ? new Vector3(0f, 0f, rng.NextDouble() < 0.5 ? 1f : -1f)
                : new Vector3(rng.NextDouble() < 0.5 ? 1f : -1f, 0f, 0f);
            Vector3 center = new Vector3(best.Pos.x, 0.20f, best.Pos.y);
            w.From = center - cross * 6.5f;
            w.To = center + cross * 6.5f;
            w.T = 0f;
            w.Crossing = false;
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
