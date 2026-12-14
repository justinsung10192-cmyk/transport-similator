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
            // 紅線自測：切換捷運、觸發真人廣播載入（log 驗證片段播放）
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
            cam.backgroundColor = new Color(0.62f, 0.76f, 0.88f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            camGo.AddComponent<AudioListener>();
            cameraRig = camGo.AddComponent<CameraRig>();
            cameraRig.Initialize(cam);

            var sunGo = new GameObject("Sun");
            sunGo.transform.rotation = Quaternion.Euler(52f, -38f, 0f);
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.0f; // v10 去過曝（v9 截圖地面/路面洗白）
            sun.shadows = GameBootstrap.Tier == GameBootstrap.QualityTier.MobileSafe
                ? LightShadows.Hard : LightShadows.Soft;
            QualitySettings.shadowDistance =
                GameBootstrap.Tier == GameBootstrap.QualityTier.MobileSafe ? 180f : 340f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.48f, 0.58f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.42f, 0.38f);
            RenderSettings.ambientGroundColor = new Color(0.26f, 0.25f, 0.22f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.70f, 0.80f, 0.90f);
            RenderSettings.fogStartDistance = 900f;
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
                    hud.ShowSubtitle(currentDirection.Stops[stopIndex].DisplayName
                                     + "：上車 " + boarded + " 人，下車 " + alighted + " 人");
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
            string text = currentRoute.Name + " " + currentDirection.Label + "\n\n"
                + "停靠站數：" + tracker.ServedCount + " / "
                + (currentDirection.Stops.Count - 1) + "\n"
                + "過站未停：" + tracker.MissedCount + " 站\n"
                + "載客總人次：" + totalBoarded + "\n"
                + "久候放棄：" + npc.GaveUpCount + " 人\n"
                + "乘客滿意度：" + Mathf.RoundToInt(npc.AverageSatisfaction) + " / 100\n"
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

            if (DriveInput.MenuPressed)
            {
                DriveInput.MenuPressed = false;
                ReturnToMenu();
                return;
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
                if (currentRoute.Mode == TransportMode.Metro)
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
            });
        }
    }
}
