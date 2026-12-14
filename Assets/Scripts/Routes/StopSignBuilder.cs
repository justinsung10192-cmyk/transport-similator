using System.Collections.Generic;
using KaohsiungSim.Content;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.Routes
{
    /// <summary>
    /// 站牌/車站標誌程序生成：公車站牌（桿+牌面+站名，朝向來車方向，行進方向右側站點座標）
    /// 與捷運站標誌（月台邊條+站碼站名牌）。站名用系統動態字型 TextMesh。
    /// 一個方向最多 46 面站牌，逐面生成可接受；銷毀 root 即整組釋放。
    /// v9：公車候車亭（遮棚/座椅/背板/資訊牌/垃圾桶，依站序確定性分完整亭與
    /// 簡易遮棚座椅）與紅線月台座椅，全部寫入依材質分桶的合併 mesh
    /// （整個方向僅多約 6 個 mesh，不逐站新增 GameObject）。
    /// 候車亭位置為程序近似：站牌 local +x 朝路面、-x 為路側後方，亭體沿
    /// 路向（local z）錯開站牌避免遮擋牌面；無人行道寬度/建築淨空資料，
    /// 窄路側可能與建築重疊，誠實標註待實機檢視。
    /// v60 距離串流：合併家具改每 StationFurnitureChunkStops 站一
    /// chunk（每 chunk 每材質一 mesh），逐站站牌/站體與 chunk 由
    /// StopStreamer 依 BuildingTemplateLibrary.StationStreamRadiusFor
    /// （CurrentTier）啟用/停用；目標（玩家載具）由 GameRoot 在
    /// 載具建立後 AttachStreamTarget 注入，未注入前全啟用（安全預設）。
    /// 停用只影響渲染物件，站點資料/乘客/導航不經此路徑。
    /// </summary>
    public static class StopSignBuilder
    {
        sealed class MergedBucket
        {
            public MeshBuilder Builder = new MeshBuilder();
            public Material Material;
            public bool CastShadow;
        }

        /// <summary>root 銷毀時一併銷毀合併 mesh，避免換路線時洩漏。</summary>
        sealed class MergedMeshCleanup : MonoBehaviour
        {
            public Mesh[] Meshes;
            void OnDestroy()
            {
                if (Meshes == null) return;
                foreach (Mesh mesh in Meshes)
                    if (mesh != null) Destroy(mesh);
            }
        }
        public static GameObject Build(RouteDirection direction, TransportMode mode, Transform parent)
        {
            var root = new GameObject("StopSigns_" + direction.Key);
            root.transform.SetParent(parent, false);
            bool isMetro = mode == TransportMode.Metro;
            Color poleColor = isMetro ? new Color(0.75f, 0.15f, 0.18f)
                                      : new Color(0.15f, 0.45f, 0.30f);
            Material poleMat = SimMaterials.Get(poleColor);
            Material boardMat = SimMaterials.Get(new Color(0.96f, 0.96f, 0.94f));

            // v9 合併分桶（候車亭/月台座椅共用）；v60 每
            // StationFurnitureChunkStops 站 flush 一個 chunk，
            // chunk 內任一站進串流半徑即整 chunk 啟用。
            var merged = NewBuckets(boardMat, poleMat);
            var meshes = new List<Mesh>();
            var streamer = root.AddComponent<StopStreamer>();
            streamer.Radius = BuildingTemplateLibrary
                .StationStreamRadiusFor(ContentRegistry.CurrentTier);
            var chunkAnchors = new List<Vector3>();
            int chunkIndex = 0;

            for (int i = 0; i < direction.Stops.Count; i++)
            {
                StopInfo stop = direction.Stops[i];
                // 站牌朝向：面向來車（path 行進方向的反向），駕駛看得到站名
                Vector3 pathPos, forward;
                direction.PointAtDistance(stop.PathDistance, out pathPos, out forward);
                var sign = new GameObject("Stop_" + stop.Seq + "_" + stop.Name);
                sign.transform.SetParent(root.transform, false);
                sign.transform.position = stop.Position;
                if (forward.sqrMagnitude > 0.01f)
                    sign.transform.rotation = Quaternion.LookRotation(-forward, Vector3.up);

                float poleHeight = isMetro ? 3.4f : 2.9f;
                float boardW = isMetro ? 2.6f : 1.5f;
                float boardH = isMetro ? 0.85f : 0.95f;

                var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pole.name = "Pole";
                pole.transform.SetParent(sign.transform, false);
                pole.transform.localPosition = new Vector3(0f, poleHeight * 0.5f, 0f);
                pole.transform.localScale = new Vector3(0.09f, poleHeight * 0.5f, 0.09f);
                DestroyCollider(pole);
                pole.GetComponent<MeshRenderer>().sharedMaterial = poleMat;

                var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
                board.name = "Board";
                board.transform.SetParent(sign.transform, false);
                board.transform.localPosition = new Vector3(0f, poleHeight - boardH * 0.5f, 0f);
                // v29 牌面加厚為不透光實體背板（0.06→0.14m），正反面各貼
                // 標籤且互不穿透（v28 薄牌雙面標籤重疊成亂碼）
                board.transform.localScale = new Vector3(boardW, boardH, 0.14f);
                DestroyCollider(board);
                board.GetComponent<MeshRenderer>().sharedMaterial = boardMat;

                // 牌面色帶（路線色）
                var stripe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                stripe.name = "Stripe";
                stripe.transform.SetParent(sign.transform, false);
                stripe.transform.localPosition =
                    new Vector3(0f, poleHeight - 0.12f, 0.075f);
                stripe.transform.localScale = new Vector3(boardW, 0.2f, 0.02f);
                DestroyCollider(stripe);
                stripe.GetComponent<MeshRenderer>().sharedMaterial = poleMat;

                // v28 背面色帶；v29 背面補站名（見下方雙面標籤）
                var stripeBack = GameObject.CreatePrimitive(PrimitiveType.Cube);
                stripeBack.name = "StripeBack";
                stripeBack.transform.SetParent(sign.transform, false);
                stripeBack.transform.localPosition =
                    new Vector3(0f, poleHeight - 0.12f, -0.075f);
                stripeBack.transform.localScale = new Vector3(boardW, 0.2f, 0.02f);
                DestroyCollider(stripeBack);
                stripeBack.GetComponent<MeshRenderer>().sharedMaterial = poleMat;
                // TextMesh 可讀面為 local -z（v28 截圖實證）：正面（+z 面）
                // 標籤轉 180° 朝 +z 可讀；背面（-z 面）標籤不旋轉朝 -z
                // 可讀。v29 牌厚 0.14m、標籤離牌心 ±0.095m（牌面外 0.025m），
                // 不透光背板隔開兩面，不再穿透重疊。
                AddLabel(sign.transform, stop.DisplayName,
                    new Vector3(0f, poleHeight - boardH * 0.55f, 0.095f),
                    isMetro ? 0.42f : 0.30f, new Color(0.08f, 0.08f, 0.10f), 180f);
                AddLabel(sign.transform, stop.DisplayName,
                    new Vector3(0f, poleHeight - boardH * 0.55f, -0.095f),
                    isMetro ? 0.42f : 0.30f, new Color(0.08f, 0.08f, 0.10f), 0f);
                if (!string.IsNullOrEmpty(stop.NameEn))
                {
                    AddLabel(sign.transform, stop.NameEn,
                        new Vector3(0f, poleHeight - boardH * 0.85f, 0.095f),
                        0.14f, new Color(0.35f, 0.35f, 0.38f), 180f);
                    AddLabel(sign.transform, stop.NameEn,
                        new Vector3(0f, poleHeight - boardH * 0.85f, -0.095f),
                        0.14f, new Color(0.35f, 0.35f, 0.38f), 0f);
                }

                // 合併幾何用世界座標：yaw 與站牌朝向一致
                // （站牌 local +x 朝路面、-x 路側後方、z 沿路向，見類別註解）
                float yaw = forward.sqrMagnitude > 0.01f
                    ? Mathf.Atan2(-forward.x, -forward.z) * Mathf.Rad2Deg : 0f;
                streamer.Register(sign, new[] { stop.Position });
                if (isMetro)
                {
                    BuildMetroStation(sign.transform, stop);
                    BuildMetroBenches(merged, stop.Position, yaw);
                }
                else
                {
                    BuildBusShelter(merged, stop, yaw);
                }
                chunkAnchors.Add(stop.Position);
                bool last = i == direction.Stops.Count - 1;
                if (chunkAnchors.Count >= BuildingTemplateLibrary
                        .StationFurnitureChunkStops || last)
                {
                    FlushChunk(merged, root, meshes, streamer,
                        chunkAnchors.ToArray(), chunkIndex++);
                    merged = NewBuckets(boardMat, poleMat);
                    chunkAnchors.Clear();
                }
            }

            root.AddComponent<MergedMeshCleanup>().Meshes = meshes.ToArray();
            return root;
        }

        static Dictionary<string, MergedBucket> NewBuckets(
            Material boardMat, Material poleMat)
        {
            return new Dictionary<string, MergedBucket>
            {
                { "shelter_frame", new MergedBucket { Material = SimMaterials.Get(new Color(0.28f, 0.36f, 0.34f), false, 0.4f), CastShadow = true } },
                { "shelter_roof", new MergedBucket { Material = SimMaterials.Get(new Color(0.30f, 0.42f, 0.40f), false, 0.35f), CastShadow = true } },
                { "shelter_glass", new MergedBucket { Material = SimMaterials.Get(new Color(0.30f, 0.44f, 0.52f), false, 0.7f) } },
                { "shelter_bench", new MergedBucket { Material = SimMaterials.Get(new Color(0.55f, 0.40f, 0.27f)) } },
                { "shelter_panel", new MergedBucket { Material = boardMat } },
                { "shelter_stripe", new MergedBucket { Material = poleMat } },
            };
        }

        /// <summary>輸出一個家具 chunk（每材質一個 GameObject，
        /// 掛在 chunk root 下供串流整組啟停）。</summary>
        static void FlushChunk(Dictionary<string, MergedBucket> merged,
            GameObject root, List<Mesh> meshes, StopStreamer streamer,
            Vector3[] anchors, int chunkIndex)
        {
            var chunkRoot = new GameObject("StopFurnitureChunk_" + chunkIndex);
            chunkRoot.transform.SetParent(root.transform, false);
            foreach (KeyValuePair<string, MergedBucket> kv in merged)
            {
                Mesh mesh = kv.Value.Builder.Build(
                    "StopFurniture_" + chunkIndex + "_" + kv.Key);
                if (mesh == null) continue;
                meshes.Add(mesh);
                var go = new GameObject(kv.Key);
                go.transform.SetParent(chunkRoot.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = kv.Value.Material;
                renderer.shadowCastingMode = kv.Value.CastShadow
                    ? UnityEngine.Rendering.ShadowCastingMode.On
                    : UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = true;
            }
            streamer.Register(chunkRoot, anchors);
        }

        /// <summary>注入串流目標（玩家載具）；注入後立即刷新一次，
        /// 避免首幀全方向站體同時渲染。</summary>
        public static void AttachStreamTarget(GameObject root,
            Transform target)
        {
            if (root == null) return;
            var streamer = root.GetComponent<StopStreamer>();
            if (streamer == null) return;
            streamer.Target = target;
            streamer.Refresh();
        }

        /// <summary>
        /// v60 站體距離串流：每 0.5s 依目標水平距離啟停逐站
        /// 站牌/站體與家具 chunk。啟用半徑 Radius、停用半徑
        /// Radius+80m 遲滯防邊界閃爍。Target 未注入時不動作
        /// （全啟用安全預設）。僅 SetActive，不銷毀/重建幾何。
        /// </summary>
        public sealed class StopStreamer : MonoBehaviour
        {
            public Transform Target;
            public float Radius = 900f;
            const float HysteresisM = 80f;
            const float IntervalSec = 0.5f;
            readonly List<GameObject> objects = new List<GameObject>();
            readonly List<Vector3[]> anchors = new List<Vector3[]>();
            float nextCheck;

            public void Register(GameObject go, Vector3[] stopPositions)
            {
                objects.Add(go);
                anchors.Add(stopPositions);
            }

            void Update()
            {
                if (Target == null || Time.time < nextCheck) return;
                nextCheck = Time.time + IntervalSec;
                Refresh();
            }

            public void Refresh()
            {
                if (Target == null) return;
                Vector3 p = Target.position;
                float onSq = Radius * Radius;
                float off = Radius + HysteresisM;
                float offSq = off * off;
                for (int i = 0; i < objects.Count; i++)
                {
                    GameObject go = objects[i];
                    if (go == null) continue;
                    float limitSq = go.activeSelf ? offSq : onSq;
                    bool near = false;
                    foreach (Vector3 a in anchors[i])
                    {
                        float dx = a.x - p.x, dz = a.z - p.z;
                        if (dx * dx + dz * dz <= limitSq)
                        {
                            near = true;
                            break;
                        }
                    }
                    if (go.activeSelf != near) go.SetActive(near);
                }
            }
        }

        /// <summary>把站牌 local 座標的盒寫入合併分桶（世界座標）。</summary>
        static void MergedBox(Dictionary<string, MergedBucket> merged, string key,
            Vector3 origin, float yaw, Vector3 localPos, Vector3 size)
        {
            Vector3 center = origin + Quaternion.Euler(0f, yaw, 0f) * localPos;
            merged[key].Builder.AddBox(center, size, yaw);
        }

        /// <summary>
        /// 公車候車亭（近似）：依站序雜湊約 65% 完整亭（遮棚+背/側板+座椅+
        /// 資訊牌），其餘簡易遮棚+座椅；皆附垃圾桶。亭體沿 local z 錯開站牌，
        /// 深度約 2.4m 往路側後方（-x）。
        /// </summary>
        static void BuildBusShelter(Dictionary<string, MergedBucket> merged,
            StopInfo stop, float yaw)
        {
            Vector3 origin = stop.Position;
            bool full = (stop.Seq * 37 + 11) % 100 < 65;
            if (full)
            {
                // v28 亭體整體後移 0.5m（前緣離站牌座標 0.4m），不再侵入
                // 路面/遮擋駕駛視野右下按鈕區；屋頂下加縱橫樑消除浮板感。
                float zc = 3.6f; // 亭中心沿路向錯開，避免遮擋站牌牌面
                foreach (float dz in new[] { -2.6f, 2.6f })
                {
                    MergedBox(merged, "shelter_frame", origin, yaw,
                        new Vector3(-2.65f, 1.25f, zc + dz), new Vector3(0.12f, 2.5f, 0.12f));
                    MergedBox(merged, "shelter_frame", origin, yaw,
                        new Vector3(-0.65f, 1.25f, zc + dz), new Vector3(0.12f, 2.5f, 0.12f));
                    MergedBox(merged, "shelter_frame", origin, yaw,
                        new Vector3(-2.25f, 0.28f, zc + dz * 0.7f), new Vector3(0.42f, 0.56f, 0.10f));
                    // 屋頂橫樑（連接前後柱）
                    MergedBox(merged, "shelter_frame", origin, yaw,
                        new Vector3(-1.65f, 2.48f, zc + dz), new Vector3(2.15f, 0.14f, 0.10f));
                }
                // 屋頂縱樑（前後各一，沿亭長）
                foreach (float bx in new[] { -2.65f, -0.65f })
                    MergedBox(merged, "shelter_frame", origin, yaw,
                        new Vector3(bx, 2.48f, zc), new Vector3(0.10f, 0.14f, 5.6f));
                MergedBox(merged, "shelter_roof", origin, yaw,
                    new Vector3(-1.65f, 2.62f, zc), new Vector3(2.5f, 0.14f, 5.8f));
                MergedBox(merged, "shelter_stripe", origin, yaw,
                    new Vector3(-0.36f, 2.48f, zc), new Vector3(0.08f, 0.28f, 5.8f));
                MergedBox(merged, "shelter_glass", origin, yaw,
                    new Vector3(-2.65f, 1.35f, zc), new Vector3(0.06f, 1.7f, 5.2f));
                MergedBox(merged, "shelter_glass", origin, yaw,
                    new Vector3(-1.65f, 1.35f, zc - 2.6f), new Vector3(2.0f, 1.7f, 0.06f));
                // 玻璃背板上下框條，讓背板讀感成立
                foreach (float gy in new[] { 0.55f, 2.15f })
                    MergedBox(merged, "shelter_frame", origin, yaw,
                        new Vector3(-2.65f, gy, zc), new Vector3(0.09f, 0.09f, 5.2f));
                MergedBox(merged, "shelter_bench", origin, yaw,
                    new Vector3(-2.25f, 0.58f, zc), new Vector3(0.5f, 0.09f, 4.4f));
                MergedBox(merged, "shelter_bench", origin, yaw,
                    new Vector3(-2.52f, 0.95f, zc), new Vector3(0.08f, 0.45f, 4.4f));
                // 資訊牌（亭端、朝路面）
                MergedBox(merged, "shelter_panel", origin, yaw,
                    new Vector3(-1.05f, 1.45f, zc + 2.95f), new Vector3(0.08f, 1.5f, 1.1f));
                MergedBox(merged, "shelter_stripe", origin, yaw,
                    new Vector3(-0.99f, 2.05f, zc + 2.95f), new Vector3(0.04f, 0.3f, 1.1f));
                AddBin(merged, origin, yaw, new Vector3(-0.85f, 0f, zc + 3.4f));
            }
            else
            {
                float zc = 2.2f;
                foreach (float dz in new[] { -1.4f, 1.4f })
                {
                    MergedBox(merged, "shelter_frame", origin, yaw,
                        new Vector3(-1.9f, 1.22f, zc + dz), new Vector3(0.11f, 2.45f, 0.11f));
                    MergedBox(merged, "shelter_frame", origin, yaw,
                        new Vector3(-1.65f, 0.28f, zc + dz * 0.75f), new Vector3(0.4f, 0.56f, 0.1f));
                    MergedBox(merged, "shelter_frame", origin, yaw,
                        new Vector3(-1.25f, 2.36f, zc + dz), new Vector3(1.45f, 0.12f, 0.09f));
                }
                MergedBox(merged, "shelter_roof", origin, yaw,
                    new Vector3(-1.25f, 2.5f, zc), new Vector3(1.7f, 0.12f, 3.4f));
                MergedBox(merged, "shelter_stripe", origin, yaw,
                    new Vector3(-0.36f, 2.38f, zc), new Vector3(0.07f, 0.24f, 3.4f));
                MergedBox(merged, "shelter_bench", origin, yaw,
                    new Vector3(-1.65f, 0.58f, zc), new Vector3(0.45f, 0.09f, 2.6f));
                AddBin(merged, origin, yaw, new Vector3(-0.75f, 0f, zc + 2.1f));
            }
        }

        static void AddBin(Dictionary<string, MergedBucket> merged,
            Vector3 origin, float yaw, Vector3 localPos)
        {
            Vector3 center = origin + Quaternion.Euler(0f, yaw, 0f) * localPos;
            merged["shelter_frame"].Builder.AddCylinder(
                new Vector3(center.x, 0f, center.z), 0.26f, 0.72f, 7);
        }

        /// <summary>紅線月台座椅（近似）：兩側月台各 2 張，靠牆側、避開月台門節奏中心。</summary>
        static void BuildMetroBenches(Dictionary<string, MergedBucket> merged,
            Vector3 origin, float yaw)
        {
            foreach (float side in new[] { -4.8f, 4.8f })
            {
                float benchX = side + (side > 0f ? 1.05f : -1.05f);
                float backX = benchX + (side > 0f ? 0.3f : -0.3f);
                foreach (float z in new[] { -14f, 14f })
                {
                    // 月台面 y=0.9（見 BuildMetroStation），椅面高出約 0.45m
                    MergedBox(merged, "shelter_bench", origin, yaw,
                        new Vector3(benchX, origin.y + 1.35f, z), new Vector3(0.55f, 0.10f, 3.2f));
                    MergedBox(merged, "shelter_bench", origin, yaw,
                        new Vector3(backX, origin.y + 1.75f, z), new Vector3(0.09f, 0.5f, 3.2f));
                    MergedBox(merged, "shelter_frame", origin, yaw,
                        new Vector3(benchX, origin.y + 1.12f, z), new Vector3(0.45f, 0.45f, 0.18f));
                }
            }
        }

        /// <summary>
        /// 紅線車站近似站體：月台+黃色警戒線+月台門+雨棚柱列+懸掛站名牌+出入口。
        /// 站體位置以 OSM 站點節點為中心、沿路線方向延伸 70m（近似，非逐站查證站體）。
        /// 地下站以深色牆面氛圍、高架站以淺色雨棚區分（依站碼粗分，誠實標註）。
        /// </summary>
        static void BuildMetroStation(Transform sign, StopInfo stop)
        {
            // v12 查證：R3-R16 地下、R17-R23/RK1 高架、R24 地面
            bool underground = IsUnderground(stop.StationCode);
            Material platformMat = SimMaterials.Get(new Color(0.80f, 0.80f, 0.78f));
            Material yellowMat = SimMaterials.Get(new Color(0.95f, 0.80f, 0.15f), true);
            Material canopyMat = SimMaterials.Get(underground
                ? new Color(0.32f, 0.33f, 0.36f) : new Color(0.55f, 0.65f, 0.72f));
            Material pillarMat = SimMaterials.Get(new Color(0.60f, 0.62f, 0.65f));
            Material screenMat = SimMaterials.Get(new Color(0.45f, 0.60f, 0.68f),
                false, 0.7f);
            Material redMat = SimMaterials.Get(new Color(0.75f, 0.15f, 0.18f), true);

            // 兩側月台（島式近似：軌道兩側各一座）
            foreach (float side in new[] { -4.8f, 4.8f })
            {
                AddBox(sign, new Vector3(side, 0.45f, 0f),
                    new Vector3(3.2f, 0.9f, 70f), platformMat);
                // 黃色警戒線
                float edgeX = side > 0 ? side - 1.35f : side + 1.35f;
                AddBox(sign, new Vector3(edgeX, 0.92f, 0f),
                    new Vector3(0.45f, 0.04f, 70f), yellowMat);
                // 月台門（半高，留車門缺口節奏）
                for (int k = -4; k <= 4; k++)
                {
                    if (k == 0) continue;
                    AddBox(sign, new Vector3(edgeX, 1.55f, k * 7.5f),
                        new Vector3(0.12f, 1.25f, 5.6f), screenMat);
                }
                // 月台邊白線（警戒黃線外側）
                float whiteX = side > 0 ? side - 1.55f : side + 1.55f;
                AddBox(sign, new Vector3(whiteX, 0.92f, 0f),
                    new Vector3(0.12f, 0.04f, 70f), boardMatWhite());
                // 雨棚/天花 + 柱列
                AddBox(sign, new Vector3(side, 5.6f, 0f),
                    new Vector3(3.8f, 0.25f, 72f), canopyMat);
                for (int k = -3; k <= 3; k++)
                {
                    var pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    pillar.transform.SetParent(sign, false);
                    pillar.transform.localPosition =
                        new Vector3(side + (side > 0 ? 1.6f : -1.6f), 2.8f, k * 11f);
                    pillar.transform.localScale = new Vector3(0.22f, 2.8f, 0.22f);
                    DestroyCollider(pillar);
                    pillar.GetComponent<MeshRenderer>().sharedMaterial = pillarMat;
                }
                if (underground)
                {
                    // 地下站側牆（深色，營造隧道站氛圍）
                    AddBox(sign, new Vector3(side + (side > 0 ? 2.1f : -2.1f), 2.8f, 0f),
                        new Vector3(0.3f, 5.6f, 72f),
                        SimMaterials.Get(new Color(0.38f, 0.40f, 0.44f)));
                    // v28 地下站牆面紅線色帶＋月台上方燈列，破除整片暗牆
                    float wallFaceX = side + (side > 0 ? 1.92f : -1.92f);
                    AddBox(sign, new Vector3(wallFaceX, 3.55f, 0f),
                        new Vector3(0.06f, 0.38f, 72f), redMat);
                    for (int k = -4; k <= 4; k++)
                        AddBox(sign, new Vector3(side, 5.42f, k * 8f),
                            new Vector3(1.1f, 0.07f, 2.6f),
                            SimMaterials.Get(new Color(0.95f, 0.94f, 0.86f), true));
                }
            }
            // 懸掛站名牌（紅底白字，月台上方，字面朝軌道側）
            AddBox(sign, new Vector3(4.8f, 4.3f, 0f),
                new Vector3(0.15f, 0.9f, 7f), redMat);
            AddLabel(sign, stop.DisplayName, new Vector3(4.68f, 4.3f, 0f),
                0.55f, Color.white, 90f);
            // 懸掛吊桿
            foreach (float hz in new[] { -2.8f, 2.8f })
                AddBox(sign, new Vector3(4.8f, 5.1f, hz),
                    new Vector3(0.06f, 0.75f, 0.06f), pillarMat);
            // 出入口小亭（地面層示意）
            AddBox(sign, new Vector3(9.5f, 1.6f, 10f),
                new Vector3(3.4f, 3.2f, 5f),
                SimMaterials.Get(new Color(0.70f, 0.72f, 0.74f)));
            AddBox(sign, new Vector3(9.5f, 3.35f, 10f),
                new Vector3(3.8f, 0.3f, 5.4f), redMat);
        }

        static Material boardMatWhite()
        {
            return SimMaterials.Get(new Color(0.92f, 0.92f, 0.90f));
        }

        static bool IsUnderground(string code)
        {
            if (string.IsNullOrEmpty(code)) return false;
            // 近似粗分（待逐站查證）：R3-R14 地下為主
            string[] underground =
                { "R3", "R4", "R4A", "R5", "R6", "R7", "R8", "R9", "R10", "R11",
                  "R12", "R13", "R14", "R15", "R16" }; // v12 查證 R3-R16 地下
            foreach (string u in underground) if (code == u) return true;
            return false;
        }

        static void AddBox(Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.SetParent(parent, false);
            box.transform.localPosition = pos;
            box.transform.localScale = scale;
            DestroyCollider(box);
            box.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        static void AddLabel(Transform parent, string text, Vector3 localPos,
            float charSize, Color color, float yawDeg = 0f)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = text;
            mesh.font = SimMaterials.UiFont;
            mesh.fontSize = 64;
            mesh.characterSize = charSize * 0.1f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = color;
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null && mesh.font != null)
                renderer.sharedMaterial = SimMaterials.TextMaterial; // v29 深度測試，防穿透
        }

        static void DestroyCollider(GameObject go)
        {
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
        }
    }
}
