using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.Vehicles
{
    /// <summary>
    /// 簡易車體程序生成（盒體組合，精細化階段再做真實車型查證與建模）：
    /// 公車：車身/窗帶/車輪（轉動+前輪轉向）/滑動車門/路線牌/駕駛儀表；
    /// 捷運：三節車廂/紅色帶/窗帶/側門（右側開啟動畫）/轉向架。
    /// </summary>
    public static class VehicleModelBuilder
    {
        public sealed class BusModel
        {
            public Transform[] Wheels;
            public Transform[] FrontWheelPivots;
            public Transform DoorPanel;
            float wheelAngle;

            public void UpdateVisual(float speedMps, float steerDeg, float doorAmount, float dt)
            {
                wheelAngle += speedMps / 0.48f * Mathf.Rad2Deg * dt;
                if (Wheels != null)
                    foreach (Transform w in Wheels)
                        w.localRotation = Quaternion.Euler(wheelAngle, 0f, 90f);
                if (FrontWheelPivots != null)
                    foreach (Transform p in FrontWheelPivots)
                        p.localRotation = Quaternion.Euler(0f, steerDeg, 0f);
                if (DoorPanel != null)
                    DoorPanel.localPosition = new Vector3(
                        1.26f, 1.25f, 3.4f - doorAmount * 1.05f);
            }
        }

        public sealed class MetroModel
        {
            public Transform[] TrailingCars;
            public Transform[] DoorPanels; // 所有車廂右側門板

            public void UpdateVisual(float doorAmount)
            {
                if (DoorPanels == null) return;
                foreach (Transform door in DoorPanels)
                {
                    Vector3 p = door.localPosition;
                    // 門板沿車身縱向滑開（localPosition.z 由基準偏移，基準存於 name 無法用，改用 userData 替代：以初始 z 記錄在 scale 外）
                    door.localPosition = new Vector3(p.x, p.y, doorBaseZ[door] + doorAmount * 0.85f);
                }
            }

            internal readonly System.Collections.Generic.Dictionary<Transform, float> doorBaseZ =
                new System.Collections.Generic.Dictionary<Transform, float>();
        }

        static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            DestroyCollider(go);
            go.GetComponent<MeshRenderer>().sharedMaterial = SimMaterials.Get(color);
            return go;
        }

        static void DestroyCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);
        }

        public static BusModel BuildBus(Transform root, string routeLabel)
        {
            var model = new BusModel();
            Color body = new Color(0.92f, 0.55f, 0.18f);      // 幹線公車橘色近似
            Color glass = new Color(0.12f, 0.16f, 0.20f);
            Color trim = new Color(0.20f, 0.20f, 0.22f);

            Box(root, "Body", new Vector3(0f, 1.55f, 0f), new Vector3(2.5f, 2.5f, 11f), body);
            Box(root, "WindowBand", new Vector3(0f, 2.15f, -0.2f), new Vector3(2.54f, 0.95f, 10.2f), glass);
            Box(root, "Windshield", new Vector3(0f, 2.0f, 5.48f), new Vector3(2.3f, 1.3f, 0.06f), glass);
            Box(root, "Skirt", new Vector3(0f, 0.45f, 0f), new Vector3(2.52f, 0.5f, 11.02f), trim);
            Box(root, "RoofAc", new Vector3(0f, 2.92f, -0.5f), new Vector3(1.8f, 0.24f, 6.5f),
                new Color(0.85f, 0.85f, 0.85f));
            // 車尾/車頭細節：後窗、尾燈、頭燈、保險桿、後照鏡、車牌
            Box(root, "RearWindow", new Vector3(0f, 2.15f, -5.52f), new Vector3(2.1f, 0.95f, 0.06f), glass);
            Box(root, "RearBumper", new Vector3(0f, 0.42f, -5.55f), new Vector3(2.5f, 0.45f, 0.12f), trim);
            Box(root, "FrontBumper", new Vector3(0f, 0.42f, 5.55f), new Vector3(2.5f, 0.45f, 0.12f), trim);
            var tail = new Color(0.85f, 0.12f, 0.10f);
            var head = new Color(1f, 0.95f, 0.75f);
            Box(root, "TailL", new Vector3(-0.95f, 1.05f, -5.53f), new Vector3(0.42f, 0.55f, 0.06f), tail);
            Box(root, "TailR", new Vector3(0.95f, 1.05f, -5.53f), new Vector3(0.42f, 0.55f, 0.06f), tail);
            Box(root, "HeadL", new Vector3(-0.95f, 1.05f, 5.53f), new Vector3(0.5f, 0.4f, 0.06f), head);
            Box(root, "HeadR", new Vector3(0.95f, 1.05f, 5.53f), new Vector3(0.5f, 0.4f, 0.06f), head);
            Box(root, "Plate", new Vector3(0f, 0.95f, -5.54f), new Vector3(0.9f, 0.32f, 0.04f),
                new Color(0.95f, 0.95f, 0.92f));
            Box(root, "MirrorArmL", new Vector3(-1.38f, 2.45f, 5.3f), new Vector3(0.3f, 0.06f, 0.06f), trim);
            Box(root, "MirrorArmR", new Vector3(1.38f, 2.45f, 5.3f), new Vector3(0.3f, 0.06f, 0.06f), trim);
            Box(root, "MirrorL", new Vector3(-1.52f, 2.25f, 5.3f), new Vector3(0.08f, 0.55f, 0.3f), trim);
            Box(root, "MirrorR", new Vector3(1.52f, 2.25f, 5.3f), new Vector3(0.08f, 0.55f, 0.3f), trim);
            // 窗柱（窗帶分格）
            for (int i = 0; i < 7; i++)
            {
                float z = -4.2f + i * 1.45f;
                Box(root, "PillarL" + i, new Vector3(-1.28f, 2.15f, z), new Vector3(0.05f, 0.95f, 0.14f), body);
                Box(root, "PillarR" + i, new Vector3(1.28f, 2.15f, z), new Vector3(0.05f, 0.95f, 0.14f), body);
            }
            // 駕駛儀表（第一人稱視角可見，避免空無一物）
            Box(root, "Dashboard", new Vector3(-0.4f, 1.45f, 5.05f), new Vector3(1.9f, 0.35f, 0.6f), trim);

            // 路線牌
            var signGo = new GameObject("RouteSign");
            signGo.transform.SetParent(root, false);
            signGo.transform.localPosition = new Vector3(0f, 2.78f, 5.53f);
            var sign = signGo.AddComponent<TextMesh>();
            sign.text = routeLabel;
            sign.font = SimMaterials.UiFont;
            sign.fontSize = 64;
            sign.characterSize = 0.045f;
            sign.anchor = TextAnchor.MiddleCenter;
            sign.alignment = TextAlignment.Center;
            sign.color = new Color(1f, 0.85f, 0.2f);
            var signRenderer = signGo.GetComponent<MeshRenderer>();
            if (signRenderer != null && sign.font != null)
                signRenderer.sharedMaterial = sign.font.material;

            // 車門（右前，滑動）
            GameObject door = Box(root, "Door", new Vector3(1.26f, 1.25f, 3.4f),
                new Vector3(0.06f, 2.1f, 1.15f), glass);
            model.DoorPanel = door.transform;

            // 車輪
            var wheels = new System.Collections.Generic.List<Transform>();
            var pivots = new System.Collections.Generic.List<Transform>();
            float[,] wheelPos = { { -1.15f, 3.6f }, { 1.15f, 3.6f }, { -1.15f, -3.4f }, { 1.15f, -3.4f } };
            for (int i = 0; i < 4; i++)
            {
                var pivot = new GameObject("WheelPivot" + i);
                pivot.transform.SetParent(root, false);
                pivot.transform.localPosition = new Vector3(wheelPos[i, 0], 0.48f, wheelPos[i, 1]);
                var wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                wheel.name = "Wheel";
                wheel.transform.SetParent(pivot.transform, false);
                wheel.transform.localScale = new Vector3(0.96f, 0.16f, 0.96f);
                wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                DestroyCollider(wheel);
                wheel.GetComponent<MeshRenderer>().sharedMaterial =
                    SimMaterials.Get(new Color(0.08f, 0.08f, 0.08f));
                wheels.Add(wheel.transform);
                if (i < 2) pivots.Add(pivot.transform);
            }
            model.Wheels = wheels.ToArray();
            model.FrontWheelPivots = pivots.ToArray();
            return model;
        }

        public static MetroModel BuildMetro(Transform root)
        {
            var model = new MetroModel();
            var doors = new System.Collections.Generic.List<Transform>();
            BuildMetroCar(root, true, doors, model);
            var trailing = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                var car = new GameObject("MetroCar" + (i + 2));
                // 後車廂置於場景根層，由 MetroController 沿 path 定位
                trailing[i] = car.transform;
                BuildMetroCar(car.transform, false, doors, model);
            }
            model.TrailingCars = trailing;
            model.DoorPanels = doors.ToArray();
            return model;
        }

        static void BuildMetroCar(Transform root, bool isHead,
            System.Collections.Generic.List<Transform> doors, MetroModel model)
        {
            Color body = new Color(0.88f, 0.88f, 0.90f);
            Color red = new Color(0.78f, 0.12f, 0.16f);   // 紅線色帶
            Color glass = new Color(0.12f, 0.16f, 0.20f);
            Color trim = new Color(0.25f, 0.25f, 0.27f);

            Box(root, "Body", new Vector3(0f, 1.95f, 0f), new Vector3(3.1f, 3.1f, 19.5f), body);
            Box(root, "WindowBand", new Vector3(0f, 2.55f, 0f), new Vector3(3.14f, 1.0f, 18.6f), glass);
            Box(root, "Stripe", new Vector3(0f, 1.35f, 0f), new Vector3(3.14f, 0.45f, 19.52f), red);
            Box(root, "Skirt", new Vector3(0f, 0.55f, 0f), new Vector3(2.9f, 0.7f, 19f), trim);
            if (isHead)
            {
                Box(root, "CabGlass", new Vector3(0f, 2.5f, 9.76f), new Vector3(2.7f, 1.2f, 0.06f), glass);
                Box(root, "Console", new Vector3(0f, 1.6f, 9.2f), new Vector3(2.2f, 0.4f, 0.7f), trim);
            }
            // 轉向架
            Box(root, "BogieF", new Vector3(0f, 0.35f, 6.8f), new Vector3(2.2f, 0.7f, 3.2f), trim);
            Box(root, "BogieR", new Vector3(0f, 0.35f, -6.8f), new Vector3(2.2f, 0.7f, 3.2f), trim);
            // 右側車門（月台側，滑開動畫）
            float[] doorZ = { -7.5f, -2.5f, 2.5f, 7.5f };
            foreach (float z in doorZ)
            {
                GameObject door = Box(root, "Door", new Vector3(1.58f, 1.7f, z),
                    new Vector3(0.06f, 2.2f, 1.4f), glass);
                doors.Add(door.transform);
                model.doorBaseZ[door.transform] = z;
            }
        }
    }
}
