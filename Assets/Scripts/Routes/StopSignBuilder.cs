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

                if (isMetro)
                {
                    // 月台邊條（站體節點近似位置，精細化再做站體）
                    var platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    platform.name = "Platform";
                    platform.transform.SetParent(sign.transform, false);
                    platform.transform.localPosition = new Vector3(2.2f, 0.45f, 0f);
                    platform.transform.localScale = new Vector3(2.6f, 0.9f, 60f);
                    DestroyCollider(platform);
                    platform.GetComponent<MeshRenderer>().sharedMaterial =
                        SimMaterials.Get(new Color(0.80f, 0.80f, 0.78f));
                }
            }
            return root;
        }

        static void AddLabel(Transform parent, string text, Vector3 localPos,
            float charSize, Color color)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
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
