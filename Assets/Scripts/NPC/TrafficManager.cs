using System.Collections.Generic;
using KaohsiungSim.Core;
using KaohsiungSim.Routes;
using UnityEngine;

namespace KaohsiungSim.NPC
{
    /// <summary>
    /// v18 移動車流（公車模式限定）：沿 83 路線 path 的同向/對向汽機車 NPC。
    /// 台灣靠右行駛近似：同向車在中心線右側車道、機車靠右慢車道位置，
    /// 對向車在中心線另一側；車道偏移為固定近似值（path 無路寬資料，
    /// 窄路段可能貼近路緣，誠實標註）。車輛以物件池在玩家前後回收重生，
    /// 同車道跟車減速（前方 14m 內減速保持間距），不與玩家車輛碰撞、
    /// 不停紅綠燈（號誌為靜態模型），屬街景活性近似、非交通流模擬。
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
        bool logged;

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
                    Cruise = 8.5f + (float)rng.NextDouble() * 3.5f,
                    S = playerS + carOffsets[i],
                    Go = BuildCar(i),
                };
                a.Speed = a.Cruise;
                agents.Add(a);
            }
            float[] scooterOffsets = { 28f, 62f, 115f, 175f, -45f, -95f };
            for (int i = 0; i < ScooterCount; i++)
            {
                var a = new Agent
                {
                    Scooter = true,
                    Sign = i % 2 == 0 ? 1 : -1,
                    Lane = 3.1f,
                    Cruise = 7f + (float)rng.NextDouble() * 3f,
                    S = playerS + scooterOffsets[i],
                    Go = BuildScooter(i),
                };
                a.Speed = a.Cruise;
                agents.Add(a);
            }
            foreach (Agent a in agents) Place(a, true);
            Debug.Log("[Traffic] 車流生成 cars=" + CarCount
                      + " scooters=" + ScooterCount + " playerS=" + playerS.ToString("0"));
        }

        void Update()
        {
            if (agents.Count == 0 || player == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            playerSTimer -= dt;
            if (playerSTimer <= 0f)
            {
                playerSTimer = 0.5f;
                playerS = direction.ClosestPathDistance(
                    new Vector2(player.position.x, player.position.z));
            }
            foreach (Agent a in agents)
            {
                // 同向同車道跟車：前方 14m 內有車則減速至對方速度
                float target = a.Cruise;
                foreach (Agent b in agents)
                {
                    if (b == a || b.Sign != a.Sign) continue;
                    if (Mathf.Abs(b.Lane - a.Lane) > 0.6f) continue;
                    float gap = (b.S - a.S) * a.Sign;
                    if (gap > 0f && gap < 14f)
                        target = Mathf.Min(target, b.Speed * Mathf.Clamp01((gap - 5f) / 9f));
                }
                a.Speed = Mathf.MoveTowards(a.Speed, target, dt * 3.5f);
                a.S += a.Sign * a.Speed * dt;

                // 超出玩家前後範圍或抵達路線端點 → 回收重生於另一端
                float rel = a.S - playerS;
                if (rel > AheadRange || rel < -BehindRange
                    || a.S < 5f || a.S > direction.PathLength - 5f)
                    Respawn(a);
                Place(a, false);
            }
            if (!logged)
            {
                logged = true;
                int near = 0;
                foreach (Agent a in agents)
                    if (Mathf.Abs(a.S - playerS) < 150f) near++;
                Debug.Log("[Traffic] 首幀更新 near150m=" + near + "/" + agents.Count);
            }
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
            a.S = Mathf.Clamp(playerS + offset, 8f, direction.PathLength - 8f);
            a.Cruise = a.Scooter
                ? 7f + (float)rng.NextDouble() * 3f
                : 8.5f + (float)rng.NextDouble() * 3.5f;
            a.Speed = a.Cruise;
        }

        void Place(Agent a, bool snap)
        {
            Vector3 pos, forward;
            direction.PointAtDistance(a.S, out pos, out forward);
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);
            // 靠右行駛：同向偏右 +Lane、對向偏左 -Lane（即對向車的右側）
            pos += right * (a.Sign * a.Lane);
            pos.y = 0.14f; // 主要道路路面高（v16 分層）
            Vector3 travel = forward * a.Sign;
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
            Box(root.transform, "TailL", new Vector3(-0.62f, 0.78f, -2.24f),
                new Vector3(0.42f, 0.18f, 0.06f), new Color(0.75f, 0.12f, 0.12f), 0.5f);
            Box(root.transform, "TailR", new Vector3(0.62f, 0.78f, -2.24f),
                new Vector3(0.42f, 0.18f, 0.06f), new Color(0.75f, 0.12f, 0.12f), 0.5f);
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
            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Helmet";
            head.transform.SetParent(root.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.66f, -0.20f);
            head.transform.localScale = new Vector3(0.34f, 0.36f, 0.36f);
            var headCol = head.GetComponent<Collider>();
            if (headCol != null) Object.Destroy(headCol);
            head.GetComponent<MeshRenderer>().sharedMaterial =
                SimMaterials.Get(body, false, 0.5f);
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
