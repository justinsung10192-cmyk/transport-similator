using System.Collections;
using System.Collections.Generic;
using KaohsiungSim.Audio;
using KaohsiungSim.Content;
using KaohsiungSim.Core;
using KaohsiungSim.MapStreaming;
using KaohsiungSim.NPC;
using KaohsiungSim.Routes;
using KaohsiungSim.UI;
using KaohsiungSim.Vehicles;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KaohsiungSim.App
{
    /// <summary>
    /// 總控：場景物件全部程式生成（相機/光源/EventSystem/選單/HUD/地圖/載具/NPC），
    /// 場景檔只需掛本元件（Editor 腳本自動組裝）。串起輸入→載具→站序→NPC→HUD→播報字幕。
    /// </summary>
    public class GameRoot : MonoBehaviour
    {
        enum State { Loading, Menu, Driving, Summary }

        State state = State.Loading;
        MapStreamingManager map;
        MainMenu menu;
        DataPackManager packManager;
        HudController hud;
        CameraRig cameraRig;
        AnnouncementPlayer announcer;

        readonly Dictionary<string, RouteDefinition> routes =
            new Dictionary<string, RouteDefinition>();
        RouteDefinition currentRoute;
        RouteDirection currentDirection;
        RouteTracker tracker;
        VehicleController vehicle;
        GameObject vehicleGo;
        GameObject signsRoot;
        NpcManager npc;
        GameObject npcGo;
        TrafficManager traffic; // v18 移動車流（公車模式）
        GameObject trafficGo;
        PedestrianManager pedestrians; // v21 街頭行人
        GameObject pedGo;

        int dwellStopIndex = -1;
        bool dwellServedTarget;
        int announcedTarget = -1;
        int totalBoarded;
        float tripStartTime;
        // v12 玩法計分
        int fareRevenue, harshCount, signalViolations, hornCount;
        int redLightViolations; // v22 闖紅燈違規
        float lastRedLightTime = -100f;
        int turnSignal; float signalTimer, lastHeading, headingAccum;
        bool paused;
        float stopErrorSum; int stopErrorCount;
        float deviationWarnTimer;
        float lastHarshTime = -100f;
        // v13 票證明細 / 時刻表 / 存檔
        int passCount, qrCount, lockedCount, seniorCount;
        // v14 里程計費明細
        int twoZoneCount, seniorPointsTotal;
        float[] scheduleSec;           // 各站表定到達秒數（自出發起算，遊戲估計）
        float delayAbsSum; int delaySamples, onTimeCount;
        string currentRouteId, currentDirKey;
        float ledTimer;
        // v32 功能狀態 + 導航（網頁版：橫幅/路面綠箭頭/小地圖）
        bool hazardOn, headlightsOn, wipersOn, parkBrakeOn, reverseGear;
        bool mapOn = true;
        int ledMode; // 0自動 1下一站 2歡迎詞 3關
        GameObject[] roadArrows;
        float roadArrowTimer;
        static readonly Vector3 MenuCenter = new Vector3(2f, 0f, -394f); // 高雄車站附近
        // v35 地標/補房自測截圖相機（-landmarkshots 時啟用，一般玩家不受影響）
        bool shotCamActive;
        Vector3 shotCamPos, shotCamTarget;

        void Awake()
        {
            BootDiagnostics.Step("scene loaded, GameRoot.Awake");
            try
            {
            GameBootstrap.Initialize();
            BootDiagnostics.Step("bootstrap ok tier=" + GameBootstrap.Tier);
            BuildEnvironment();
            BootDiagnostics.Step("environment ok");
            BuildUi();
            BootDiagnostics.Step("ui ok");
            map = gameObject.AddComponent<MapStreamingManager>();
            bool selfTest = System.Array.IndexOf(
                System.Environment.GetCommandLineArgs(), "-selftest") >= 0;
            bool landmarkShots = System.Array.IndexOf(
                System.Environment.GetCommandLineArgs(), "-landmarkshots") >= 0
                || System.Array.IndexOf(
                System.Environment.GetCommandLineArgs(), "-stationshots") >= 0
                || System.Array.IndexOf(
                System.Environment.GetCommandLineArgs(), "-signalshots") >= 0;
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),
                    "-selftest-nomap") < 0)
                map.Initialize(landmarkShots ? 2
                    : selfTest ? 1 : GameBootstrap.StreamRadiusTiles);
            map.SetFocusPosition(MenuCenter);
            gameObject.AddComponent<SignalCycle>(); // v19 動態號誌週期
            gameObject.AddComponent<MeshyOldStation>(); // v39 Meshy 舊站 GLB
            announcer = gameObject.AddComponent<AnnouncementPlayer>();
            announcer.Subtitle += text => hud.ShowSubtitle(text);
            BootDiagnostics.Step("map init, loading routes...");
            StartCoroutine(LoadRoutes());
            StartCoroutine(SelfTestIfRequested());
            StartCoroutine(LandmarkShotsIfRequested());
            StartCoroutine(SignalShotsIfRequested());
            StartCoroutine(CrashTestIfRequested());
            }
            catch (System.Exception e)
            {
                Debug.LogError("[GameRoot] Awake 例外: " + e);
                BootDiagnostics.Step("AWAKE EXCEPTION: " + e.Message);
            }
        }

        /// <summary>
        /// 本機自測：-selftest &lt;輸出目錄&gt; 時自動截圖主選單→自動出發 83 去程→截圖駕駛畫面→結束。
        /// 一般玩家啟動不帶此參數，完全不影響遊戲。
        /// </summary>
        IEnumerator SelfTestIfRequested()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            int idx = System.Array.IndexOf(args, "-selftest");
            if (idx < 0 || idx + 1 >= args.Length) yield break;
            string dir = args[idx + 1];
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 30;
            System.IO.Directory.CreateDirectory(dir);
            Debug.Log("[SelfTest] start dir=" + dir + " screen=" + Screen.width + "x" + Screen.height);
            string fareDetail;
            bool fareOk = FareCalculator.SelfTest(out fareDetail);
            Debug.Log("[FareTest] " + (fareOk ? "PASS" : "FAIL") + " " + fareDetail);
            float waited = 0f;
            float heartbeat = 0f;
            while (state != State.Menu && waited < 120f)
            {
                waited += Time.deltaTime;
                heartbeat += Time.deltaTime;
                if (heartbeat >= 5f)
                {
                    heartbeat = 0f;
                    Debug.Log("[SelfTest] heartbeat frame=" + Time.frameCount
                              + " state=" + state + " tiles=" + map.LoadedTileCount
                              + " manifest=" + map.ManifestReady);
                }
                yield return null;
            }
            yield return new WaitForSeconds(3f); // 等地圖分塊載入
            Debug.Log("[SelfTest] menu state=" + state + " tiles=" + map.LoadedTileCount
                      + " manifest=" + map.ManifestReady);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "menu.ready"), "1");
            yield return new WaitForSeconds(2f); // 外部截圖
            StartRoute("bus_83", "outbound");
            yield return new WaitForSeconds(5f);
            Debug.Log("[SelfTest] driving state=" + state + " tiles=" + map.LoadedTileCount);
            // v25 車頂稽核：列出車輛上方啟用中的渲染器與文字，定位車頂雜訊圖案來源
            if (vehicleGo != null)
            {
                Vector3 vp = vehicleGo.transform.position;
                foreach (Renderer r in FindObjectsByType<Renderer>(
                             FindObjectsSortMode.None))
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    Vector3 c = r.bounds.center;
                    float dx = c.x - vp.x, dz = c.z - vp.z;
                    if (dx * dx + dz * dz > 64f) continue;
                    if (c.y < vp.y + 2.4f || c.y > vp.y + 7f) continue;
                    string path = r.gameObject.name;
                    Transform t = r.transform.parent;
                    while (t != null) { path = t.name + "/" + path; t = t.parent; }
                    var tm = r.GetComponent<TextMesh>();
                    Debug.Log("[RoofAudit] " + path
                        + " center=" + c.ToString("F2")
                        + " size=" + r.bounds.size.ToString("F2")
                        + (tm != null ? " text='" + tm.text + "' color=" + tm.color : ""));
                }
                // 螢幕中央附近的 UI Graphic（查中央 X 圖案來源）
                foreach (UnityEngine.UI.Graphic g in
                         FindObjectsByType<UnityEngine.UI.Graphic>(
                             FindObjectsSortMode.None))
                {
                    if (!g.gameObject.activeInHierarchy || !g.enabled) continue;
                    var rt = g.rectTransform;
                    Vector3[] corners = new Vector3[4];
                    rt.GetWorldCorners(corners);
                    Vector3 c = (corners[0] + corners[2]) * 0.5f;
                    if (Mathf.Abs(c.x - Screen.width * 0.5f) > 80f
                        || Mathf.Abs(c.y - Screen.height * 0.5f) > 80f)
                        continue;
                    string path = g.gameObject.name;
                    Transform t = g.transform.parent;
                    while (t != null) { path = t.name + "/" + path; t = t.parent; }
                    var txt = g as UnityEngine.UI.Text;
                    var img = g as UnityEngine.UI.Image;
                    Debug.Log("[UiAudit] " + path + " type=" + g.GetType().Name
                        + " center=" + c.ToString("F0")
                        + " size=" + rt.rect.size.ToString("F0")
                        + " color=" + g.color
                        + (txt != null ? " text='" + txt.text + "'" : "")
                        + (img != null ? " sprite="
                            + (img.sprite != null ? img.sprite.name : "null") : ""));
                }
                // 沿太陽光反方向找可能在車頂投下陰影的渲染器（X 圖案定位）
                Vector3 roofPoint = vehicleGo.transform.TransformPoint(
                    new Vector3(0f, 3.1f, 1.4f));
                Vector3 sunDir = Quaternion.Euler(52f, -38f, 0f) * Vector3.forward;
                var ray = new Ray(roofPoint, -sunDir);
                foreach (Renderer r in FindObjectsByType<Renderer>(
                             FindObjectsSortMode.None))
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    if (r.shadowCastingMode ==
                        UnityEngine.Rendering.ShadowCastingMode.Off) continue;
                    float dist;
                    if (!r.bounds.IntersectRay(ray, out dist) || dist > 60f)
                        continue;
                    string path = r.gameObject.name;
                    Transform t = r.transform.parent;
                    while (t != null) { path = t.name + "/" + path; t = t.parent; }
                    Debug.Log("[RoofShadowCaster] " + path
                        + " dist=" + dist.ToString("F2")
                        + " center=" + r.bounds.center.ToString("F2")
                        + " size=" + r.bounds.size.ToString("F2"));
                }
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "driving.ready"), "1");
            yield return new WaitForSeconds(2f);
            // v30 預設第一人稱：driving 截圖即駕駛艙視角，interior 同視角
            // 再確認；捷運亦維持第一人稱駕駛室（不切追蹤）。
            // v32 interior 截圖改驗證滑動環顧：轉頭看左後照鏡（yaw -72°）
            cameraRig.SetLookForTest(-72f, 0f);
            yield return new WaitForSeconds(1f);
            Debug.Log("[SelfTest] interior look yaw=" + cameraRig.LookYaw
                      + " mode=" + cameraRig.CurrentMode);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "interior.ready"), "1");
            yield return new WaitForSeconds(2f);
            // v75 cabin 截圖：回頭看客室（座椅/扶手/吊環/車門區/刷卡機），
            // 驗證公車內部精做；yaw 上限 130° 取 128° 看右後方客室。
            cameraRig.SetLookForTest(128f, -6f);
            yield return new WaitForSeconds(1f);
            Debug.Log("[SelfTest] cabin look yaw=" + cameraRig.LookYaw
                      + " mode=" + cameraRig.CurrentMode);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "cabin.ready"), "1");
            yield return new WaitForSeconds(2f);
            // 紅線自測：切換捷運（小港地下站出發）、觸發真人廣播載入
            StartRoute("mrt_red", "south_to_north");
            yield return new WaitForSeconds(4f);
            announcer.AnnounceMetroNext("R4", "R4 高雄國際機場");
            yield return new WaitForSeconds(3f);
            Debug.Log("[SelfTest] metro state=" + state + " tiles=" + map.LoadedTileCount);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "metro.ready"), "1");
            yield return new WaitForSeconds(2f);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "done.txt"),
                "state=" + state + " tiles=" + map.LoadedTileCount + "\n");
            Application.Quit();
        }

        /// <summary>
        /// v35 本機自測：-landmarkshots &lt;輸出目錄&gt; 沿 83 多點定點截圖
        /// （中崙/鳳翔/一心/自強/八五大樓/高雄車站），親檢補房密度與地標
        /// 辨識度。每點寫 &lt;name&gt;.ready 供外部擷取，結束寫 done.txt。
        /// 一般玩家啟動不帶此參數，完全不影響遊戲。
        /// </summary>
        IEnumerator LandmarkShotsIfRequested()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            int idx = System.Array.IndexOf(args, "-landmarkshots");
            bool stationShots = idx < 0;
            if (stationShots) idx = System.Array.IndexOf(args, "-stationshots");
            if (idx < 0 || idx + 1 >= args.Length) yield break;
            string dir = args[idx + 1];
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 30;
            System.IO.Directory.CreateDirectory(dir);
            float waited = 0f;
            while (state != State.Menu && waited < 120f)
            {
                waited += Time.deltaTime;
                yield return null;
            }
            menu.Hide();
            hud.Hide();
            shotCamActive = true;
            // name, 相機位置, 注視點（座標依 83 站點/OSM 地標，見 V35_NOTES）
            var shots = new[]
            {
                new object[] { "zhonglun",
                    new Vector3(5200f, 36f, -4490f), new Vector3(4960f, 4f, -4410f) },
                new object[] { "fengxiang",
                    new Vector3(4020f, 30f, -4980f), new Vector3(3850f, 4f, -5020f) },
                new object[] { "yixin",
                    new Vector3(2290f, 30f, -3760f), new Vector3(1980f, 8f, -3730f) },
                new object[] { "ziqiang",
                    new Vector3(-600f, 24f, -1900f), new Vector3(-700f, 8f, -1560f) },
                new object[] { "tower85",
                    new Vector3(-330f, 42f, -2920f), new Vector3(-196f, 150f, -3152f) },
                new object[] { "station",
                    new Vector3(6f, 58f, -455f), new Vector3(42f, 8f, -90f) },
                new object[] { "fed",
                    new Vector3(60f, 35f, -3220f), new Vector3(226f, 60f, -2995f) },
                new object[] { "honglou",
                    new Vector3(-430f, 18f, -260f), new Vector3(-430f, 6f, -150f) },
                new object[] { "girls",
                    new Vector3(-920f, 35f, -1880f), new Vector3(-920f, 10f, -2070f) },
                new object[] { "market",
                    new Vector3(-416f, 45f, -2800f), new Vector3(-416f, 4f, -2592f) },
                new object[] { "glory",
                    new Vector3(-1015f, 20f, -2475f), new Vector3(-917f, 3f, -2579f) },
            };
            if (stationShots)
            {
                // v36 高雄車站特區多角度自測（南鳥瞰/站前廣場/舊站/天棚下/
                // 綠之丘/中山路公車站/建國電腦街/後站/東鳥瞰）
                // v36 重做機位：真鳥瞰（高空斜俯全棚十字形+兩棟大樓）、
                // 廣場斜角避樹陣、舊站斜前、天棚下拱肋、綠丘高斜、
                // 校園內紅樓拱廊（非校外隔牆）
                shots = new[]
                {
                    new object[] { "st_aerial_south",
                        new Vector3(-270f, 265f, -640f), new Vector3(42f, 0f, -60f) },
                    new object[] { "st_plaza_ground",
                        new Vector3(98f, 4.5f, -250f), new Vector3(38f, 11f, -178f) },
                    new object[] { "st_oldstation",
                        new Vector3(80f, 6.5f, -234f), new Vector3(42f, 8.5f, -178f) },
                    new object[] { "st_under_canopy",
                        new Vector3(158f, 6f, -58f), new Vector3(18f, 15f, -98f) },
                    new object[] { "st_greenhill",
                        new Vector3(-185f, 95f, -330f), new Vector3(85f, 20f, -45f) },
                    new object[] { "st_bus_zhongshan",
                        new Vector3(8f, 4f, -286f), new Vector3(47f, 3f, -323f) },
                    new object[] { "st_jianguo_east",
                        new Vector3(458f, 6.5f, -256f), new Vector3(218f, 7f, -272f) },
                    new object[] { "st_north",
                        new Vector3(155f, 72f, 335f), new Vector3(42f, 12f, 15f) },
                    new object[] { "st_aerial_east",
                        new Vector3(525f, 305f, -525f), new Vector3(0f, 0f, -60f) },
                    new object[] { "khs_gate",
                        new Vector3(-472f, 7f, -254f), new Vector3(-424f, 8f, -188f) },
                    new object[] { "khs_honglou",
                        new Vector3(-388f, 9f, -188f), new Vector3(-434f, 7f, -154f) },
                    new object[] { "khs_track",
                        new Vector3(-148f, 56f, -258f), new Vector3(-228f, 0f, -140f) },
                    new object[] { "khs_aerial",
                        new Vector3(-435f, 265f, -440f), new Vector3(-348f, 0f, -118f) },
                };
            }
            foreach (object[] shot in shots)
            {
                string name = (string)shot[0];
                shotCamPos = (Vector3)shot[1];
                shotCamTarget = (Vector3)shot[2];
                map.SetFocusPosition(shotCamTarget);
                map.Refresh(true);
                yield return new WaitForSeconds(9f); // 等分塊串流建置
                Debug.Log("[LandmarkShots] " + name + " tiles="
                          + map.LoadedTileCount);
                System.IO.File.WriteAllText(
                    System.IO.Path.Combine(dir, name + ".ready"), "1");
                yield return new WaitForSeconds(2f); // 外部截圖
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "done.txt"),
                "landmarkshots done tiles=" + map.LoadedTileCount + "\n");
            Application.Quit();
        }

        /// <summary>
        /// v70 本機自測：-signalshots &lt;輸出目錄&gt; 號誌近景。聚焦高雄
        /// 車站周邊，等 tile 建置後取最近號誌點，依臂方向推導車行燈
        /// （來車視角）與行人燈（斑馬線對側）機位；行人燈拍兩張間隔
        /// 2 秒驗倒數遞減。一般玩家不帶參數不受影響。
        /// </summary>
        IEnumerator SignalShotsIfRequested()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            int idx = System.Array.IndexOf(args, "-signalshots");
            if (idx < 0 || idx + 1 >= args.Length) yield break;
            string dir = args[idx + 1];
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 30;
            System.IO.Directory.CreateDirectory(dir);
            float waited = 0f;
            while (state != State.Menu && waited < 120f)
            {
                waited += Time.deltaTime;
                yield return null;
            }
            menu.Hide();
            hud.Hide();
            shotCamActive = true;
            Vector3 focus = new Vector3(47f, 0f, -300f); // 中山路×建國路一帶
            map.SetFocusPosition(focus);
            map.Refresh(true);
            yield return new WaitForSeconds(12f); // 等分塊串流建置+號誌登記
            SignalCycle.SignalSpot best = default(SignalCycle.SignalSpot);
            float bestDist = float.MaxValue;
            foreach (SignalCycle.SignalSpot s in SignalCycle.Spots)
            {
                float d = Vector2.Distance(s.Pos,
                    new Vector2(focus.x, focus.z));
                if (d < bestDist) { bestDist = d; best = s; }
            }
            Debug.Log("[SignalShots] spots=" + SignalCycle.Spots.Count
                      + " nearest=" + best.Pos + " phase=" + best.Phase
                      + " dir=" + best.Dir + " dist=" + bestDist.ToString("0.0"));
            if (bestDist == float.MaxValue)
            {
                System.IO.File.WriteAllText(
                    System.IO.Path.Combine(dir, "done.txt"), "no spots\n");
                Application.Quit();
                yield break;
            }
            Vector2 perp = new Vector2(best.Dir.y, -best.Dir.x);
            // 車行燈：來車道上（+Dir 外側）看右角桿+懸臂橫式燈箱
            Vector2 vehCam = best.Pos + best.Dir * 14f + perp * 2f;
            Vector2 vehTgt = best.Pos + perp * 4f;
            shotCamPos = new Vector3(vehCam.x, 2.6f, vehCam.y);
            shotCamTarget = new Vector3(vehTgt.x, 4.8f, vehTgt.y);
            yield return new WaitForSeconds(1f);
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(dir, "signal_vehicle.ready"), "1");
            yield return new WaitForSeconds(2f);
            // 行人燈：斑馬線對側（+perp）近看小綠人+倒數，兩張間隔 2s
            Vector2 pedCam = best.Pos + perp * 4.5f - best.Dir * 0.5f;
            shotCamPos = new Vector3(pedCam.x, 2.2f, pedCam.y);
            shotCamTarget = new Vector3(best.Pos.x, 2.75f, best.Pos.y);
            yield return new WaitForSeconds(1f);
            Debug.Log("[SignalShots] ped1 countdown="
                      + SignalTimingLogic.PedCountdownAt(best.Phase, Time.time));
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(dir, "signal_ped1.ready"), "1");
            yield return new WaitForSeconds(3f); // 外部截圖 2s + 倒數遞減
            Debug.Log("[SignalShots] ped2 countdown="
                      + SignalTimingLogic.PedCountdownAt(best.Phase, Time.time));
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(dir, "signal_ped2.ready"), "1");
            yield return new WaitForSeconds(2f);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "done.txt"),
                "signalshots done tiles=" + map.LoadedTileCount + "\n");
            Application.Quit();
        }

        /// <summary>
        /// v71 本機自測：-crashtest <輸出目錄> 實際撞擊驗證。
        /// 自動駕駛（TouchThrottle）直行追撞前方停等 NPC 汽車，
        /// 再重置回起站撞擊車道內靜止行人；以 BusController
        /// 撞擊計數/分級與管理器後果 log 判定 PASS/FAIL，
        /// 兩階段各寫 .ready 供外部截圖。一般玩家不帶參數不受影響。
        /// </summary>
        IEnumerator CrashTestIfRequested()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            int idx = System.Array.IndexOf(args, "-crashtest");
            if (idx < 0 || idx + 1 >= args.Length) yield break;
            string dir = args[idx + 1];
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 30;
            System.IO.Directory.CreateDirectory(dir);
            float waited = 0f;
            while (state != State.Menu && waited < 120f)
            {
                waited += Time.deltaTime;
                yield return null;
            }
            StartRoute("bus_83", "outbound");
            yield return new WaitForSeconds(3f); // 等 NPC/分塊就緒
            var bus = vehicle as BusController;
            if (bus == null || traffic == null || pedestrians == null)
            {
                Debug.Log("[CrashTest] FAIL bus/traffic/pedestrians null");
                System.IO.File.WriteAllText(
                    System.IO.Path.Combine(dir, "done.txt"), "FAIL null\n");
                Application.Quit();
                yield break;
            }

            // 階段一：追撞前方 16m 停等汽車（同車道）
            int vehId = traffic.PlaceTestVehicleAhead(16f);
            float maxVehSpeed = 0f, speedAfterVehHit = -1f;
            waited = 0f;
            while (bus.VehicleHitCount == 0 && waited < 20f)
            {
                DriveInput.TouchThrottle = 1f;
                DriveInput.TouchBrake = 0f;
                DriveInput.TouchSteer = 0f;
                maxVehSpeed = Mathf.Max(maxVehSpeed, bus.SpeedMps);
                waited += Time.deltaTime;
                yield return null;
            }
            speedAfterVehHit = bus.SpeedMps;
            int vehSeverity = bus.LastHitSeverity;
            DriveInput.TouchThrottle = 0f;
            DriveInput.TouchBrake = 1f;
            Debug.Log("[CrashTest] vehicle phase id=" + vehId
                      + " hits=" + bus.VehicleHitCount
                      + " severity=" + vehSeverity
                      + " maxSpeed=" + maxVehSpeed.ToString("0.0")
                      + " speedAfter=" + speedAfterVehHit.ToString("0.0"));
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(dir, "crash_vehicle.ready"), "1");
            yield return new WaitForSeconds(2f); // 外部截圖＋煞停

            // 階段二：重置回起站右車道，撞擊前方 11m 車道內行人
            // （停等測試車仍在 16m 處，行人接觸點在其之前）
            StopInfo origin = currentDirection.Stops[0];
            Vector3 forward;
            Vector3 spawn = currentDirection.ClosestPointOnPath(
                origin.Position, out forward);
            spawn += new Vector3(forward.z, 0f, -forward.x) * 1.9f;
            DriveInput.TouchBrake = 0f;
            bus.ResetPoseForTest(spawn, forward);
            yield return new WaitForSeconds(0.5f);
            int pedId = pedestrians.PlaceTestPedestrianAhead(11f, 1.9f);
            float maxPedSpeed = 0f;
            waited = 0f;
            while (bus.PedestrianHitCount == 0 && waited < 20f)
            {
                DriveInput.TouchThrottle = 1f;
                DriveInput.TouchBrake = 0f;
                DriveInput.TouchSteer = 0f;
                maxPedSpeed = Mathf.Max(maxPedSpeed, bus.SpeedMps);
                waited += Time.deltaTime;
                yield return null;
            }
            float speedAfterPedHit = bus.SpeedMps;
            int pedSeverity = bus.LastHitSeverity;
            DriveInput.TouchThrottle = 0f;
            DriveInput.TouchBrake = 1f;
            Debug.Log("[CrashTest] pedestrian phase id=" + pedId
                      + " hits=" + bus.PedestrianHitCount
                      + " severity=" + pedSeverity
                      + " maxSpeed=" + maxPedSpeed.ToString("0.0")
                      + " speedAfter=" + speedAfterPedHit.ToString("0.0"));
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(dir, "crash_pedestrian.ready"), "1");
            yield return new WaitForSeconds(2f);

            bool pass = bus.VehicleHitCount >= 1 && vehSeverity >= 1
                        && bus.PedestrianHitCount >= 1 && pedSeverity >= 1
                        && speedAfterVehHit < maxVehSpeed
                        && speedAfterPedHit < maxPedSpeed;
            Debug.Log("[CrashTest] " + (pass ? "PASS" : "FAIL")
                      + " vehHits=" + bus.VehicleHitCount
                      + " pedHits=" + bus.PedestrianHitCount);
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(dir, "done.txt"),
                (pass ? "PASS" : "FAIL")
                + " vehHits=" + bus.VehicleHitCount
                + " vehSeverity=" + vehSeverity
                + " pedHits=" + bus.PedestrianHitCount
                + " pedSeverity=" + pedSeverity + "\n");
            DriveInput.ResetTouch();
            Application.Quit();
        }

        void BuildEnvironment()
        {
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.3f; // v16 深度精度
            cam.farClipPlane = 1600f;
            cam.backgroundColor = new Color(0.55f, 0.72f, 0.90f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            camGo.AddComponent<AudioListener>();
            cameraRig = camGo.AddComponent<CameraRig>();
            cameraRig.Initialize(cam);

            // v17 天空漸層穹頂（跟隨相機、半徑<far；南台灣午後藍天近似，非實景）
            var sky = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sky.name = "SkyDome";
            var skyCol = sky.GetComponent<Collider>();
            if (skyCol != null) Object.Destroy(skyCol);
            sky.transform.SetParent(camGo.transform, false);
            sky.transform.localScale = new Vector3(2800f, 2800f, 2800f);
            var skyTex = new Texture2D(4, 128, TextureFormat.RGBA32, false);
            for (int y = 0; y < 128; y++)
            {
                float t = y / 127f; // v=0 底部地平、v=1 天頂（球體 UV）
                Color c = Color.Lerp(new Color(0.82f, 0.88f, 0.94f),
                                     new Color(0.30f, 0.55f, 0.86f),
                                     Mathf.Pow(t, 0.65f));
                for (int x = 0; x < 4; x++) skyTex.SetPixel(x, y, c);
            }
            skyTex.wrapMode = TextureWrapMode.Clamp;
            skyTex.Apply();
            var skyMat = new Material(SimMaterials.Get(Color.white, true));
            if (skyMat.HasProperty("_BaseMap")) skyMat.SetTexture("_BaseMap", skyTex);
            if (skyMat.HasProperty("_MainTex")) skyMat.SetTexture("_MainTex", skyTex);
            if (skyMat.HasProperty("_BaseColor")) skyMat.SetColor("_BaseColor", Color.white);
            if (skyMat.HasProperty("_Color")) skyMat.SetColor("_Color", Color.white);
            skyMat.SetInt("_Cull", 1); // Cull Front：只看內側
            var skyRenderer = sky.GetComponent<MeshRenderer>();
            skyRenderer.sharedMaterial = skyMat;
            skyRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            skyRenderer.receiveShadows = false;

            var sunGo = new GameObject("Sun");
            sunGo.transform.rotation = Quaternion.Euler(52f, -38f, 0f);
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.30f; // v13 光影：南台灣午後日光（暖色、略強）
            sun.shadows = GameBootstrap.Tier == GameBootstrap.QualityTier.MobileSafe
                ? LightShadows.Hard : LightShadows.Soft;
            QualitySettings.shadowDistance =
                GameBootstrap.Tier == GameBootstrap.QualityTier.MobileSafe ? 180f : 340f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.38f, 0.50f, 0.70f);
            RenderSettings.ambientEquatorColor = new Color(0.38f, 0.37f, 0.33f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.21f, 0.18f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.70f, 0.80f, 0.90f);
            RenderSettings.fogStartDistance = 620f; // v13 大氣透視（遠景建築更清楚）
            RenderSettings.fogEndDistance = 1500f;

            // v32 路面綠色引導箭頭池（網頁版導航）：沿路線 path 前方
            // 每 25m 一支平貼路面箭頭，Update 依車輛位置重排。
            roadArrows = new GameObject[10];
            for (int i = 0; i < roadArrows.Length; i++)
            {
                var arrow = new GameObject("RoadGuideArrow" + i);
                arrow.transform.SetParent(transform, false);
                var mf = arrow.AddComponent<MeshFilter>();
                mf.sharedMesh = BuildFlatArrowMesh();
                var mr = arrow.AddComponent<MeshRenderer>();
                mr.sharedMaterial = SimMaterials.Get(
                    new Color(0.15f, 0.95f, 0.45f), true);
                mr.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                arrow.SetActive(false);
                roadArrows[i] = arrow;
            }

            // EventSystem：優先 InputSystem 模組（套件已含），失敗退回舊模組
            var eventGo = new GameObject("EventSystem");
            eventGo.AddComponent<EventSystem>();
            System.Type inputModule = System.Type.GetType(
                "UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
            if (inputModule != null) eventGo.AddComponent(inputModule);
            else eventGo.AddComponent<StandaloneInputModule>();
        }

        // v32 平貼路面箭頭 mesh（朝 +Z，長 4.2m 寬 2.2m）
        static Mesh BuildFlatArrowMesh()
        {
            var verts = new[]
            {
                new Vector3(0f, 0f, 2.1f), new Vector3(1.1f, 0f, 0.4f),
                new Vector3(0.42f, 0f, 0.4f), new Vector3(0.42f, 0f, -2.1f),
                new Vector3(-0.42f, 0f, -2.1f), new Vector3(-0.42f, 0f, 0.4f),
                new Vector3(-1.1f, 0f, 0.4f),
            };
            var tris = new[] { 0, 1, 2, 0, 2, 6, 2, 3, 4, 2, 4, 5 };
            var mesh = new Mesh { vertices = verts, triangles = tris };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        void BuildUi()
        {
            var menuGo = new GameObject("MainMenuRoot");
            menuGo.transform.SetParent(transform, false);
            menu = menuGo.AddComponent<MainMenu>();
            menu.Build();
            menu.RouteSelected += StartRoute;
            menu.ContinueSelected += ContinueDuty;
            menu.GateRetrySelected += () =>
            {
                menu.SetGateRetryVisible(false);
                menu.SetStatus(RequiredPackGate.Message(
                    RequiredPackGateState.Downloading));
                if (packManager != null) packManager.Retry();
                map.RetryLoadManifest();
            };

            // v34 遊戲內自動更新檢查（啟動時查版本端點）
            var updateGo = new GameObject("UpdateRoot");
            updateGo.transform.SetParent(transform, false);
            var updateChecker = updateGo.AddComponent<UpdateChecker>();
            updateChecker.BuildAndCheck();
            menu.CheckUpdateSelected += updateChecker.CheckNow;

            // v41 增量資料包檢查（map/audio 缺失或過舊才下載，非阻塞，
            // 下載期間用內建/舊包遊玩，新包下次啟動生效）
            var packGo = new GameObject("DataPackRoot");
            packGo.transform.SetParent(transform, false);
            packManager = packGo.AddComponent<DataPackManager>();
            Canvas packCanvas = UiFactory.CreateCanvas("DataPackStatus", 55);
            packCanvas.transform.SetParent(transform, false);
            // v64：資料包通知改底部中央 toast（原頂部與路線/下一站標題重疊，
            // 見 v63 driving 截圖）；空字串隱藏底板，不遮路況。
            var packBg = UiFactory.Panel(packCanvas.transform, "DataPackBg",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 142f), new Vector2(1240f, 52f),
                new Color(0.05f, 0.07f, 0.10f, 0.62f)).gameObject;
            packBg.SetActive(false);
            Text packLabel = UiFactory.Label(packCanvas.transform, "DataPackLabel",
                "", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 142f), new Vector2(1200f, 52f), 30,
                Color.white);
            packLabel.resizeTextForBestFit = true;
            packLabel.resizeTextMinSize = 22;
            packLabel.resizeTextMaxSize = 30;
            packManager.StatusChanged += text =>
            {
                packLabel.text = text ?? "";
                packBg.SetActive(!string.IsNullOrEmpty(text));
            };
            // v46 效能預算守門：裝置分級（Core）對應內容品質級（Content），
            // 此前 CurrentTier 固定 Medium、與裝置能力脫節。
            GameBootstrap.Initialize();
            ContentRegistry.CurrentTier =
                GameBootstrap.Tier == GameBootstrap.QualityTier.MobileSafe
                    ? KaohsiungSim.Content.QualityTier.Low
                    : GameBootstrap.Tier == GameBootstrap.QualityTier.MobileHigh
                        ? KaohsiungSim.Content.QualityTier.Medium
                        : KaohsiungSim.Content.QualityTier.High;
            // v47 建築模板庫註冊後再評估：規劃上界（非實際同屏面數，
            // 見 BuildingTemplateLibrary 註解）超支時 log 警告。
            ContentRegistry.RegisterBuildingTemplates(
                GameBootstrap.StreamRadiusTiles);
            ContentRegistry.EvaluateBudget();
            packManager.StartCheck(UpdateChecker.CurrentVersionCode);

            var hudGo = new GameObject("HudRoot");
            hudGo.transform.SetParent(transform, false);
            hud = hudGo.AddComponent<HudController>();
            hud.Build();
        }

        IEnumerator LoadRoutes()
        {
            string error = null;
            yield return RouteLoader.LoadRoute("bus_83.json",
                r => routes[r.Id] = r, e => error = e);
            yield return RouteLoader.LoadRoute("mrt_red.json",
                r => routes[r.Id] = r, e => error = e);
            if (routes.Count < 2)
            {
                menu.SetStatus("路線資料載入失敗：" + error);
                BootDiagnostics.Step("ROUTE LOAD FAILED: " + error);
                yield break;
            }
            BootDiagnostics.MarkMenuVisible();
            // 必要資料包閘門（APK 瘦身階段 2 前置）：有可用地圖才開放出發。
            // 現行版有內建地圖，manifest 就緒即放行（行為不變）；瘦身版首次
            // 啟動無內建地圖時等待 map 資料包下載，失敗顯示重試、不得無地圖駕駛。
            while (!map.ManifestReady)
            {
                if (packManager != null && packManager.MapInstalledThisRun)
                    map.RetryLoadManifest();
                var gate = RequiredPackGate.Evaluate(
                    map.ManifestReady,
                    packManager != null && packManager.Finished,
                    packManager != null && packManager.CheckFailed,
                    packManager != null && packManager.MapDownloadFailed);
                // manifest 尚在載入且資料包檢查未結束：短暫等待不閃訊息；
                // manifest 已失敗（無內建地圖）才顯示閘門狀態。
                if (map.ManifestLoadFailed)
                {
                    menu.SetStatus(RequiredPackGate.Message(gate));
                    menu.SetGateRetryVisible(
                        gate == RequiredPackGateState.BlockedOffline
                        || gate == RequiredPackGateState.BlockedFailed);
                }
                yield return null;
            }
            menu.SetGateRetryVisible(false);
            state = State.Menu;
            BootDiagnostics.MarkReady();
            menu.SetInteractable(true);
            menu.SetStatus("選擇路線開始駕駛（地圖分塊 "
                + map.LoadedTileCount + " 已載入）");
        }

        void StartRoute(string routeId, string directionKey)
        { StartRoute(routeId, directionKey, false); }

        /// <summary>v13 繼續上次勤務（PlayerPrefs 存檔）。</summary>
        void ContinueDuty()
        {
            if (PlayerPrefs.GetInt("ksim_save", 0) != 1) return;
            StartRoute(PlayerPrefs.GetString("ksim_route", "bus_83"),
                       PlayerPrefs.GetString("ksim_dir", "outbound"), true);
        }

        void StartRoute(string routeId, string directionKey, bool resume)
        {
            RouteDefinition route;
            if (!routes.TryGetValue(routeId, out route)) return;
            CleanupTrip();
            currentRoute = route;
            currentRouteId = routeId; currentDirKey = directionKey;
            currentDirection = route.GetDirection(directionKey);
            tracker = new RouteTracker(currentDirection, route.Mode);
            BuildSchedule(route.Mode);
            dwellStopIndex = -1;
            dwellServedTarget = false;
            announcedTarget = -1;
            totalBoarded = 0;
            fareRevenue = 0; harshCount = 0; signalViolations = 0; hornCount = 0;
            redLightViolations = 0; lastRedLightTime = -100f;
            passCount = 0; qrCount = 0; lockedCount = 0; seniorCount = 0;
            twoZoneCount = 0; seniorPointsTotal = 0;
            delayAbsSum = 0f; delaySamples = 0; onTimeCount = 0;
            turnSignal = 0; headingAccum = 0f; paused = false;
            hazardOn = headlightsOn = wipersOn = parkBrakeOn = reverseGear = false;
            ledMode = 0;
            stopErrorSum = 0f; stopErrorCount = 0;
            tripStartTime = Time.time;
            int spawnStop = 0;
            if (resume)
            {
                int target = PlayerPrefs.GetInt("ksim_target", 1);
                tracker.Restore(target,
                    PlayerPrefs.GetInt("ksim_served", 0),
                    PlayerPrefs.GetInt("ksim_missed", 0));
                totalBoarded = PlayerPrefs.GetInt("ksim_boarded", 0);
                fareRevenue = PlayerPrefs.GetInt("ksim_fare", 0);
                harshCount = PlayerPrefs.GetInt("ksim_harsh", 0);
                signalViolations = PlayerPrefs.GetInt("ksim_signal", 0);
                passCount = PlayerPrefs.GetInt("ksim_pass", 0);
                qrCount = PlayerPrefs.GetInt("ksim_qr", 0);
                lockedCount = PlayerPrefs.GetInt("ksim_locked", 0);
                seniorCount = PlayerPrefs.GetInt("ksim_senior", 0);
                twoZoneCount = PlayerPrefs.GetInt("ksim_twozone", 0);
                seniorPointsTotal = PlayerPrefs.GetInt("ksim_seniorpts", 0);
                tripStartTime = Time.time
                    - PlayerPrefs.GetFloat("ksim_elapsed", 0f);
                spawnStop = Mathf.Clamp(target - 1, 0,
                    currentDirection.Stops.Count - 1);
            }

            signsRoot = StopSignBuilder.Build(currentDirection, route.Mode, transform);

            npcGo = new GameObject("NpcManager");
            npcGo.transform.SetParent(transform, false);
            npc = npcGo.AddComponent<NpcManager>();
            npc.Initialize(currentDirection, route.Mode);
            npc.EnsureWaiting(spawnStop);

            vehicleGo = new GameObject(route.Mode == TransportMode.Metro ? "Metro" : "Bus");
            vehicleGo.transform.SetParent(transform, false);
            StopInfo origin = currentDirection.Stops[spawnStop];
            if (route.Mode == TransportMode.Metro)
            {
                var metro = vehicleGo.AddComponent<MetroController>();
                metro.Initialize(currentDirection, origin.PathDistance);
                vehicle = metro;
            }
            else
            {
                Vector3 forward;
                Vector3 spawn = currentDirection.ClosestPointOnPath(origin.Position, out forward);
                // v71 path 為道路中心線：公車出生在靠右車道（與 NPC
                // 車流 Lane=1.9 同源），不再跨中心線與對向車道重疊
                // （舊版靜止等候時對向車會撞上出生點）。
                Vector3 spawnRight = new Vector3(forward.z, 0f, -forward.x);
                spawn += spawnRight * 1.9f;
                var bus = vehicleGo.AddComponent<BusController>();
                bus.Initialize(spawn, forward, "83");
                vehicle = bus;
            }
            // v60 站體距離串流：載具建立後注入目標並立即刷新
            StopSignBuilder.AttachStreamTarget(signsRoot,
                vehicleGo.transform);
            trafficGo = new GameObject("TrafficManager");
            trafficGo.transform.SetParent(transform, false);
            traffic = trafficGo.AddComponent<TrafficManager>();
            traffic.Initialize(currentDirection, route.Mode, vehicleGo.transform);
            pedGo = new GameObject("PedestrianManager"); // v21 街頭行人
            pedGo.transform.SetParent(transform, false);
            pedestrians = pedGo.AddComponent<PedestrianManager>();
            pedestrians.Initialize(currentDirection, route.Mode, vehicleGo.transform);

            vehicle.HarshBrake += OnHarshBrake;
            vehicle.DoorsFullyOpened += OnDoorsFullyOpened;
            vehicle.DoorsFullyClosed += OnDoorsFullyClosed;

            cameraRig.SetVehicle(vehicle);
            // v30 使用者指示：每趟勤務預設第一人稱駕駛視角，
            // 追蹤視角由 HUD「視角」按鈕切換。
            cameraRig.SetMode(CameraRig.Mode.Driver);
            // v32 小地圖路線資料
            var stopPoints = new System.Collections.Generic.List<Vector2>();
            foreach (StopInfo s in currentDirection.Stops)
                stopPoints.Add(new Vector2(s.X, s.Z));
            hud.SetMinimapRoute(currentDirection.Path, stopPoints);
            map.SetFocus(vehicleGo.transform);
            map.Refresh(true);
            menu.Hide();
            hud.HideSummary();
            hud.Show();
            state = State.Driving;
            hud.ShowSubtitle(resume
                ? "勤務接續：" + origin.DisplayName + "，下一站 "
                  + (tracker.Finished ? "終點" : tracker.TargetStop.DisplayName)
                : "起站：" + origin.DisplayName + "，開門讓乘客上車", 5f);
            SaveDuty();
        }

        /// <summary>v13 時刻表（遊戲估計）：站距/表定均速 + 停站時間累計。
        /// 公車均速 18km/h、停站 20s；捷運均速 35km/h、停站 25s。</summary>
        void BuildSchedule(TransportMode mode)
        {
            int n = currentDirection.Stops.Count;
            scheduleSec = new float[n];
            float avgMps = mode == TransportMode.Metro ? 9.7f : 5.0f;
            float dwell = mode == TransportMode.Metro ? 25f : 20f;
            float t = 0f;
            for (int i = 1; i < n; i++)
            {
                float seg = Mathf.Abs(currentDirection.Stops[i].PathDistance
                            - currentDirection.Stops[i - 1].PathDistance);
                t += seg / avgMps + dwell;
                scheduleSec[i] = t;
            }
        }

        float CurrentDelaySec()
        {
            if (scheduleSec == null || tracker == null || tracker.Finished)
                return 0f;
            return (Time.time - tripStartTime)
                   - scheduleSec[tracker.TargetIndex];
        }

        /// <summary>v13 HUD 投影誤差：依目前路段進度推算早/晚點
        /// （出發當下為準點，而非直接比表定到達時間）。</summary>
        float ProjectedDelaySec(float distanceToTarget)
        {
            if (scheduleSec == null || tracker == null || tracker.Finished)
                return 0f;
            int i = tracker.TargetIndex;
            float segLen = Mathf.Abs(currentDirection.Stops[i].PathDistance
                           - currentDirection.Stops[i - 1].PathDistance);
            float progress = segLen > 1f
                ? Mathf.Clamp01(1f - Mathf.Abs(distanceToTarget) / segLen) : 1f;
            float expected = scheduleSec[i - 1]
                + progress * (scheduleSec[i] - scheduleSec[i - 1]);
            return (Time.time - tripStartTime) - expected;
        }

        static string FormatDelay(float delay)
        {
            int s = Mathf.RoundToInt(Mathf.Abs(delay));
            string mmss = (s / 60) + ":" + (s % 60).ToString("00");
            if (Mathf.Abs(delay) <= 30f) return "準點";
            return delay > 0f ? "晚點 " + mmss : "早到 " + mmss;
        }

        /// <summary>v13 勤務存檔（每站服務後/暫停時寫入，裝置本機）。</summary>
        void SaveDuty()
        {
            if (currentRoute == null || tracker == null || tracker.Finished)
                return;
            PlayerPrefs.SetInt("ksim_save", 1);
            PlayerPrefs.SetString("ksim_route", currentRouteId);
            PlayerPrefs.SetString("ksim_dir", currentDirKey);
            PlayerPrefs.SetString("ksim_route_label",
                currentRoute.Name + " " + currentDirection.Label);
            PlayerPrefs.SetInt("ksim_target", tracker.TargetIndex);
            PlayerPrefs.SetInt("ksim_served", tracker.ServedCount);
            PlayerPrefs.SetInt("ksim_missed", tracker.MissedCount);
            PlayerPrefs.SetInt("ksim_boarded", totalBoarded);
            PlayerPrefs.SetInt("ksim_fare", fareRevenue);
            PlayerPrefs.SetInt("ksim_harsh", harshCount);
            PlayerPrefs.SetInt("ksim_signal", signalViolations);
            PlayerPrefs.SetInt("ksim_pass", passCount);
            PlayerPrefs.SetInt("ksim_qr", qrCount);
            PlayerPrefs.SetInt("ksim_locked", lockedCount);
            PlayerPrefs.SetInt("ksim_senior", seniorCount);
            PlayerPrefs.SetInt("ksim_twozone", twoZoneCount);
            PlayerPrefs.SetInt("ksim_seniorpts", seniorPointsTotal);
            PlayerPrefs.SetFloat("ksim_elapsed", Time.time - tripStartTime);
            PlayerPrefs.Save();
        }

        void ClearDutySave()
        {
            PlayerPrefs.SetInt("ksim_save", 0);
            PlayerPrefs.Save();
            if (menu != null) menu.RefreshContinue();
        }

        void CleanupTrip()
        {
            if (vehicle != null)
            {
                vehicle.HarshBrake -= OnHarshBrake;
                vehicle.DoorsFullyOpened -= OnDoorsFullyOpened;
                vehicle.DoorsFullyClosed -= OnDoorsFullyClosed;
            }
            if (vehicleGo != null) Destroy(vehicleGo);
            if (signsRoot != null) Destroy(signsRoot);
            if (npcGo != null) Destroy(npcGo);
            if (trafficGo != null) Destroy(trafficGo);
            if (pedGo != null) Destroy(pedGo); // v71 舊版漏銷毀，換路線會殘留行人管理器
            vehicle = null;
            vehicleGo = null;
            signsRoot = null;
            npc = null;
            npcGo = null;
            traffic = null;
            trafficGo = null;
            pedestrians = null;
            pedGo = null;
            tracker = null;
            cameraRig.SetVehicle(null);
            DriveInput.ResetTouch();
        }

        void ReturnToMenu()
        {
            CleanupTrip();
            hud.Hide();
            menu.Show();
            menu.SetStatus("選擇路線開始駕駛");
            map.SetFocus(null);
            map.SetFocusPosition(MenuCenter);
            map.Refresh(true);
            state = State.Menu;
        }

        void OnHarshBrake(float decel)
        {
            harshCount++;
            lastHarshTime = Time.time;
            if (npc != null) npc.OnHarshBrake();
        }

        void OnDoorsFullyOpened()
        {
            if (npc == null || tracker == null) return;
            if (dwellStopIndex < 0) return;
            if (Time.time - lastHarshTime > 6f) npc.OnSmoothArrival();
            int stopIndex = dwellStopIndex;
            npc.OnDoorsOpened(stopIndex, vehicle.DoorWorldPosition,
                vehicle.transform.forward, (boarded, alighted, trips, tickets) =>
                {
                    totalBoarded += boarded;
                    // v14 里程計費（查證見 Docs/V14_NOTES.md）：
                    // 上車刷卡僅鎖卡特許扣款 30；下車刷卡依乘車里程扣款
                    // （公車逾 8 公里兩段、捷運 20–60 元級距）。
                    int fare = 0, nPass = 0, nQr = 0, nLocked = 0, nSenior = 0;
                    foreach (TicketKind kind in tickets)
                    {
                        fare += FareCalculator.BoardingFare(kind);
                        if (kind == TicketKind.Pass) nPass++;
                        else if (kind == TicketKind.Qr) nQr++;
                        else if (kind == TicketKind.Locked) nLocked++;
                        else if (kind == TicketKind.SeniorPoints) nSenior++;
                    }
                    int alightFare = 0, nTwoZone = 0, nPoints = 0;
                    float alightS = currentDirection.Stops[stopIndex].PathDistance;
                    foreach (AlightedTrip trip in trips)
                    {
                        int from = Mathf.Clamp(trip.BoardStopIndex, 0,
                            currentDirection.Stops.Count - 1);
                        float dist = Mathf.Abs(alightS
                            - currentDirection.Stops[from].PathDistance);
                        alightFare += FareCalculator.AlightingFare(
                            currentRoute.Mode, trip.Ticket, dist);
                        nPoints += FareCalculator.SeniorPoints(
                            currentRoute.Mode, trip.Ticket, dist);
                        if (currentRoute.Mode == TransportMode.Bus
                            && FareCalculator.BusSegments(dist) == 2
                            && trip.Ticket != TicketKind.Pass
                            && trip.Ticket != TicketKind.Locked)
                            nTwoZone++;
                    }
                    fare += alightFare;
                    fareRevenue += fare;
                    passCount += nPass; qrCount += nQr;
                    lockedCount += nLocked; seniorCount += nSenior;
                    twoZoneCount += nTwoZone;
                    seniorPointsTotal += nPoints;
                    string extra = "";
                    if (alighted > 0 && alightFare > 0)
                        extra += "　下車刷卡票收 +" + alightFare + " 元";
                    if (nTwoZone > 0)
                        extra += "　兩段票 " + nTwoZone + " 人";
                    if (nPoints > 0)
                        extra += "　敬老扣 " + nPoints + " 點";
                    if (boarded > 0) extra += "　上車刷卡";
                    if (nPass > 0) extra += "　月票 " + nPass + " 人";
                    if (nQr > 0) extra += "　QR掃碼 " + nQr + " 人";
                    if (nLocked > 0) extra += "　特許扣款（鎖卡解卡）" + nLocked + " 人";
                    if (boarded >= 3 && stopIndex % 9 == 4)
                        extra += "　博愛座請禮讓長者";
                    if (stopIndex % 17 == 8 && boarded > 0)
                    {
                        extra += "　輪椅乘客上車，斜坡板放下中";
                        vehicle.PlayWheelchairRamp();
                    }
                    hud.ShowSubtitle(currentDirection.Stops[stopIndex].DisplayName
                                     + "：上車 " + boarded + " 人，下車 " + alighted + " 人" + extra, 5f);
                });
        }

        void OnDoorsFullyClosed()
        {
            if (tracker != null && dwellServedTarget)
            {
                // v13 準點記錄（到站誤差，±120 秒內計準點）
                float delay = CurrentDelaySec();
                delayAbsSum += Mathf.Abs(delay); delaySamples++;
                if (Mathf.Abs(delay) <= 120f) onTimeCount++;
                tracker.MarkServed();
                SaveDuty();
                dwellServedTarget = false;
                if (!tracker.Finished)
                {
                    if (currentRoute.Mode == TransportMode.Metro)
                    {
                        announcer.AnnounceMetroNext(
                            tracker.TargetStop.StationCode,
                            tracker.TargetStop.DisplayName);
                        announcer.PreloadMetro(tracker.TargetStop.StationCode);
                    }
                    else announcer.AnnounceNextStop(tracker.TargetStop.DisplayName);
                }
            }
            dwellStopIndex = -1;
            if (state == State.Driving && tracker != null && tracker.Finished)
                ShowSummary();
        }

        void ToggleDoors()
        {
            if (vehicle == null) return;
            if (vehicle.DoorsOpen)
            {
                vehicle.SetDoorsOpen(false);
                hud.ShowSubtitle("車門關閉，請注意安全");
                return;
            }
            if (Mathf.Abs(vehicle.SpeedMps) > 0.4f)
            {
                hud.ShowSubtitle("行駛中不能開門");
                return;
            }
            // 判定停靠站：目標站範圍內，或起站（尚未服務任何站）
            dwellStopIndex = -1;
            dwellServedTarget = false;
            float vehicleS = VehicleS();
            if (tracker.InStopZone(vehicle.transform.position, vehicleS))
            {
                dwellStopIndex = tracker.TargetIndex;
                dwellServedTarget = true;
            }
            else if (tracker.ServedCount == 0 && tracker.MissedCount == 0
                     && Vector3.Distance(vehicle.transform.position,
                            currentDirection.Stops[0].Position) < 45f)
            {
                dwellStopIndex = 0;
            }
            vehicle.SetDoorsOpen(true);
            if (dwellStopIndex >= 0)
            {
                float err = currentRoute.Mode == TransportMode.Metro
                    ? vehicleS - currentDirection.Stops[dwellStopIndex].PathDistance
                    : Vector3.Distance(vehicle.transform.position,
                          currentDirection.Stops[dwellStopIndex].Position);
                stopErrorSum += Mathf.Abs(err); stopErrorCount++;
            }
            if (dwellStopIndex >= 0)
            {
                StopInfo stop = currentDirection.Stops[dwellStopIndex];
                bool isMetro = currentRoute.Mode == TransportMode.Metro;
                if (dwellStopIndex >= currentDirection.Stops.Count - 1)
                {
                    if (isMetro) announcer.AnnounceMetroTerminus(
                        stop.StationCode, stop.DisplayName);
                    else announcer.AnnounceTerminus(stop.DisplayName);
                }
                else if (isMetro)
                    announcer.AnnounceMetroArriving(stop.StationCode, stop.DisplayName);
                else
                    announcer.AnnounceArriving(stop.DisplayName);
            }
            else
            {
                hud.ShowSubtitle("未在站牌範圍內開門");
            }
        }

        float VehicleS()
        {
            var metro = vehicle as MetroController;
            return metro != null ? metro.DistanceS : 0f;
        }

        void ShowSummary()
        {
            state = State.Summary;
            float minutes = (Time.time - tripStartTime) / 60f;
            float avgErr = stopErrorCount > 0 ? stopErrorSum / stopErrorCount : 0f;
            var metroCtl = vehicle as MetroController;
            int atp = metroCtl != null ? metroCtl.AtpInterventions : 0;
            float avgDelay = delaySamples > 0 ? delayAbsSum / delaySamples : 0f;
            float score = 100f
                - tracker.MissedCount * 6f - harshCount * 2.5f
                - signalViolations * 2f - redLightViolations * 5f - atp * 3f
                - Mathf.Max(0f, 80f - npc.AverageSatisfaction) * 0.35f
                - Mathf.Min(15f, avgErr * 0.8f)
                - Mathf.Min(12f, avgDelay / 30f); // v13 時刻表準點
            ClearDutySave();
            score = Mathf.Clamp(score, 0f, 100f);
            string grade = score >= 92 ? "S" : score >= 82 ? "A"
                         : score >= 68 ? "B" : score >= 50 ? "C" : "D";
            string text = currentRoute.Name + " " + currentDirection.Label
                + "　評級 " + grade + "（" + Mathf.RoundToInt(score) + " 分）\n\n"
                + "停靠站數：" + tracker.ServedCount + " / "
                + (currentDirection.Stops.Count - 1) + "\n"
                + "過站未停：" + tracker.MissedCount + " 站\n"
                + "載客總人次：" + totalBoarded + "\n"
                + "久候放棄：" + npc.GaveUpCount + " 人\n"
                + "乘客滿意度：" + Mathf.RoundToInt(npc.AverageSatisfaction) + " / 100\n"
                + "票收總額：" + fareRevenue + " 元（月票 " + passCount
                + "・QR " + qrCount + "・敬老扣點 " + seniorCount
                + " 人/" + seniorPointsTotal + " 點・兩段票 " + twoZoneCount
                + " 人・鎖卡解卡 " + lockedCount + "）\n"
                + "準點率：" + (delaySamples > 0
                    ? Mathf.RoundToInt(100f * onTimeCount / delaySamples) : 100)
                + "%（平均誤差 " + Mathf.RoundToInt(avgDelay) + " 秒）\n"
                + "急煞 " + harshCount + " 次・方向燈違規 " + signalViolations
                + " 次・闖紅燈 " + redLightViolations
                + " 次" + (atp > 0 ? "・ATP 介入 " + atp + " 次" : "") + "\n"
                + "平均停車誤差：" + avgErr.ToString("0.0") + " m\n"
                + "行程時間：" + minutes.ToString("0.0") + " 分鐘";
            hud.ShowSummary(text);
        }

        void Update()
        {
            DriveInput.PollKeyboard();

            if (state == State.Menu || state == State.Loading)
            {
                if (shotCamActive && cameraRig.Camera != null)
                {
                    cameraRig.Camera.transform.position = shotCamPos;
                    cameraRig.Camera.transform.LookAt(shotCamTarget);
                    cameraRig.Camera.fieldOfView = 62f;
                }
                else cameraRig.MenuOrbit(MenuCenter, Time.time);
                return;
            }
            if (vehicle == null || tracker == null) return;

            if (DriveInput.PausePressed)
            {
                DriveInput.PausePressed = false;
                paused = !paused;
                Time.timeScale = paused ? 0f : 1f;
                hud.SetPaused(paused);
                if (paused) SaveDuty(); // v13 暫停即存檔，可接續勤務
            }
            if (DriveInput.MenuPressed)
            {
                DriveInput.MenuPressed = false;
                paused = false; Time.timeScale = 1f; hud.SetPaused(false);
                ReturnToMenu();
                return;
            }
            if (paused) return;
            if (DriveInput.SignalLeftPressed)
            { DriveInput.SignalLeftPressed = false;
              turnSignal = turnSignal == -1 ? 0 : -1; signalTimer = 0f; }
            if (DriveInput.SignalRightPressed)
            { DriveInput.SignalRightPressed = false;
              turnSignal = turnSignal == 1 ? 0 : 1; signalTimer = 0f; }
            if (DriveInput.HornPressed)
            { DriveInput.HornPressed = false; hornCount++;
              hud.ShowSubtitle("叭——", 1.2f); }
            // v32 功能按鈕（更多面板，參考網頁版）
            if (DriveInput.HazardPressed)
            { DriveInput.HazardPressed = false; hazardOn = !hazardOn;
              hud.ShowSubtitle(hazardOn ? "雙黃燈開啟" : "雙黃燈關閉", 1.5f); }
            if (DriveInput.LightPressed)
            { DriveInput.LightPressed = false; headlightsOn = !headlightsOn;
              hud.ShowSubtitle(headlightsOn ? "車燈開啟" : "車燈關閉", 1.5f); }
            if (DriveInput.WiperPressed)
            { DriveInput.WiperPressed = false; wipersOn = !wipersOn;
              hud.ShowSubtitle(wipersOn ? "雨刷開啟" : "雨刷關閉", 1.5f); }
            if (DriveInput.ParkBrakePressed)
            { DriveInput.ParkBrakePressed = false; parkBrakeOn = !parkBrakeOn;
              hud.ShowSubtitle(parkBrakeOn ? "駐車煞車拉起" : "駐車煞車放開", 1.5f); }
            if (DriveInput.ReversePressed)
            { DriveInput.ReversePressed = false;
              if (Mathf.Abs(vehicle.SpeedMps) < 0.5f)
              { reverseGear = !reverseGear;
                hud.ShowSubtitle(reverseGear ? "倒車檔（油門倒車）" : "前進檔", 1.5f); }
              else hud.ShowSubtitle("行駛中不能切換倒車檔", 1.5f); }
            if (DriveInput.LedPressed)
            { DriveInput.LedPressed = false; ledMode = (ledMode + 1) % 4;
              hud.ShowSubtitle("LED：" + new[] { "自動", "下一站", "歡迎詞", "關閉" }[ledMode], 1.5f); }
            if (DriveInput.AnnouncePressed)
            { DriveInput.AnnouncePressed = false;
              if (!tracker.Finished && hud.AnnounceOn)
              {
                  if (currentRoute.Mode == TransportMode.Metro)
                      announcer.AnnounceMetroNext(tracker.TargetStop.StationCode,
                          tracker.TargetStop.DisplayName);
                  else announcer.AnnounceNextStop(tracker.TargetStop.DisplayName);
              } }
            if (DriveInput.MapPressed)
            { DriveInput.MapPressed = false; mapOn = !mapOn; }
            vehicle.HazardOn = hazardOn;
            vehicle.HeadlightsOn = headlightsOn;
            vehicle.WipersOn = wipersOn;
            vehicle.ParkBrakeOn = parkBrakeOn;
            vehicle.ReverseGear = reverseGear;
            vehicle.TurnSignal = turnSignal;
            if (turnSignal != 0)
            {
                signalTimer += Time.deltaTime;
                if (signalTimer > 12f) turnSignal = 0; // 自動取消近似
            }
            // 方向燈評分：公車明顯轉向未打燈計違規（每轉向事件一次）
            var busCtl = vehicle as BusController;
            if (busCtl != null && Mathf.Abs(vehicle.SpeedMps) > 2f)
            {
                float dh = Mathf.DeltaAngle(lastHeading, busCtl.HeadingDeg);
                headingAccum += dh;
                if (Mathf.Abs(headingAccum) > 28f)
                {
                    if (turnSignal == 0 || Mathf.Sign(turnSignal) != Mathf.Sign(headingAccum))
                    {
                        signalViolations++;
                        hud.ShowSubtitle("轉彎未打方向燈！", 2.5f);
                    }
                    headingAccum = 0f;
                }
                lastHeading = busCtl.HeadingDeg;
            }
            // v22 闖紅燈偵測（公車）：同軸向相位紅燈時以 >3m/s 通過號誌點
            // 10m 內計違規（20 秒冷卻防同一路口重複計）。號誌點為路口角落
            // 近似、全圖同相位同步，屬遊戲評分近似、非執法判定。
            if (busCtl != null && Mathf.Abs(vehicle.SpeedMps) > 3f
                && Time.time - lastRedLightTime > 20f)
            {
                Vector3 fwd = vehicle.transform.forward;
                int axisPhase = Mathf.Abs(fwd.x) >= Mathf.Abs(fwd.z) ? 0 : 1;
                if (SignalCycle.StateAt(axisPhase, Time.time) == 0)
                {
                    Vector2 vp = new Vector2(vehicle.transform.position.x,
                                             vehicle.transform.position.z);
                    foreach (SignalCycle.SignalSpot spot in SignalCycle.Spots)
                    {
                        if (spot.Phase != axisPhase) continue;
                        if (Vector2.Distance(spot.Pos, vp) < 10f)
                        {
                            redLightViolations++;
                            lastRedLightTime = Time.time;
                            hud.ShowSubtitle("闖紅燈！違規 " + redLightViolations + " 次", 3f);
                            Debug.Log("[Violation] 闖紅燈 count=" + redLightViolations);
                            break;
                        }
                    }
                }
            }
            if (state == State.Summary) return;

            if (DriveInput.CameraPressed)
            {
                DriveInput.CameraPressed = false;
                cameraRig.ToggleMode();
            }
            if (DriveInput.DoorPressed)
            {
                DriveInput.DoorPressed = false;
                ToggleDoors();
            }

            vehicle.Tick(Time.deltaTime, DriveInput.Throttle,
                DriveInput.Brake, DriveInput.Steer);
            vehicle.PassengerCount = npc.PassengerCount;

            float vehicleS = VehicleS();
            float distance = tracker.DistanceToTarget(vehicle.transform.position, vehicleS);
            int missedIndex = tracker.TargetIndex;
            if (tracker.CheckMissed(vehicle.transform.position, vehicleS))
            {
                hud.ShowSubtitle("過站未停！乘客不滿意");
                npc.OnMissedStop(missedIndex);
            }
            // 接近目標站播報（每站一次）
            if (!tracker.Finished && announcedTarget != tracker.TargetIndex
                && distance < 160f && distance > 30f)
            {
                announcedTarget = tracker.TargetIndex;
                if (!hud.AnnounceOn) { /* 設定關閉播報 */ }
                else if (currentRoute.Mode == TransportMode.Metro)
                    announcer.AnnounceMetroNext(tracker.TargetStop.StationCode,
                        tracker.TargetStop.DisplayName);
                else
                    announcer.AnnounceNextStop(tracker.TargetStop.DisplayName);
            }
            npc.Tick(vehicle.transform.position, vehicle.DoorWorldPosition,
                tracker.Finished ? currentDirection.Stops.Count - 1 : tracker.TargetIndex,
                Mathf.Abs(distance), vehicle.DoorsOpen);

            if (tracker.Finished && !vehicle.DoorsOpen
                && Mathf.Abs(vehicle.SpeedMps) < 0.4f)
            {
                ShowSummary();
                return;
            }

            // v12 ATP 限速 + 偏離/逆向引導
            var metroNow = vehicle as MetroController;
            string extraInfo = "票收 " + fareRevenue + " 元";
            if (metroNow != null)
            {
                metroNow.SetAtpDistance(Mathf.Abs(distance), !tracker.Finished);
                extraInfo += "　ATP 限速 " + Mathf.RoundToInt(metroNow.AtpLimitKmh) + " km/h";
            }
            else
            {
                Vector3 pathPos, pathFwd;
                float sHere = currentDirection.ClosestPathDistance(
                    new Vector2(vehicle.transform.position.x, vehicle.transform.position.z));
                currentDirection.PointAtDistance(sHere, out pathPos, out pathFwd);
                float dev = Vector3.Distance(
                    new Vector3(vehicle.transform.position.x, 0f, vehicle.transform.position.z),
                    new Vector3(pathPos.x, 0f, pathPos.z));
                bool wrongWay = Vector3.Dot(vehicle.transform.forward, pathFwd) < -0.35f
                                && vehicle.SpeedMps > 2f;
                deviationWarnTimer -= Time.deltaTime;
                if ((dev > 45f || wrongWay) && deviationWarnTimer <= 0f)
                {
                    deviationWarnTimer = 8f;
                    hud.ShowSubtitle(wrongWay ? "逆向行駛！請依導航箭頭回正"
                                              : "已偏離路線，依導航箭頭返回", 4f);
                }
                if (dev > 25f) extraInfo += "　偏離路線 " + Mathf.RoundToInt(dev) + " m";
            }

            // HUD
            float arrowAngle = 0f;
            bool showArrow = !tracker.Finished;
            if (showArrow && currentRoute.Mode == TransportMode.Bus)
            {
                Vector3 toTarget = tracker.TargetStop.Position - vehicle.transform.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 1f)
                    arrowAngle = Vector3.SignedAngle(vehicle.transform.forward,
                        toTarget.normalized, Vector3.up);
            }
            // v32 網頁版導航橫幅：直行/轉彎距離、接近放大、偏離紅、進站黃
            string navText;
            int navState = 0;
            if (tracker.Finished)
            {
                navText = "終點站 " + currentDirection.Stops[
                    currentDirection.Stops.Count - 1].DisplayName + "，請停妥開門";
                navState = 3; arrowAngle = 0f;
            }
            else if (currentRoute.Mode == TransportMode.Metro)
            {
                navText = "下一站 " + tracker.TargetStop.DisplayName
                          + "　" + Mathf.RoundToInt(Mathf.Abs(distance)) + " m";
                navState = Mathf.Abs(distance) < 120f ? 3 : 0;
                arrowAngle = 0f;
            }
            else
            {
                float sNav = currentDirection.ClosestPathDistance(
                    new Vector2(vehicle.transform.position.x,
                                vehicle.transform.position.z));
                Vector3 pathPosNav, pathFwdNav;
                currentDirection.PointAtDistance(sNav, out pathPosNav, out pathFwdNav);
                float devNav = Vector2.Distance(
                    new Vector2(vehicle.transform.position.x, vehicle.transform.position.z),
                    new Vector2(pathPosNav.x, pathPosNav.z));
                // 前方第一個明顯轉彎（path 朝向變化 >28°）
                float turnDist = -1f; int turnDir = 0;
                Vector3 prevFwd = pathFwdNav;
                for (float s = sNav + 15f; s < Mathf.Min(sNav + 420f,
                         currentDirection.PathLength); s += 15f)
                {
                    Vector3 pp, pf;
                    currentDirection.PointAtDistance(s, out pp, out pf);
                    float dh = Vector3.SignedAngle(prevFwd, pf, Vector3.up);
                    if (Mathf.Abs(dh) > 28f)
                    { turnDist = s - sNav; turnDir = dh > 0f ? 1 : -1; break; }
                    prevFwd = pf;
                }
                float stopDist = Mathf.Abs(distance);
                if (devNav > 45f)
                {
                    navText = "偏離路線 " + Mathf.RoundToInt(devNav)
                              + " m，依箭頭返回";
                    navState = 2;
                }
                else if (stopDist < 90f)
                {
                    navText = "下一站 " + tracker.TargetStop.DisplayName
                              + "　" + Mathf.RoundToInt(stopDist) + " m 停靠";
                    navState = 3;
                }
                else if (turnDist > 0f && turnDist < 160f)
                {
                    navText = "前方 " + Mathf.RoundToInt(turnDist) + " m "
                              + (turnDir > 0 ? "右轉" : "左轉") + "，請打方向燈";
                    navState = 1;
                    arrowAngle = turnDir * 80f;
                }
                else if (turnDist > 0f)
                {
                    navText = "直行 " + Mathf.RoundToInt(turnDist) + " m 後"
                              + (turnDir > 0 ? "右轉" : "左轉")
                              + "　下一站 " + tracker.TargetStop.DisplayName;
                    arrowAngle = 0f;
                }
                else
                {
                    navText = "直行　下一站 " + tracker.TargetStop.DisplayName
                              + "　" + Mathf.RoundToInt(stopDist) + " m";
                    arrowAngle = 0f;
                }
                // 路面綠箭頭：沿 path 車前 18m 起每 25m 一支
                roadArrowTimer -= Time.deltaTime;
                if (roadArrowTimer <= 0f)
                {
                    roadArrowTimer = 0.4f;
                    for (int i = 0; i < roadArrows.Length; i++)
                    {
                        float s = sNav + 18f + i * 25f;
                        if (s >= currentDirection.PathLength)
                        { roadArrows[i].SetActive(false); continue; }
                        Vector3 ap, af;
                        currentDirection.PointAtDistance(s, out ap, out af);
                        roadArrows[i].SetActive(true);
                        roadArrows[i].transform.position =
                            new Vector3(ap.x, 0.24f, ap.z);
                        if (af.sqrMagnitude > 0.01f)
                            roadArrows[i].transform.rotation =
                                Quaternion.LookRotation(af, Vector3.up);
                    }
                }
            }
            if (currentRoute.Mode == TransportMode.Metro && roadArrows != null)
                foreach (GameObject a in roadArrows) a.SetActive(false);
            hud.SetMinimapTarget(tracker.Finished
                ? currentDirection.Stops.Count - 1 : tracker.TargetIndex);
            // v13 LED 內容 + 車內 LED 同步（每 0.5 秒更新車內牌）
            string ledText;
            if (vehicle.DoorsOpen)
                ledText = currentRoute.Mode == TransportMode.Metro
                    ? "車門開啟，請小心月台間隙"
                    : "上下車請刷卡或掃 QRCode，月票亦須刷卡";
            else if (tracker.Finished)
                ledText = "終點站到了，請攜帶隨身物品下車";
            else if (npc.BellRequested)
                ledText = "下車鈴響，下一站 " + tracker.TargetStop.DisplayName + " 停靠";
            else
                ledText = "下一站 " + tracker.TargetStop.DisplayName
                          + "，距離 " + Mathf.RoundToInt(Mathf.Abs(distance))
                          + " 公尺，歡迎搭乘";
            if (ledMode == 1 && !tracker.Finished)
                ledText = "下一站 " + tracker.TargetStop.DisplayName;
            else if (ledMode == 2)
                ledText = "歡迎搭乘 " + currentRoute.Name + "，請往車廂內部移動";
            else if (ledMode == 3) ledText = "";
            ledTimer -= Time.deltaTime;
            if (ledTimer <= 0f) { ledTimer = 0.5f; vehicle.SetLedText(
                tracker.Finished ? "終點站"
                : "下一站 " + tracker.TargetStop.DisplayName); }
            var metroHud = vehicle as MetroController;
            hud.Apply(new HudState
            {
                LedText = ledText,
                ScheduleLabel = tracker.Finished ? ""
                    : "時刻表 " + FormatDelay(ProjectedDelaySec(distance)),
                NotchLabel = metroHud != null ? metroHud.NotchLabel : "", 
                RouteLabel = currentRoute.Name,
                NextStop = tracker.Finished
                    ? "終點站 " + currentDirection.Stops[currentDirection.Stops.Count - 1].DisplayName
                    : "下一站 " + tracker.TargetStop.DisplayName,
                DistanceM = Mathf.Abs(distance),
                SpeedKmh = vehicle.SpeedKmh,
                DoorsOpen = vehicle.DoorsOpen,
                InStopZone = tracker.InStopZone(vehicle.transform.position, vehicleS)
                             && Mathf.Abs(vehicle.SpeedMps) < 0.4f,
                PassengerCount = npc.PassengerCount,
                Satisfaction = npc.AverageSatisfaction,
                Bell = npc.BellRequested,
                ArrowAngleDeg = arrowAngle,
                ShowArrow = showArrow,
                ExtraInfo = extraInfo,
                TurnSignal = turnSignal,
                NavText = navText,
                NavState = navState,
                Hazard = hazardOn, Headlights = headlightsOn,
                Wipers = wipersOn, ParkBrake = parkBrakeOn,
                ReverseGear = reverseGear, MapOn = mapOn, LedMode = ledMode,
                MapVehiclePos = new Vector2(vehicle.transform.position.x,
                                            vehicle.transform.position.z),
                MapHeadingDeg = Mathf.Atan2(vehicle.transform.forward.x,
                                            vehicle.transform.forward.z)
                                * Mathf.Rad2Deg,
            });
        }
    }
}
