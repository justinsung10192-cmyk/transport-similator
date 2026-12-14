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
            internal readonly System.Collections.Generic.List<Renderer> exterior =
                new System.Collections.Generic.List<Renderer>();
            internal GameObject interior;
            internal Renderer signalL, signalR;
            internal Renderer headGlowL, headGlowR; // v32 車燈光暈
            internal Transform wiperL, wiperR;      // v32 車內雨刷
            float wiperPhase;
            internal Transform ramp;
            internal float rampTimer = -1f;
            internal TextMesh ledText;
            public void PlayRamp() { rampTimer = 0f; }
            public void SetLedText(string text)
            { if (ledText != null && ledText.text != text) ledText.text = text; }
            public void SetDriverView(bool driver)
            {
                foreach (Renderer r in exterior) if (r != null) r.enabled = !driver;
                if (interior != null) interior.SetActive(driver);
            }

            public void UpdateVisual(float speedMps, float steerDeg, float doorAmount, float dt,
                int turnSignal = 0, bool hazard = false,
                bool headlights = false, bool wipers = false)
            {
                bool blink = (Time.time % 0.9f) < 0.5f;
                // v32 雙黃燈：左右同時閃爍（優先於方向燈）
                if (signalL != null)
                    signalL.enabled = blink && (hazard || turnSignal < 0);
                if (signalR != null)
                    signalR.enabled = blink && (hazard || turnSignal > 0);
                if (headGlowL != null) headGlowL.enabled = headlights;
                if (headGlowR != null) headGlowR.enabled = headlights;
                // v32 雨刷：車內擋風玻璃下緣雙刷同步擺動（約 1.1 秒一週期）
                if (wipers) wiperPhase += dt * 5.7f;
                float wiperAngle = wipers
                    ? -84f + Mathf.Abs(Mathf.Sin(wiperPhase)) * 72f : -84f;
                if (wiperL != null)
                    wiperL.localRotation = Quaternion.Euler(0f, 0f, wiperAngle);
                if (wiperR != null)
                    wiperR.localRotation = Quaternion.Euler(0f, 0f, wiperAngle);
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
                // v13 輪椅斜坡板動畫：放下(1.2s)→停留→收起，總約 6s
                if (ramp != null && rampTimer >= 0f)
                {
                    rampTimer += dt;
                    float t = rampTimer;
                    float deploy = t < 1.2f ? t / 1.2f
                                 : t < 4.8f ? 1f
                                 : Mathf.Max(0f, 1f - (t - 4.8f) / 1.2f);
                    if (t >= 6f) { rampTimer = -1f; deploy = 0f; }
                    ramp.localPosition = new Vector3(
                        1.30f + deploy * 0.85f, 0.72f - deploy * 0.34f, 3.4f);
                    ramp.localRotation = Quaternion.Euler(
                        0f, 0f, -deploy * 22f);
                    ramp.gameObject.SetActive(deploy > 0.01f);
                }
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
            internal readonly System.Collections.Generic.List<Renderer> exterior =
                new System.Collections.Generic.List<Renderer>();
            internal GameObject interior;
            internal GameObject tunnelShell;
            internal TextMesh ledText;
            public void SetLedText(string text)
            { if (ledText != null && ledText.text != text) ledText.text = text; }
            public void SetDriverView(bool driver)
            {
                foreach (Renderer r in exterior) if (r != null) r.enabled = !driver;
                if (interior != null) interior.SetActive(driver);
            }
            public void SetUnderground(bool underground)
            { if (tunnelShell != null) tunnelShell.SetActive(underground); }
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
            // v21 車頂冷氣格柵（橫向散熱片，讓車頂讀感為冷氣機組而非白板）
            for (int i = 0; i < 9; i++)
                Box(root, "RoofAcSlat" + i, new Vector3(0f, 3.05f, -3.3f + i * 0.7f),
                    new Vector3(1.6f, 0.03f, 0.18f), new Color(0.45f, 0.47f, 0.50f));
            // v24 冷氣機組細節：兩具圓形散熱風扇（深色圓盤+十字護網近似，
            // 台灣市區公車車頂冷氣常見雙風扇配置）與兩側通風口長條。
            foreach (float fz in new[] { 1.35f, -2.35f })
            {
                var fan = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                fan.name = "RoofAcFan";
                fan.transform.SetParent(root, false);
                fan.transform.localPosition = new Vector3(0f, 3.06f, fz);
                fan.transform.localScale = new Vector3(1.05f, 0.025f, 1.05f);
                DestroyCollider(fan);
                fan.GetComponent<MeshRenderer>().sharedMaterial =
                    SimMaterials.Get(new Color(0.16f, 0.17f, 0.19f));
                Box(root, "RoofAcFanBarA", new Vector3(0f, 3.085f, fz),
                    new Vector3(1.0f, 0.012f, 0.07f), new Color(0.55f, 0.57f, 0.60f));
                Box(root, "RoofAcFanBarB", new Vector3(0f, 3.085f, fz),
                    new Vector3(0.07f, 0.012f, 1.0f), new Color(0.55f, 0.57f, 0.60f));
            }
            Box(root, "RoofAcVentL", new Vector3(-0.91f, 2.92f, -0.5f),
                new Vector3(0.03f, 0.14f, 5.6f), new Color(0.30f, 0.31f, 0.34f));
            Box(root, "RoofAcVentR", new Vector3(0.91f, 2.92f, -0.5f),
                new Vector3(0.03f, 0.14f, 5.6f), new Color(0.30f, 0.31f, 0.34f));
            // v24 車側下緣防擦條與左側油箱蓋（程序近似位置）
            Box(root, "RubRailL", new Vector3(-1.27f, 0.78f, 0f),
                new Vector3(0.04f, 0.10f, 10.4f), trim);
            Box(root, "RubRailR", new Vector3(1.27f, 0.78f, 0f),
                new Vector3(0.04f, 0.10f, 10.4f), trim);
            Box(root, "FuelFlap", new Vector3(-1.27f, 1.05f, -2.2f),
                new Vector3(0.03f, 0.42f, 0.55f), new Color(0.80f, 0.47f, 0.15f));
            // v24 車尾路線牌底座（後窗上方黑框，文字與車頭牌同 routeLabel）
            Box(root, "RearSignBox", new Vector3(0f, 2.72f, -5.53f),
                new Vector3(1.15f, 0.34f, 0.05f), new Color(0.08f, 0.08f, 0.10f));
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
            // v32 車燈光暈（開啟車燈時顯示，近似光束亮面、非真實照明）
            GameObject glowL = Box(root, "HeadGlowL", new Vector3(-0.95f, 1.05f, 5.62f),
                new Vector3(0.62f, 0.5f, 0.04f), new Color(1f, 0.98f, 0.80f));
            GameObject glowR = Box(root, "HeadGlowR", new Vector3(0.95f, 1.05f, 5.62f),
                new Vector3(0.62f, 0.5f, 0.04f), new Color(1f, 0.98f, 0.80f));
            model.headGlowL = glowL.GetComponent<MeshRenderer>();
            model.headGlowR = glowR.GetComponent<MeshRenderer>();
            model.headGlowL.enabled = false; model.headGlowR.enabled = false;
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
            // v12 車體細節：側腰線、雨刷、水箱護罩、門框、輪拱、側路線牌
            var stripe = new Color(0.98f, 0.85f, 0.25f);
            Box(root, "StripeL", new Vector3(-1.27f, 1.62f, 0f), new Vector3(0.04f, 0.22f, 10.6f), stripe);
            Box(root, "StripeR", new Vector3(1.27f, 1.62f, 0f), new Vector3(0.04f, 0.22f, 10.6f), stripe);
            Box(root, "Grille", new Vector3(0f, 0.95f, 5.53f), new Vector3(1.5f, 0.35f, 0.05f), trim);
            Box(root, "WiperL", new Vector3(-0.55f, 1.75f, 5.53f), new Vector3(0.05f, 0.85f, 0.04f), trim);
            Box(root, "WiperR", new Vector3(0.55f, 1.75f, 5.53f), new Vector3(0.05f, 0.85f, 0.04f), trim);
            Box(root, "SideSign", new Vector3(1.28f, 2.62f, 3.4f), new Vector3(0.05f, 0.42f, 1.6f),
                new Color(0.10f, 0.10f, 0.12f));
            Box(root, "RoofEdge", new Vector3(0f, 2.83f, 0f), new Vector3(2.54f, 0.10f, 11.04f), body);
            foreach (float wz in new[] { 3.6f, -3.4f })
            {
                Box(root, "ArchL", new Vector3(-1.24f, 0.62f, wz), new Vector3(0.08f, 0.95f, 1.25f), trim);
                Box(root, "ArchR", new Vector3(1.24f, 0.62f, wz), new Vector3(0.08f, 0.95f, 1.25f), trim);
            }
            // 駕駛儀表（第一人稱視角可見，避免空無一物）
            Box(root, "Dashboard", new Vector3(-0.4f, 1.45f, 5.05f), new Vector3(1.9f, 0.35f, 0.6f), trim);

            // v25 車頭路線牌黑底框（原文字直接浮在橘色車身上，辨識度差）
            Box(root, "FrontSignBox", new Vector3(0f, 2.78f, 5.52f),
                new Vector3(1.15f, 0.34f, 0.05f), new Color(0.08f, 0.08f, 0.10f));
            // v25 右側路線牌文字（SideSign 黑框原無文字；朝 +X 可讀）
            var sideSignGo = new GameObject("SideRouteSign");
            sideSignGo.transform.SetParent(root, false);
            sideSignGo.transform.localPosition = new Vector3(1.32f, 2.62f, 3.4f);
            sideSignGo.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
            var sideSign = sideSignGo.AddComponent<TextMesh>();
            sideSign.text = routeLabel;
            sideSign.font = SimMaterials.UiFont;
            sideSign.fontSize = 64;
            sideSign.characterSize = 0.045f;
            sideSign.anchor = TextAnchor.MiddleCenter;
            sideSign.alignment = TextAlignment.Center;
            sideSign.color = new Color(1f, 0.85f, 0.2f);
            var sideSignRenderer = sideSignGo.GetComponent<MeshRenderer>();
            if (sideSignRenderer != null && sideSign.font != null)
                sideSignRenderer.sharedMaterial = SimMaterials.TextMaterial; // v30 深度測試，防穿透車體
            if (sideSignRenderer != null)
                sideSignRenderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;

            // 路線牌
            var signGo = new GameObject("RouteSign");
            signGo.transform.SetParent(root, false);
            signGo.transform.localPosition = new Vector3(0f, 2.78f, 5.53f);
            // 車頭牌朝前（+Z）可讀：TextMesh 預設朝 -Z，故旋轉 180°
            signGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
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
                signRenderer.sharedMaterial = SimMaterials.TextMaterial; // v30 深度測試
            // v24 文字牌不投影（避免字形陰影落到車頂形成雜訊圖案）
            if (signRenderer != null)
                signRenderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
            // v24 車尾路線牌文字（朝後，旋轉 180°）
            var rearSignGo = new GameObject("RearRouteSign");
            rearSignGo.transform.SetParent(root, false);
            rearSignGo.transform.localPosition = new Vector3(0f, 2.72f, -5.57f);
            // TextMesh 預設朝 -Z 可讀（v24 截圖實測：加 180° 反而鏡像）
            var rearSign = rearSignGo.AddComponent<TextMesh>();
            rearSign.text = routeLabel;
            rearSign.font = SimMaterials.UiFont;
            rearSign.fontSize = 64;
            rearSign.characterSize = 0.045f;
            rearSign.anchor = TextAnchor.MiddleCenter;
            rearSign.alignment = TextAlignment.Center;
            rearSign.color = new Color(1f, 0.85f, 0.2f);
            var rearSignRenderer = rearSignGo.GetComponent<MeshRenderer>();
            if (rearSignRenderer != null && rearSign.font != null)
                rearSignRenderer.sharedMaterial = SimMaterials.TextMaterial; // v30 深度測試
            if (rearSignRenderer != null)
                rearSignRenderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;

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
                var hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                hub.transform.SetParent(wheel.transform, false);
                hub.transform.localScale = new Vector3(0.45f, 1.06f, 0.45f);
                DestroyCollider(hub);
                hub.GetComponent<MeshRenderer>().sharedMaterial =
                    SimMaterials.Get(new Color(0.75f, 0.76f, 0.78f), false, 0.6f);
                wheels.Add(wheel.transform);
                if (i < 2) pivots.Add(pivot.transform);
            }
            model.Wheels = wheels.ToArray();
            model.FrontWheelPivots = pivots.ToArray();
            // v12 方向燈燈具（前後左右，閃爍由 UpdateVisual 控制）
            var amber = new Color(1f, 0.62f, 0.10f);
            GameObject sl = Box(root, "SignalL", new Vector3(-1.18f, 1.05f, 5.54f),
                new Vector3(0.28f, 0.28f, 0.06f), amber);
            GameObject sr = Box(root, "SignalR", new Vector3(1.18f, 1.05f, 5.54f),
                new Vector3(0.28f, 0.28f, 0.06f), amber);
            model.signalL = sl.GetComponent<MeshRenderer>();
            model.signalR = sr.GetComponent<MeshRenderer>();
            model.signalL.enabled = false; model.signalR.enabled = false;
            // v12 駕駛艙（僅車內視角顯示）：儀表、方向盤、刷卡機、LED、後視鏡、座椅、博愛座
            var interior = new GameObject("Interior");
            interior.transform.SetParent(root, false);
            model.interior = interior;
            // v31 駕駛艙淨空：儀表台降低縮小，不擋近距離路面
            Box(interior.transform, "Dash", new Vector3(0f, 0.88f, 5.25f),
                new Vector3(2.35f, 0.20f, 0.38f), trim);
            Box(interior.transform, "Cluster", new Vector3(-0.72f, 1.14f, 5.12f),
                new Vector3(0.50f, 0.18f, 0.06f), new Color(0.08f, 0.12f, 0.16f));
            // v31 方向盤改環形輪圈（分段近似）＋輻條＋中央輪轂：
            // 駕駛可透過輪圈看到儀表/路面，不再是實心黑圓盤。
            var wheelGo = new GameObject("SteeringWheel");
            wheelGo.transform.SetParent(interior.transform, false);
            wheelGo.transform.localPosition = new Vector3(-0.72f, 1.20f, 4.92f);
            wheelGo.transform.localRotation = Quaternion.Euler(68f, 0f, 0f);
            const int rimSegs = 20;
            const float rimR = 0.21f;
            for (int i = 0; i < rimSegs; i++)
            {
                float a = i * Mathf.PI * 2f / rimSegs;
                GameObject seg = Box(wheelGo.transform, "WheelRim" + i,
                    new Vector3(Mathf.Cos(a) * rimR, Mathf.Sin(a) * rimR, 0f),
                    new Vector3(0.075f, 0.035f, 0.035f), trim);
                seg.transform.localRotation =
                    Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg + 90f);
            }
            foreach (float spokeDeg in new[] { 90f, 210f, 330f })
            {
                float a = spokeDeg * Mathf.Deg2Rad;
                GameObject spoke = Box(wheelGo.transform, "WheelSpoke",
                    new Vector3(Mathf.Cos(a) * rimR * 0.5f,
                                Mathf.Sin(a) * rimR * 0.5f, 0f),
                    new Vector3(rimR, 0.045f, 0.03f), trim);
                spoke.transform.localRotation =
                    Quaternion.Euler(0f, 0f, spokeDeg);
            }
            var hubGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hubGo.name = "WheelHub";
            hubGo.transform.SetParent(wheelGo.transform, false);
            hubGo.transform.localScale = new Vector3(0.13f, 0.03f, 0.13f);
            hubGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            DestroyCollider(hubGo);
            hubGo.GetComponent<MeshRenderer>().sharedMaterial =
                SimMaterials.Get(trim);
            Box(interior.transform, "FareReader", new Vector3(0.95f, 1.45f, 4.55f),
                new Vector3(0.34f, 0.55f, 0.22f), new Color(0.16f, 0.42f, 0.62f));
            Box(interior.transform, "FareScreen", new Vector3(0.95f, 1.68f, 4.42f),
                new Vector3(0.28f, 0.20f, 0.04f), new Color(0.55f, 0.90f, 0.95f));
            // v31：LED 牌與車內後視鏡上移縮小，離開路況視野中央
            Box(interior.transform, "LedSign", new Vector3(0.35f, 2.84f, 5.30f),
                new Vector3(1.1f, 0.18f, 0.06f), new Color(0.06f, 0.06f, 0.08f));
            Box(interior.transform, "RearMirror", new Vector3(-0.20f, 2.68f, 5.15f),
                new Vector3(0.42f, 0.12f, 0.04f), new Color(0.55f, 0.65f, 0.72f));
            // v31 駕駛艙淨空（路況優先硬規格）：v30 A 柱在眼位偏左下
            // 落於畫面中左粗柱擋路、左後照鏡為巨大灰箱擋左上。
            // A 柱移至車身邊緣靠眼位側窗前緣（畫面邊緣窄柱）、大幅變細；
            // 後照鏡縮小移至擋風玻璃兩側邊緣（鏡面靜態反光色，
            // 非即時反射影像，誠實近似）。
            Box(interior.transform, "PillarL", new Vector3(-1.38f, 2.00f, 4.50f),
                new Vector3(0.018f, 1.55f, 0.018f), trim);
            Box(interior.transform, "PillarR", new Vector3(1.38f, 2.00f, 4.50f),
                new Vector3(0.018f, 1.55f, 0.018f), trim);
            Box(interior.transform, "WindshieldTop", new Vector3(0f, 2.92f, 5.20f),
                new Vector3(2.50f, 0.08f, 0.08f), trim);
            Box(interior.transform, "SideMirrorL", new Vector3(-1.58f, 2.18f, 4.88f),
                new Vector3(0.04f, 0.30f, 0.15f), new Color(0.60f, 0.70f, 0.78f));
            Box(interior.transform, "SideMirrorR", new Vector3(1.58f, 2.18f, 4.88f),
                new Vector3(0.04f, 0.30f, 0.15f), new Color(0.60f, 0.70f, 0.78f));
            // v32 車內雨刷（樞紐在擋風玻璃下緣，刷片向上延伸，擺動可見）
            foreach (float wx in new[] { -0.55f, 0.55f })
            {
                var pivot = new GameObject(wx < 0f ? "WiperPivotL" : "WiperPivotR");
                pivot.transform.SetParent(interior.transform, false);
                pivot.transform.localPosition = new Vector3(wx, 1.08f, 5.42f);
                pivot.transform.localRotation = Quaternion.Euler(0f, 0f, -84f);
                Box(pivot.transform, "WiperBlade", new Vector3(0f, 0.27f, 0f),
                    new Vector3(0.016f, 0.54f, 0.014f), trim);
                if (wx < 0f) model.wiperL = pivot.transform;
                else model.wiperR = pivot.transform;
            }
            Box(interior.transform, "Floor", new Vector3(0f, 0.72f, 0f),
                new Vector3(2.35f, 0.08f, 10.6f), new Color(0.30f, 0.32f, 0.34f));
            Box(interior.transform, "Ceiling", new Vector3(0f, 2.82f, -1.2f),
                new Vector3(2.35f, 0.08f, 8.2f), new Color(0.88f, 0.88f, 0.86f));
            for (int row = 0; row < 6; row++)
            {
                float z = 2.6f - row * 1.35f;
                Color seat = row == 0 ? new Color(0.25f, 0.45f, 0.85f) // 博愛座藍
                                      : new Color(0.32f, 0.52f, 0.42f);
                Box(interior.transform, "SeatL" + row, new Vector3(-0.78f, 1.12f, z),
                    new Vector3(0.85f, 0.85f, 0.55f), seat);
                if (row > 0)
                    Box(interior.transform, "SeatR" + row, new Vector3(0.78f, 1.12f, z),
                        new Vector3(0.85f, 0.85f, 0.55f), seat);
            }
            // v13 輪椅斜坡板（右前門下方，動畫由 UpdateVisual 驅動）
            GameObject ramp = Box(root, "WheelchairRamp",
                new Vector3(1.30f, 0.72f, 3.4f), new Vector3(1.7f, 0.06f, 1.0f),
                new Color(0.72f, 0.74f, 0.76f));
            model.ramp = ramp.transform;
            ramp.SetActive(false);
            // v13 車內 LED 動態文字（駕駛艙內，下一站資訊）
            var ledGo = new GameObject("LedText");
            ledGo.transform.SetParent(interior.transform, false);
            ledGo.transform.localPosition = new Vector3(0.35f, 2.80f, 5.25f); // v31 上移離開視野中央
            var led = ledGo.AddComponent<TextMesh>();
            led.text = "歡迎搭乘";
            led.font = SimMaterials.UiFont;
            led.fontSize = 64;
            led.characterSize = 0.011f;
            led.anchor = TextAnchor.MiddleCenter;
            led.alignment = TextAlignment.Center;
            led.color = new Color(1f, 0.55f, 0.15f);
            var ledRenderer = ledGo.GetComponent<MeshRenderer>();
            if (ledRenderer != null && led.font != null)
                ledRenderer.sharedMaterial = SimMaterials.TextMaterial; // v30 深度測試
            if (ledRenderer != null)
                ledRenderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
            model.ledText = led;
            // 車殼渲染器收集（駕駛視角隱藏，含窗帶/車體，避免相機在實心盒內）
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
                if (!r.transform.IsChildOf(interior.transform))
                    model.exterior.Add(r);
            interior.SetActive(false);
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
            // v12 駕駛室：主控台、速度螢幕、ATO/ATP 燈號、座椅
            var interior = new GameObject("CabInterior");
            interior.transform.SetParent(root, false);
            model.interior = interior;
            var trim = new Color(0.25f, 0.25f, 0.27f);
            // v31 駕駛室淨空：v30 螢幕/燈號浮在視線高度（綠/棕漂浮箱
            // 擋隧道）。主控台降低，螢幕/燈號縮小貼主控台上緣下方，
            // 只入鏡下緣，前方隧道/軌道清晰。
            Box(interior.transform, "Console", new Vector3(0f, 1.18f, 8.9f),
                new Vector3(2.5f, 0.45f, 0.8f), trim);
            Box(interior.transform, "SpeedScreen", new Vector3(-0.55f, 1.34f, 8.78f),
                new Vector3(0.42f, 0.20f, 0.05f), new Color(0.10f, 0.30f, 0.22f));
            Box(interior.transform, "AtpLamp", new Vector3(0.50f, 1.34f, 8.78f),
                new Vector3(0.30f, 0.16f, 0.05f), new Color(0.95f, 0.75f, 0.15f));
            Box(interior.transform, "CabFloor", new Vector3(0f, 0.85f, 4f),
                new Vector3(2.9f, 0.08f, 11f), new Color(0.35f, 0.36f, 0.38f));
            for (int row = 0; row < 4; row++)
            {
                float z = 3.2f - row * 2.2f; // v30 後移避免第一人稱入鏡擋視線
                Box(interior.transform, "BenchL" + row, new Vector3(-1.15f, 1.25f, z),
                    new Vector3(0.55f, 0.55f, 1.9f), new Color(0.20f, 0.45f, 0.65f));
                Box(interior.transform, "BenchR" + row, new Vector3(1.15f, 1.25f, z),
                    new Vector3(0.55f, 0.55f, 1.9f), new Color(0.20f, 0.45f, 0.65f));
            }
            // v13 駕駛室 LED 動態文字（下一站/段位資訊）
            // v31：移至駕駛眼位後方客室（z=4.0，眼位 z=7.55），
            // 第一人稱不再與 HUD 頂欄橘字雙層重疊；資訊由 HUD 呈現。
            var mLedGo = new GameObject("CabLedText");
            mLedGo.transform.SetParent(interior.transform, false);
            mLedGo.transform.localPosition = new Vector3(0f, 2.45f, 4.0f);
            var mLed = mLedGo.AddComponent<TextMesh>();
            mLed.text = "歡迎搭乘高雄捷運";
            mLed.font = SimMaterials.UiFont;
            mLed.fontSize = 64;
            mLed.characterSize = 0.013f;
            mLed.anchor = TextAnchor.MiddleCenter;
            mLed.alignment = TextAlignment.Center;
            mLed.color = new Color(1f, 0.55f, 0.15f);
            var mLedRenderer = mLedGo.GetComponent<MeshRenderer>();
            if (mLedRenderer != null && mLed.font != null)
                mLedRenderer.sharedMaterial = SimMaterials.TextMaterial; // v30 深度測試
            if (mLedRenderer != null)
                mLedRenderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
            model.ledText = mLed;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
                if (!r.transform.IsChildOf(interior.transform))
                    model.exterior.Add(r);
            interior.SetActive(false);
            // v12 地下隧道殼（隨列車移動，遮蔽地表下方空洞；近似隧道斷面）
            var shell = new GameObject("TunnelShell");
            shell.transform.SetParent(root, false);
            model.tunnelShell = shell;
            var wall = new Color(0.23f, 0.24f, 0.27f);
            // v29 隧道殼延長至前後緣 z=±300 並加深色遮光端蓋：v28 前緣
            // z=+220 仍見小日光破口（殼外天空）。端蓋隨列車移動、永遠在
            // 300m 前方，讀感為隧道深處黑暗，徹底封閉日光；後蓋同理封
            // 後方視角。殼體為直線近似，彎道處與實際隧道線形偏差為既有
            // 近似（誠實標註，待實機彎道檢視）。
            Box(shell.transform, "TunnelWallL", new Vector3(-5.6f, 2.6f, 0f),
                new Vector3(0.4f, 7.5f, 600f), wall);
            Box(shell.transform, "TunnelWallR", new Vector3(5.6f, 2.6f, 0f),
                new Vector3(0.4f, 7.5f, 600f), wall);
            Box(shell.transform, "TunnelCeil", new Vector3(0f, 6.4f, 0f),
                new Vector3(11.6f, 0.4f, 600f), new Color(0.18f, 0.19f, 0.22f));
            Box(shell.transform, "TunnelFloor", new Vector3(0f, -0.55f, 0f),
                new Vector3(11.6f, 0.3f, 600f), new Color(0.16f, 0.16f, 0.18f));
            var capDark = new Color(0.05f, 0.05f, 0.06f);
            Box(shell.transform, "TunnelCapFront", new Vector3(0f, 2.6f, 299f),
                new Vector3(11.6f, 7.5f, 0.4f), capDark);
            Box(shell.transform, "TunnelCapBack", new Vector3(0f, 2.6f, -299f),
                new Vector3(11.6f, 7.5f, 0.4f), capDark);
            for (int i = 0; i < 50; i++)
            {
                float z = 288f - i * 12f;
                Box(shell.transform, "TunnelLight" + i, new Vector3(0f, 6.1f, z),
                    new Vector3(1.6f, 0.12f, 0.5f), new Color(0.95f, 0.95f, 0.85f));
            }
            // v34 隧道壁面細節：兩側壁燈帶（與頂燈錯位）+ 電纜槽 +
            // 維修步道邊線，破除 v33 整片暗牆、給行駛速度感知參照。
            // 位置為程序近似，非高捷隧道斷面實測。
            var wallLight = new Color(0.92f, 0.90f, 0.78f);
            var cableTray = new Color(0.38f, 0.40f, 0.44f);
            for (int i = 0; i < 50; i++)
            {
                float z = 282f - i * 12f;
                Box(shell.transform, "TunnelWallLightL" + i,
                    new Vector3(-5.35f, 3.9f, z),
                    new Vector3(0.10f, 0.18f, 1.8f), wallLight);
                Box(shell.transform, "TunnelWallLightR" + i,
                    new Vector3(5.35f, 3.9f, z),
                    new Vector3(0.10f, 0.18f, 1.8f), wallLight);
            }
            Box(shell.transform, "CableTrayL", new Vector3(-5.30f, 4.6f, 0f),
                new Vector3(0.22f, 0.14f, 600f), cableTray);
            Box(shell.transform, "CableTrayR", new Vector3(5.30f, 4.6f, 0f),
                new Vector3(0.22f, 0.14f, 600f), cableTray);
            Box(shell.transform, "WalkwayEdgeL", new Vector3(-3.4f, 0.02f, 0f),
                new Vector3(0.18f, 0.10f, 600f), new Color(0.85f, 0.72f, 0.20f));
            Box(shell.transform, "WalkwayEdgeR", new Vector3(3.4f, 0.02f, 0f),
                new Vector3(0.18f, 0.10f, 600f), new Color(0.85f, 0.72f, 0.20f));
            shell.SetActive(false);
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
            // v28 車頂：灰色頂板＋兩具冷氣機組（格柵），消除大白平面
            // （高雄捷運第三軌供電、無集電弓，車頂以冷氣機組為主）
            Box(root, "RoofPanel", new Vector3(0f, 3.53f, 0f),
                new Vector3(2.7f, 0.12f, 18.8f), new Color(0.58f, 0.60f, 0.63f));
            foreach (float az in new[] { -4.6f, 4.6f })
            {
                Box(root, "RoofAc", new Vector3(0f, 3.73f, az),
                    new Vector3(1.9f, 0.30f, 4.4f), new Color(0.46f, 0.48f, 0.51f));
                for (int i = 0; i < 5; i++)
                    Box(root, "RoofAcSlat", new Vector3(0f, 3.89f, az - 1.6f + i * 0.8f),
                        new Vector3(1.6f, 0.03f, 0.22f), trim);
            }
            // v28 窗帶立柱：把整條黑窗帶切成車窗節奏（兩側）
            foreach (float sx in new[] { -1.58f, 1.58f })
                for (int i = 0; i < 8; i++)
                    Box(root, "WindowPillar", new Vector3(sx, 2.55f, -8.75f + i * 2.5f),
                        new Vector3(0.05f, 1.0f, 0.20f), body);
            if (isHead)
            {
                Box(root, "CabGlass", new Vector3(0f, 2.5f, 9.76f), new Vector3(2.7f, 1.2f, 0.06f), glass);
                Box(root, "Console", new Vector3(0f, 1.6f, 9.2f), new Vector3(2.2f, 0.4f, 0.7f), trim);
            }
            // 轉向架
            Box(root, "BogieF", new Vector3(0f, 0.35f, 6.8f), new Vector3(2.2f, 0.7f, 3.2f), trim);
            Box(root, "BogieR", new Vector3(0f, 0.35f, -6.8f), new Vector3(2.2f, 0.7f, 3.2f), trim);
            // 車門：右側滑開動畫、左側靜態門板（v28 補齊，含門框與中縫）
            float[] doorZ = { -7.5f, -2.5f, 2.5f, 7.5f };
            foreach (float z in doorZ)
            {
                Box(root, "DoorFrameR", new Vector3(1.56f, 1.7f, z),
                    new Vector3(0.05f, 2.3f, 1.55f), trim);
                GameObject door = Box(root, "Door", new Vector3(1.58f, 1.7f, z),
                    new Vector3(0.06f, 2.2f, 1.4f), glass);
                doors.Add(door.transform);
                model.doorBaseZ[door.transform] = z;
                Box(root, "DoorFrameL", new Vector3(-1.56f, 1.7f, z),
                    new Vector3(0.05f, 2.3f, 1.55f), trim);
                Box(root, "DoorL", new Vector3(-1.58f, 1.7f, z),
                    new Vector3(0.06f, 2.2f, 1.4f), glass);
                Box(root, "DoorSeamL", new Vector3(-1.62f, 1.7f, z),
                    new Vector3(0.03f, 2.2f, 0.06f), body);
            }
            if (isHead)
            {
                // v28 車頭燈（白）/尾燈（紅）與目的地顯示框
                foreach (float lx in new[] { -1.05f, 1.05f })
                {
                    Box(root, "HeadLight", new Vector3(lx, 1.15f, 9.78f),
                        new Vector3(0.42f, 0.28f, 0.06f), new Color(0.98f, 0.95f, 0.80f));
                    Box(root, "TailLight", new Vector3(lx, 1.15f, -9.78f),
                        new Vector3(0.42f, 0.28f, 0.06f), red);
                }
                Box(root, "DestBox", new Vector3(0f, 3.25f, 9.78f),
                    new Vector3(1.5f, 0.38f, 0.06f), trim);
            }
        }
    }
}
