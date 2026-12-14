using System.Collections;
using System.Collections.Generic;
using KaohsiungSim.Audio;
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

        int dwellStopIndex = -1;
        bool dwellServedTarget;
        int announcedTarget = -1;
        int totalBoarded;
        float tripStartTime;
        // v12 玩法計分
        int fareRevenue, harshCount, signalViolations, hornCount;
        int turnSignal; float signalTimer, lastHeading, headingAccum;
        bool paused;
        float stopErrorSum; int stopErrorCount;
        float deviationWarnTimer;
        float lastHarshTime = -100f;
        static readonly Vector3 MenuCenter = new Vector3(2f, 0f, -394f); // 高雄車站附近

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
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),
                    "-selftest-nomap") < 0)
                map.Initialize(selfTest ? 1 : GameBootstrap.StreamRadiusTiles);
            map.SetFocusPosition(MenuCenter);
            announcer = gameObject.AddComponent<AnnouncementPlayer>();
            announcer.Subtitle += text => hud.ShowSubtitle(text);
            BootDiagnostics.Step("map init, loading routes...");
            StartCoroutine(LoadRoutes());
            StartCoroutine(SelfTestIfRequested());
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
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "driving.ready"), "1");
            yield return new WaitForSeconds(2f);
            cameraRig.SetMode(CameraRig.Mode.Driver);
            Debug.Log("[SelfTest] interior driver view");
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "interior.ready"), "1");
            yield return new WaitForSeconds(2f);
            cameraRig.SetMode(CameraRig.Mode.Chase);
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

        void BuildEnvironment()
        {
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 3200f;
            cam.backgroundColor = new Color(0.55f, 0.72f, 0.90f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            camGo.AddComponent<AudioListener>();
            cameraRig = camGo.AddComponent<CameraRig>();
            cameraRig.Initialize(cam);

            var sunGo = new GameObject("Sun");
            sunGo.transform.rotation = Quaternion.Euler(52f, -38f, 0f);
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.12f; // v12 光影：略強日光+暖色 // v10 去過曝（v9 截圖地面/路面洗白）
            sun.shadows = GameBootstrap.Tier == GameBootstrap.QualityTier.MobileSafe
                ? LightShadows.Hard : LightShadows.Soft;
            QualitySettings.shadowDistance =
                GameBootstrap.Tier == GameBootstrap.QualityTier.MobileSafe ? 180f : 340f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.54f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.42f, 0.38f);
            RenderSettings.ambientGroundColor = new Color(0.26f, 0.25f, 0.22f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.70f, 0.80f, 0.90f);
            RenderSettings.fogStartDistance = 650f; // v12 大氣透視
            RenderSettings.fogEndDistance = 2600f;

            // EventSystem：優先 InputSystem 模組（套件已含），失敗退回舊模組
            var eventGo = new GameObject("EventSystem");
            eventGo.AddComponent<EventSystem>();
            System.Type inputModule = System.Type.GetType(
                "UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
            if (inputModule != null) eventGo.AddComponent(inputModule);
            else eventGo.AddComponent<StandaloneInputModule>();
        }

        void BuildUi()
        {
            var menuGo = new GameObject("MainMenuRoot");
            menuGo.transform.SetParent(transform, false);
            menu = menuGo.AddComponent<MainMenu>();
            menu.Build();
            menu.RouteSelected += StartRoute;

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
            // 等 manifest 就緒再開放選單（地圖可串流才出發）
            float waited = 0f;
            while (!map.ManifestReady && waited < 15f)
            {
                waited += Time.deltaTime;
                yield return null;
            }
            state = State.Menu;
            BootDiagnostics.MarkReady();
            menu.SetInteractable(true);
            menu.SetStatus(map.ManifestReady
                ? "選擇路線開始駕駛（地圖分塊 " + map.LoadedTileCount + " 已載入）"
                : "地圖 manifest 未就緒，仍可出發（分塊將陸續載入）");
        }

        void StartRoute(string routeId, string directionKey)
        {
            RouteDefinition route;
            if (!routes.TryGetValue(routeId, out route)) return;
            CleanupTrip();
            currentRoute = route;
            currentDirection = route.GetDirection(directionKey);
            tracker = new RouteTracker(currentDirection, route.Mode);
            dwellStopIndex = -1;
            dwellServedTarget = false;
            announcedTarget = -1;
            totalBoarded = 0;
            fareRevenue = 0; harshCount = 0; signalViolations = 0; hornCount = 0;
            turnSignal = 0; headingAccum = 0f; paused = false;
            stopErrorSum = 0f; stopErrorCount = 0;
            tripStartTime = Time.time;

            signsRoot = StopSignBuilder.Build(currentDirection, route.Mode, transform);

            npcGo = new GameObject("NpcManager");
            npcGo.transform.SetParent(transform, false);
            npc = npcGo.AddComponent<NpcManager>();
            npc.Initialize(currentDirection, route.Mode);
            npc.EnsureWaiting(0);

            vehicleGo = new GameObject(route.Mode == TransportMode.Metro ? "Metro" : "Bus");
            vehicleGo.transform.SetParent(transform, false);
            StopInfo origin = currentDirection.Stops[0];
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
                var bus = vehicleGo.AddComponent<BusController>();
                bus.Initialize(spawn, forward, "83");
                vehicle = bus;
            }
            vehicle.HarshBrake += OnHarshBrake;
            vehicle.DoorsFullyOpened += OnDoorsFullyOpened;
            vehicle.DoorsFullyClosed += OnDoorsFullyClosed;

            cameraRig.SetVehicle(vehicle);
            cameraRig.SetMode(CameraRig.Mode.Chase);
            map.SetFocus(vehicleGo.transform);
            map.Refresh(true);
            menu.Hide();
            hud.HideSummary();
            hud.Show();
            state = State.Driving;
            hud.ShowSubtitle("起站：" + origin.DisplayName + "，開門讓乘客上車", 5f);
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
            vehicle = null;
            vehicleGo = null;
            signsRoot = null;
            npc = null;
            npcGo = null;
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
                vehicle.transform.forward, (boarded, alighted) =>
                {
                    totalBoarded += boarded;
                    // v12 刷卡票價（網頁版移植：全票15/學生10/半票8，敬老免費近似）
                    int fare = 0;
                    for (int i = 0; i < boarded; i++)
                    {
                        int r = (stopIndex * 31 + i * 17 + totalBoarded) % 10;
                        fare += r < 6 ? 15 : r < 8 ? 10 : r < 9 ? 8 : 0;
                    }
                    fareRevenue += fare;
                    string extra = boarded > 0 ? "　嗶！票收 +" + fare + " 元" : "";
                    if (boarded >= 3 && stopIndex % 9 == 4)
                        extra += "　博愛座請禮讓長者";
                    if (stopIndex % 17 == 8 && boarded > 0)
                        extra += "　輪椅乘客上車，斜坡板已放下";
                    hud.ShowSubtitle(currentDirection.Stops[stopIndex].DisplayName
                                     + "：上車 " + boarded + " 人，下車 " + alighted + " 人" + extra, 5f);
                });
        }

        void OnDoorsFullyClosed()
        {
            if (tracker != null && dwellServedTarget)
            {
                tracker.MarkServed();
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
            float score = 100f
                - tracker.MissedCount * 6f - harshCount * 2.5f
                - signalViolations * 2f - atp * 3f
                - Mathf.Max(0f, 80f - npc.AverageSatisfaction) * 0.35f
                - Mathf.Min(15f, avgErr * 0.8f);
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
                + "票收總額：" + fareRevenue + " 元\n"
                + "急煞 " + harshCount + " 次・方向燈違規 " + signalViolations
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
                cameraRig.MenuOrbit(MenuCenter, Time.time);
                return;
            }
            if (vehicle == null || tracker == null) return;

            if (DriveInput.PausePressed)
            {
                DriveInput.PausePressed = false;
                paused = !paused;
                Time.timeScale = paused ? 0f : 1f;
                hud.SetPaused(paused);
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
            hud.Apply(new HudState
            {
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
            });
        }
    }
}
