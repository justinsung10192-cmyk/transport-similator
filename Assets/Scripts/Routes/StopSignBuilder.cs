using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.Routes
{
    /// <summary>
    /// 站牌/車站標誌程序生成：公車站牌（桿+牌面+站名，朝向來車方向，行進方向右側站點座標）
    /// 與捷運站標誌（月台邊條+站碼站名牌）。站名用系統動態字型 TextMesh。
    /// 一個方向最多 46 面站牌，逐面生成可接受；銷毀 root 即整組釋放。
    /// </summary>
    public static class StopSignBuilder
    {
        public static GameObject Build(RouteDirection direction, TransportMode mode, Transform parent)
        {
            var root = new GameObject("StopSigns_" + direction.Key);
            root.transform.SetParent(parent, false);
            bool isMetro = mode == TransportMode.Metro;
            Color poleColor = isMetro ? new Color(0.75f, 0.15f, 0.18f)
                                      : new Color(0.15f, 0.45f, 0.30f);
            Material poleMat = SimMaterials.Get(poleColor);
            Material boardMat = SimMaterials.Get(new Color(0.96f, 0.96f, 0.94f));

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
                board.transform.localScale = new Vector3(boardW, boardH, 0.06f);
                DestroyCollider(board);
                board.GetComponent<MeshRenderer>().sharedMaterial = boardMat;

                // 牌面色帶（路線色）
                var stripe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                stripe.name = "Stripe";
                stripe.transform.SetParent(sign.transform, false);
                stripe.transform.localPosition =
                    new Vector3(0f, poleHeight - 0.12f, 0.035f);
                stripe.transform.localScale = new Vector3(boardW, 0.2f, 0.02f);
                DestroyCollider(stripe);
                stripe.GetComponent<MeshRenderer>().sharedMaterial = poleMat;

                AddLabel(sign.transform, stop.DisplayName,
                    new Vector3(0f, poleHeight - boardH * 0.55f, 0.05f),
                    isMetro ? 0.42f : 0.30f, new Color(0.08f, 0.08f, 0.10f));
                if (!string.IsNullOrEmpty(stop.NameEn))
                    AddLabel(sign.transform, stop.NameEn,
                        new Vector3(0f, poleHeight - boardH * 0.85f, 0.05f),
                        0.14f, new Color(0.35f, 0.35f, 0.38f));

                if (isMetro) BuildMetroStation(sign.transform, stop);
            }
            return root;
        }

        /// <summary>
        /// 紅線車站近似站體：月台+黃色警戒線+月台門+雨棚柱列+懸掛站名牌+出入口。
        /// 站體位置以 OSM 站點節點為中心、沿路線方向延伸 70m（近似，非逐站查證站體）。
        /// 地下站以深色牆面氛圍、高架站以淺色雨棚區分（依站碼粗分，誠實標註）。
        /// </summary>
        static void BuildMetroStation(Transform sign, StopInfo stop)
        {
            // 粗分：R3-R14 多為地下、R15 以後多高架/地面（近似，待逐站查證）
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
                }
            }
            // 懸掛站名牌（紅底白字，月台上方）
            AddBox(sign, new Vector3(4.8f, 4.3f, 0f),
                new Vector3(0.15f, 0.9f, 7f), redMat);
            AddLabel(sign, stop.DisplayName, new Vector3(4.68f, 4.3f, 0f),
                0.55f, Color.white, -90f);
            // 出入口小亭（地面層示意）
            AddBox(sign, new Vector3(9.5f, 1.6f, 10f),
                new Vector3(3.4f, 3.2f, 5f),
                SimMaterials.Get(new Color(0.70f, 0.72f, 0.74f)));
            AddBox(sign, new Vector3(9.5f, 3.35f, 10f),
                new Vector3(3.8f, 0.3f, 5.4f), redMat);
        }

        static bool IsUnderground(string code)
        {
            if (string.IsNullOrEmpty(code)) return false;
            // 近似粗分（待逐站查證）：R3-R14 地下為主
            string[] underground =
                { "R3", "R4", "R5", "R6", "R7", "R8", "R9", "R10", "R11",
                  "R12", "R13", "R14" };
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
                renderer.sharedMaterial = mesh.font.material;
        }

        static void DestroyCollider(GameObject go)
        {
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
        }
    }
}
