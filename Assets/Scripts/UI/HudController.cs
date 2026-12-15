using KaohsiungSim.Core;
using UnityEngine;
using UnityEngine.UI;

namespace KaohsiungSim.UI
{
    /// <summary>HUD 狀態（App 每幀填入，UI 只負責顯示）。</summary>
    public struct HudState
    {
        public string RouteLabel;
        public string NextStop;
        public float DistanceM;
        public float SpeedKmh;
        public bool DoorsOpen;
        public bool InStopZone;
        public int PassengerCount;
        public float Satisfaction;
        public bool Bell;
        public float ArrowAngleDeg; // 0 = 正前方，順時針為正
        public bool ShowArrow;
        public string ExtraInfo;   // v12 票收/方向燈/ATP/偏離提示
        public int TurnSignal;
        public string LedText;     // v13 LED 跑馬燈內容
        public string ScheduleLabel; // v13 時刻表準點（早到/準點/晚點）
        public string NotchLabel;  // v13 捷運主控手柄段位（公車空字串）
        // v32 網頁版導航橫幅：文字 + 狀態 0直行 1接近轉彎 2偏離 3進站
        public string NavText;
        public int NavState;
        // v32 功能按鈕狀態（更多面板標籤顯示開/關）
        public bool Hazard, Headlights, Wipers, ParkBrake, ReverseGear, MapOn;
        public int LedMode; // 0自動 1下一站 2歡迎詞 3關閉
        // v32 小地圖車輛位置/朝向（世界 xz，朝向度 0=北順時針）
        public Vector2 MapVehiclePos;
        public float MapHeadingDeg;
    }

    /// <summary>
    /// 簡潔路況優先 HUD：頂部下一站、右下速度、導航箭頭、開關門/視角/選單按鈕、
    /// 觸控駕駛按鈕（轉向左下、油門煞車右下）、播報字幕、結算面板。
    /// 畫面不顯示鍵盤提示（使用者規格）。
    /// </summary>
    public class HudController : MonoBehaviour
    {
        Text routeLabel, nextStopLabel, distanceLabel, speedLabel, infoLabel;
        Text subtitleLabel, doorButtonLabel, bellLabel;
        RectTransform arrowRect;
        Image doorButtonImage;
        GameObject summaryPanel;
        Text summaryText;
        GameObject pausePanel;
        Text extraLabel, signalLabel;
        Text ledLabel, scheduleLabel, notchLabel;
        GameObject subtitleBg, extraBg, scheduleBg; // v21 空字串時隱藏底板
        // v32 導航橫幅 + 更多功能面板 + 小地圖
        Image navBannerBg, navArrowImage;
        Text navTextLabel;
        GameObject morePanel, minimapGo;
        readonly System.Collections.Generic.Dictionary<string, Text> funcLabels =
            new System.Collections.Generic.Dictionary<string, Text>();
        Texture2D minimapTex;
        Color32[] minimapPixels;
        System.Collections.Generic.List<Vector2> minimapPath;
        System.Collections.Generic.List<Vector2> minimapStops;
        int minimapTarget = -1;
        float minimapTimer;
        string ledSource = "";
        float ledChangedAt; // v27：LED 換字時刻（先停留顯示開頭再捲動）
        public bool Paused { get; private set; }
        public bool AnnounceOn = PlayerPrefs.GetInt("ksim_setting_voice", 1) == 1;
        public bool ShadowsOn = PlayerPrefs.GetInt("ksim_setting_shadow", 1) == 1;
        float subtitleTimer;
        Canvas canvas;

        static readonly Color PanelBg = new Color(0.05f, 0.07f, 0.10f, 0.48f);
        static readonly Color ButtonBg = new Color(0.10f, 0.13f, 0.18f, 0.38f);

        public void Build()
        {
            canvas = UiFactory.CreateCanvas("HUD", 10);
            canvas.transform.SetParent(transform, false);
            Transform root = canvas.transform;

            // 頂部資訊列
            UiFactory.Panel(root, "TopBar", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -52f), new Vector2(0f, 104f), PanelBg);
            routeLabel = UiFactory.Label(root, "Route", "",
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(300f, -52f),
                new Vector2(560f, 90f), 40, new Color(1f, 0.85f, 0.35f),
                TextAnchor.MiddleLeft);
            nextStopLabel = UiFactory.Label(root, "NextStop", "",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -52f),
                new Vector2(900f, 90f), 52, Color.white);
            distanceLabel = UiFactory.Label(root, "Distance", "",
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-330f, -52f),
                new Vector2(620f, 90f), 44, new Color(0.75f, 0.90f, 1f),
                TextAnchor.MiddleRight);

            // v32 網頁版導航橫幅（常駐頂部中央）：大箭頭 + 指示文字，
            // 接近路口箭頭放大變黃、偏離變紅、進站變黃（同網頁版配色）
            RectTransform banner = UiFactory.Rect(root, "NavBanner",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -196f), new Vector2(640f, 72f));
            navBannerBg = banner.gameObject.AddComponent<Image>();
            navBannerBg.color = new Color(0.04f, 0.10f, 0.09f, 0.78f);
            navBannerBg.raycastTarget = false;
            arrowRect = UiFactory.Rect(banner, "NavArrow",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(46f, 0f), new Vector2(64f, 64f));
            navArrowImage = arrowRect.gameObject.AddComponent<Image>();
            navArrowImage.sprite = UiFactory.ArrowSprite;
            navArrowImage.color = new Color(0.18f, 0.90f, 0.66f); // 網頁版 #2ee6a8
            navArrowImage.raycastTarget = false;
            navTextLabel = UiFactory.Label(banner, "NavText", "導航準備中",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(40f, 0f), new Vector2(560f, 68f), 38, Color.white,
                TextAnchor.MiddleLeft);
            navTextLabel.resizeTextForBestFit = true;
            navTextLabel.resizeTextMinSize = 30;
            navTextLabel.resizeTextMaxSize = 38;

            // 右下速度 + 資訊（v21：速度表移到煞車鈕左側並加底板，
            // 原位置被喇叭/油門按鈕遮住不可讀，見 v20 截圖 QA）
            UiFactory.Panel(root, "SpeedBg", new Vector2(1f, 0f),
                new Vector2(1f, 0f), new Vector2(-665f, 170f),
                new Vector2(300f, 150f), PanelBg);
            speedLabel = UiFactory.Label(root, "Speed", "0 km/h",
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-665f, 170f),
                new Vector2(300f, 150f), 72, Color.white);
            UiFactory.Panel(root, "InfoBg", new Vector2(0f, 1f),
                new Vector2(0f, 1f), new Vector2(310f, -160f),
                new Vector2(600f, 48f), PanelBg);
            infoLabel = UiFactory.Label(root, "Info", "",
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(310f, -160f),
                new Vector2(580f, 48f), 32, new Color(0.85f, 0.90f, 0.95f),
                TextAnchor.MiddleLeft);
            bellLabel = UiFactory.Label(root, "Bell", "下車鈴",
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-150f, 510f),
                new Vector2(260f, 64f), 40, new Color(1f, 0.45f, 0.40f),
                TextAnchor.MiddleRight);
            bellLabel.gameObject.SetActive(false);

            // 字幕（播報常駐字幕；v21 加底板提升對比）
            subtitleBg = UiFactory.Panel(root, "SubtitleBg", new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 64f),
                new Vector2(900f, 56f), PanelBg).gameObject;
            subtitleBg.SetActive(false);
            subtitleLabel = UiFactory.Label(root, "Subtitle", "",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 64f),
                new Vector2(880f, 56f), 40, new Color(1f, 0.97f, 0.85f));
            // v26：長字幕自動縮字，避免 Overflow 溢出底板兩端
            subtitleLabel.resizeTextForBestFit = true;
            subtitleLabel.resizeTextMinSize = 24;
            subtitleLabel.resizeTextMaxSize = 40;
            nextStopLabel.resizeTextForBestFit = true;
            nextStopLabel.resizeTextMinSize = 32;
            nextStopLabel.resizeTextMaxSize = 52;

            // 功能按鈕（右上側排，避開頂部列）
            Button doorButton = UiFactory.TextButton(root, "DoorButton", "開門",
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-120f, 5f),
                new Vector2(200f, 120f), new Color(0.16f, 0.45f, 0.25f, 0.80f),
                Color.white, 46, () => DriveInput.DoorPressed = true);
            doorButtonImage = doorButton.GetComponent<Image>();
            doorButtonLabel = doorButton.GetComponentInChildren<Text>();
            UiFactory.TextButton(root, "CameraButton", "視角",
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-120f, -135f),
                new Vector2(200f, 100f), ButtonBg, Color.white, 40,
                () => DriveInput.CameraPressed = true);

            // 觸控駕駛：左下轉向、右下油門/煞車
            TouchHoldButton.Create(root, "SteerLeft", "◀",
                TouchHoldButton.Channel.SteerLeft,
                new Vector2(0f, 0f), new Vector2(140f, 170f),
                new Vector2(220f, 240f), ButtonBg);
            TouchHoldButton.Create(root, "SteerRight", "▶",
                TouchHoldButton.Channel.SteerRight,
                new Vector2(0f, 0f), new Vector2(390f, 170f),
                new Vector2(220f, 240f), ButtonBg);
            TouchHoldButton.Create(root, "Brake", "煞車",
                TouchHoldButton.Channel.Brake,
                new Vector2(1f, 0f), new Vector2(-390f, 150f),
                new Vector2(220f, 200f), new Color(0.55f, 0.18f, 0.16f, 0.60f));
            TouchHoldButton.Create(root, "Throttle", "油門",
                TouchHoldButton.Channel.Throttle,
                new Vector2(1f, 0f), new Vector2(-140f, 170f),
                new Vector2(220f, 240f), new Color(0.16f, 0.45f, 0.25f, 0.60f));

            // v12 補齊按鈕：方向燈（左下上方）、暫停（左上側）、喇叭
            UiFactory.TextButton(root, "SignalLeft", "◀燈",
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(140f, 375f),
                new Vector2(220f, 110f), ButtonBg, new Color(1f, 0.75f, 0.30f), 42,
                () => DriveInput.SignalLeftPressed = true);
            UiFactory.TextButton(root, "SignalRight", "燈▶",
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(390f, 375f),
                new Vector2(220f, 110f), ButtonBg, new Color(1f, 0.75f, 0.30f), 42,
                () => DriveInput.SignalRightPressed = true);
            UiFactory.TextButton(root, "HornButton", "喇叭",
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-120f, -255f),
                new Vector2(200f, 90f), ButtonBg, Color.white, 38,
                () => DriveInput.HornPressed = true);
            extraBg = UiFactory.Panel(root, "ExtraBg", new Vector2(0f, 1f),
                new Vector2(0f, 1f), new Vector2(310f, -216f),
                new Vector2(600f, 48f), PanelBg).gameObject;
            extraLabel = UiFactory.Label(root, "Extra", "",
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(310f, -216f),
                new Vector2(580f, 48f), 32, new Color(1f, 0.90f, 0.60f),
                TextAnchor.MiddleLeft);
            signalLabel = UiFactory.Label(root, "SignalState", "",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -262f),
                new Vector2(500f, 64f), 48, new Color(1f, 0.72f, 0.20f));
            // v13 LED 跑馬燈（頂欄下方橘字黑底，台灣公車/捷運車內 LED 近似）
            // v26：左對齊＋遮罩裁切（原置中 Overflow，26 字視窗兩端被截斷，
            // 見 v25 driving/metro 截圖「迎搭乘…歡」）
            Image ledBar = UiFactory.Panel(root, "LedBar", new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -118f),
                new Vector2(900f, 28f), new Color(0.03f, 0.03f, 0.04f, 0.55f));
            ledBar.gameObject.AddComponent<RectMask2D>();
            ledLabel = UiFactory.Label(ledBar.transform, "Led", "",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(450f, 0f), new Vector2(880f, 28f), 26,
                new Color(1f, 0.55f, 0.15f), TextAnchor.MiddleLeft);
            // v21 時刻表加底板（原無底色、淺綠字壓建築立面不可讀）
            scheduleBg = UiFactory.Panel(root, "ScheduleBg", new Vector2(1f, 1f),
                new Vector2(1f, 1f), new Vector2(-330f, -160f),
                new Vector2(620f, 48f), PanelBg).gameObject;
            scheduleLabel = UiFactory.Label(root, "Schedule", "",
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-330f, -160f),
                new Vector2(600f, 48f), 34, new Color(0.65f, 0.95f, 0.70f),
                TextAnchor.MiddleRight);
            // v26：段位標籤移至煞車鈕上方（原 -600,440 漂在畫面中央右側，
            // 見 v25 metro 截圖「滑行」懸空無底板）
            notchLabel = UiFactory.Label(root, "Notch", "",
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-390f, 300f),
                new Vector2(340f, 80f), 58, new Color(1f, 0.80f, 0.35f));
            // v32 更多功能按鈕（左側）+ 功能面板（參考網頁版按鈕組，
            // 收合式避免駕駛畫面擁擠）：雙黃燈/車燈/雨刷/駐車/倒車檔/
            // LED切換/手動播報/小地圖
            UiFactory.TextButton(root, "MoreButton", "更多",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(105f, 60f),
                new Vector2(170f, 90f), ButtonBg, Color.white, 38,
                () => { if (morePanel != null)
                            morePanel.SetActive(!morePanel.activeSelf); });
            BuildMorePanel(root);
            BuildMinimap(root);
            BuildPause(root);
            BuildSummary(root);
            gameObject.SetActive(false);
        }

        void BuildMorePanel(Transform root)
        {
            RectTransform panel = UiFactory.Rect(root, "MorePanel",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(480f, -60f), new Vector2(560f, 760f));
            var bg = panel.gameObject.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.08f, 0.12f, 0.92f);
            morePanel = panel.gameObject;
            UiFactory.Label(panel, "Title", "車輛功能",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -52f),
                new Vector2(500f, 70f), 44, new Color(1f, 0.85f, 0.35f));
            string[] names = { "雙黃燈", "車燈", "雨刷", "駐車煞車",
                               "倒車檔", "LED", "播報", "小地圖",
                               "暫停", "回選單" };
            UnityEngine.Events.UnityAction[] actions =
            {
                () => DriveInput.HazardPressed = true,
                () => DriveInput.LightPressed = true,
                () => DriveInput.WiperPressed = true,
                () => DriveInput.ParkBrakePressed = true,
                () => DriveInput.ReversePressed = true,
                () => DriveInput.LedPressed = true,
                () => DriveInput.AnnouncePressed = true,
                () => DriveInput.MapPressed = true,
                () => DriveInput.PausePressed = true,
                () => DriveInput.MenuPressed = true,
            };
            for (int i = 0; i < names.Length; i++)
            {
                int col = i % 2, row = i / 2;
                Button b = UiFactory.TextButton(panel, "Func" + i, names[i],
                    new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(col == 0 ? -138f : 138f, -150f - row * 118f),
                    new Vector2(256f, 100f), ButtonBg, Color.white, 40,
                    actions[i]);
                funcLabels[names[i]] = b.GetComponentInChildren<Text>();
            }
            morePanel.SetActive(false);
        }

        // v32 右上小地圖（網頁版）：路線綠線、站點、下一站黃點、車輛箭頭
        void BuildMinimap(Transform root)
        {
            RectTransform holder = UiFactory.Rect(root, "Minimap",
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-135f, -330f), new Vector2(210f, 210f));
            var bg = holder.gameObject.AddComponent<Image>();
            bg.color = new Color(0.05f, 0.08f, 0.10f, 0.72f);
            bg.raycastTarget = false;
            minimapGo = holder.gameObject;
            minimapTex = new Texture2D(192, 192, TextureFormat.RGBA32, false);
            minimapPixels = new Color32[192 * 192];
            var raw = new GameObject("MinimapImage", typeof(RectTransform));
            raw.transform.SetParent(holder, false);
            var rawRect = (RectTransform)raw.transform;
            rawRect.anchorMin = Vector2.zero; rawRect.anchorMax = Vector2.one;
            rawRect.offsetMin = new Vector2(6f, 6f);
            rawRect.offsetMax = new Vector2(-6f, -6f);
            var rawImage = raw.AddComponent<RawImage>();
            rawImage.texture = minimapTex;
            rawImage.raycastTarget = false;
            UiFactory.Label(holder, "MapTitle", "小地圖",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f),
                new Vector2(200f, 44f), 32, new Color(0.80f, 0.90f, 1f));
        }

        /// <summary>v32 設定小地圖路線（出發時呼叫一次）。</summary>
        public void SetMinimapRoute(
            System.Collections.Generic.List<Vector2> path,
            System.Collections.Generic.List<Vector2> stops)
        {
            minimapPath = path;
            minimapStops = stops;
            minimapTimer = 0f;
        }

        public void SetMinimapTarget(int stopIndex) { minimapTarget = stopIndex; }

        void DrawMinimap(Vector2 vehiclePos, float headingDeg)
        {
            const int S = 192;
            var clear = new Color32(18, 28, 34, 255);
            for (int i = 0; i < minimapPixels.Length; i++) minimapPixels[i] = clear;
            const float scale = 0.22f; // 1m = 0.22px，視野約 ±436m
            System.Func<Vector2, Vector2> toPx = w => new Vector2(
                S * 0.5f + (w.x - vehiclePos.x) * scale,
                S * 0.5f + (w.y - vehiclePos.y) * scale);
            System.Action<int, int, Color32> plot = (x, y, c) =>
            {
                if (x >= 0 && x < S && y >= 0 && y < S)
                    minimapPixels[y * S + x] = c;
            };
            if (minimapPath != null)
            {
                var routeColor = new Color32(46, 230, 168, 255);
                for (int i = 1; i < minimapPath.Count; i++)
                {
                    Vector2 a = toPx(minimapPath[i - 1]);
                    Vector2 b = toPx(minimapPath[i]);
                    if ((a.x < -20 && b.x < -20) || (a.x > S + 20 && b.x > S + 20)
                        || (a.y < -20 && b.y < -20) || (a.y > S + 20 && b.y > S + 20))
                        continue;
                    int steps = Mathf.Max(1, (int)Vector2.Distance(a, b));
                    for (int s = 0; s <= steps; s++)
                    {
                        Vector2 p = Vector2.Lerp(a, b, (float)s / steps);
                        plot((int)p.x, (int)p.y, routeColor);
                        plot((int)p.x + 1, (int)p.y, routeColor);
                        plot((int)p.x, (int)p.y + 1, routeColor);
                    }
                }
            }
            if (minimapStops != null)
            {
                for (int i = 0; i < minimapStops.Count; i++)
                {
                    Vector2 p = toPx(minimapStops[i]);
                    Color32 c = i == minimapTarget
                        ? new Color32(255, 209, 102, 255)
                        : new Color32(230, 240, 255, 255);
                    int r = i == minimapTarget ? 4 : 2;
                    for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                        if (dx * dx + dy * dy <= r * r)
                            plot((int)p.x + dx, (int)p.y + dy, c);
                }
            }
            // 車輛箭頭（朝向 headingDeg，0=北/+z）
            float rad = headingDeg * Mathf.Deg2Rad;
            Vector2 fwd = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
            Vector2 right = new Vector2(fwd.y, -fwd.x);
            var carColor = new Color32(255, 120, 60, 255);
            for (int i = 0; i <= 10; i++)
            {
                float t = i / 10f;
                Vector2 c = new Vector2(S * 0.5f, S * 0.5f)
                            + fwd * (10f - t * 16f);
                float half = t * 6f;
                for (float o = -half; o <= half; o += 1f)
                {
                    Vector2 p = c + right * o;
                    plot((int)p.x, (int)p.y, carColor);
                }
            }
            minimapTex.SetPixels32(minimapPixels);
            minimapTex.Apply(false);
        }

        void BuildPause(Transform root)
        {
            RectTransform panel = UiFactory.Rect(root, "Pause",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(860f, 760f));
            var bg = panel.gameObject.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.08f, 0.12f, 0.94f);
            pausePanel = panel.gameObject;
            UiFactory.Label(panel, "Title", "暫停 / 設定",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -70f),
                new Vector2(700f, 90f), 56, new Color(1f, 0.85f, 0.35f));
            UiFactory.TextButton(panel, "Resume", "繼續駕駛",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 170f),
                new Vector2(560f, 110f), new Color(0.16f, 0.45f, 0.25f, 0.95f),
                Color.white, 46, () => DriveInput.PausePressed = true);
            Text announceBtn = null, shadowBtn = null;
            UiFactory.TextButton(panel, "AnnounceToggle", "播報：開",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 30f),
                new Vector2(560f, 100f), ButtonBg, Color.white, 42,
                () => { AnnounceOn = !AnnounceOn;
                        PlayerPrefs.SetInt("ksim_setting_voice", AnnounceOn ? 1 : 0); PlayerPrefs.Save();
                        if (announceBtn != null)
                            announceBtn.text = AnnounceOn ? "播報：開" : "播報：關"; });
            UiFactory.TextButton(panel, "ShadowToggle", "陰影：開",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -100f),
                new Vector2(560f, 100f), ButtonBg, Color.white, 42,
                () => { ShadowsOn = !ShadowsOn;
                        PlayerPrefs.SetInt("ksim_setting_shadow", ShadowsOn ? 1 : 0); PlayerPrefs.Save();
                        QualitySettings.shadows = ShadowsOn
                            ? ShadowQuality.All : ShadowQuality.Disable;
                        if (shadowBtn != null)
                            shadowBtn.text = ShadowsOn ? "陰影：開" : "陰影：關"; });
            UiFactory.TextButton(panel, "QuitToMenu", "回主畫面",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -240f),
                new Vector2(560f, 110f), new Color(0.55f, 0.20f, 0.18f, 0.95f),
                Color.white, 46, () => DriveInput.MenuPressed = true);
            foreach (Text t in panel.GetComponentsInChildren<Text>())
            {
                if (t.text == "播報：開") announceBtn = t;
                if (t.text == "陰影：開") shadowBtn = t;
            }
            pausePanel.SetActive(false);
        }

        public void SetPaused(bool paused)
        {
            Paused = paused;
            if (pausePanel != null) pausePanel.SetActive(paused);
        }

        void BuildSummary(Transform root)
        {
            RectTransform panel = UiFactory.Rect(root, "Summary",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(980f, 680f));
            var bg = panel.gameObject.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.08f, 0.12f, 0.94f);
            summaryPanel = panel.gameObject;
            UiFactory.Label(panel, "Title", "行程結算",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -70f),
                new Vector2(800f, 90f), 58, new Color(1f, 0.85f, 0.35f));
            summaryText = UiFactory.Label(panel, "Body", "",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 30f),
                new Vector2(860f, 420f), 42, Color.white);
            UiFactory.TextButton(panel, "BackButton", "回主選單",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 80f),
                new Vector2(420f, 110f), new Color(0.16f, 0.45f, 0.25f, 0.95f),
                Color.white, 46, () => DriveInput.MenuPressed = true);
            summaryPanel.SetActive(false);
        }

        void SetFuncLabel(string name, bool on)
        {
            Text label;
            if (funcLabels.TryGetValue(name, out label))
            {
                label.text = name + (on ? "：開" : "：關");
                label.color = on ? new Color(0.55f, 1f, 0.65f) : Color.white;
            }
        }

        public void Show() { gameObject.SetActive(true); }
        public void Hide()
        {
            gameObject.SetActive(false);
            DriveInput.ResetTouch();
        }

        public void ShowSubtitle(string text, float seconds = 4f)
        {
            subtitleLabel.text = text;
            if (subtitleBg != null) subtitleBg.SetActive(text.Length > 0);
            subtitleTimer = seconds;
        }

        public void ShowSummary(string text)
        {
            summaryText.text = text;
            summaryPanel.SetActive(true);
        }

        public void HideSummary() { summaryPanel.SetActive(false); }

        public void Apply(HudState state)
        {
            routeLabel.text = state.RouteLabel ?? "";
            nextStopLabel.text = state.NextStop ?? "";
            distanceLabel.text = state.DistanceM >= 1000f
                ? (state.DistanceM / 1000f).ToString("0.00") + " km"
                : Mathf.RoundToInt(Mathf.Max(0f, state.DistanceM)) + " m";
            speedLabel.text = Mathf.RoundToInt(state.SpeedKmh) + " km/h";
            // v33：票收併入 Info 同列，Extra 只留 ATP/偏離等警示，
            // 無警示時整列隱藏（頂部常駐由四層降為兩層）
            string extra = state.ExtraInfo ?? "";
            string fare = "";
            int sep = extra.IndexOf('　');
            if (extra.StartsWith("票收"))
            {
                fare = sep >= 0 ? extra.Substring(0, sep) : extra;
                extra = sep >= 0 ? extra.Substring(sep + 1) : "";
            }
            infoLabel.text = "乘客 " + state.PassengerCount
                             + "　滿意度 " + Mathf.RoundToInt(state.Satisfaction)
                             + (fare.Length > 0 ? "　" + fare : "");
            bellLabel.gameObject.SetActive(state.Bell);
            extraLabel.text = extra;
            if (extraBg != null) extraBg.SetActive(extraLabel.text.Length > 0);
            bool blink = (Time.unscaledTime % 0.9f) < 0.5f;
            signalLabel.text = state.TurnSignal < 0 && blink ? "◀ 方向燈"
                             : state.TurnSignal > 0 && blink ? "方向燈 ▶" : "";
            scheduleLabel.text = state.ScheduleLabel ?? "";
            if (scheduleBg != null)
                scheduleBg.SetActive(scheduleLabel.text.Length > 0);
            notchLabel.text = state.NotchLabel ?? "";
            // LED 跑馬燈：字元輪轉捲動（每 0.16 秒移一字）。
            // v26 視窗依估計字寬截取（實測全形 advance≈0.75 字級，
            // 半形≈0.42；上限 1140px，超出部分由 RectMask2D 裁切，
            // Android Noto CJK 全形=1em 時右端裁切即跑馬燈常態）。
            string led = state.LedText ?? "";
            if (led != ledSource)
            {
                ledSource = led;
                ledChangedAt = Time.unscaledTime;
            }
            if (ledSource.Length == 0) ledLabel.text = "";
            else
            {
                // v27：短訊息放得下就不捲動；長訊息換字後先停留 1.4 秒
                // 顯示開頭（原以全域時間捲動，進站當下常只看到句中片段，
                // 見 v26 截圖「搭乘　下一站…」），之後每 0.18 秒移一字。
                float fullWidth = 0f;
                foreach (char c in ledSource)
                    fullWidth += c < 0x2E80 ? 11f : 20f;
                float elapsed = Time.unscaledTime - ledChangedAt;
                string padded = ledSource + "　　　";
                int shift = fullWidth <= 860f || elapsed < 1.4f
                    ? 0
                    : (int)((elapsed - 1.4f) / 0.18f) % padded.Length;
                string window = padded.Substring(shift)
                                + padded.Substring(0, shift);
                float width = 0f;
                int count = 0;
                while (count < window.Length)
                {
                    float cw = window[count] < 0x2E80 ? 11f : 20f;
                    if (width + cw > 860f) break;
                    width += cw;
                    count++;
                }
                ledLabel.text = window.Substring(0, count);
            }
            doorButtonLabel.text = state.DoorsOpen ? "關門" : "開門";
            doorButtonImage.color = state.DoorsOpen
                ? new Color(0.60f, 0.35f, 0.12f, 0.85f)
                : state.InStopZone
                    ? new Color(0.20f, 0.70f, 0.32f, 0.90f)
                    : new Color(0.16f, 0.45f, 0.25f, 0.80f);
            arrowRect.gameObject.SetActive(state.ShowArrow);
            arrowRect.localRotation = Quaternion.Euler(0f, 0f, -state.ArrowAngleDeg);
            // v32 導航橫幅狀態配色（網頁版：接近/進站黃、偏離紅）
            navTextLabel.text = state.NavText ?? "";
            Color navColor = state.NavState == 2
                ? new Color(1f, 0.70f, 0.67f)
                : state.NavState == 1 || state.NavState == 3
                    ? new Color(1f, 0.82f, 0.40f)
                    : new Color(0.18f, 0.90f, 0.66f);
            navArrowImage.color = navColor;
            float arrowSize = state.NavState == 1 ? 72f : 62f;
            arrowRect.sizeDelta = new Vector2(arrowSize, arrowSize);
            navBannerBg.color = state.NavState == 2
                ? new Color(0.22f, 0.06f, 0.06f, 0.82f)
                : new Color(0.04f, 0.10f, 0.09f, 0.78f);
            // v32 功能按鈕開/關標籤
            SetFuncLabel("雙黃燈", state.Hazard);
            SetFuncLabel("車燈", state.Headlights);
            SetFuncLabel("雨刷", state.Wipers);
            SetFuncLabel("駐車煞車", state.ParkBrake);
            SetFuncLabel("倒車檔", state.ReverseGear);
            SetFuncLabel("小地圖", state.MapOn);
            if (funcLabels.ContainsKey("LED"))
                funcLabels["LED"].text = "LED：" + new[] { "自動", "下一站", "歡迎詞", "關" }
                    [Mathf.Clamp(state.LedMode, 0, 3)];
            if (minimapGo != null) minimapGo.SetActive(state.MapOn);
            minimapTimer -= Time.deltaTime;
            if (state.MapOn && minimapTimer <= 0f)
            {
                minimapTimer = 0.25f;
                DrawMinimap(state.MapVehiclePos, state.MapHeadingDeg);
            }
            if (subtitleTimer > 0f)
            {
                subtitleTimer -= Time.deltaTime;
                if (subtitleTimer <= 0f)
                {
                    subtitleLabel.text = "";
                    if (subtitleBg != null) subtitleBg.SetActive(false);
                }
            }
        }
    }
}
