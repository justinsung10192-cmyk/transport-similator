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
        string ledSource = "";
        float ledChangedAt; // v27：LED 換字時刻（先停留顯示開頭再捲動）
        public bool Paused { get; private set; }
        public bool AnnounceOn = true;
        public bool ShadowsOn = true;
        float subtitleTimer;
        Canvas canvas;

        static readonly Color PanelBg = new Color(0.05f, 0.07f, 0.10f, 0.62f);
        static readonly Color ButtonBg = new Color(0.10f, 0.13f, 0.18f, 0.55f);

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

            // 導航箭頭（頂部中央下方；v21 下移避開 LED 跑馬燈條）
            RectTransform arrowHolder = UiFactory.Rect(root, "ArrowHolder",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -252f), new Vector2(110f, 110f));
            UiFactory.Panel(arrowHolder, "Bg", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, PanelBg);
            arrowRect = UiFactory.Rect(arrowHolder, "Arrow",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(84f, 84f));
            var arrowImage = arrowRect.gameObject.AddComponent<Image>();
            arrowImage.sprite = UiFactory.ArrowSprite;
            arrowImage.color = new Color(0.45f, 0.95f, 0.55f);
            arrowImage.raycastTarget = false;

            // 右下速度 + 資訊（v21：速度表移到煞車鈕左側並加底板，
            // 原位置被喇叭/油門按鈕遮住不可讀，見 v20 截圖 QA）
            UiFactory.Panel(root, "SpeedBg", new Vector2(1f, 0f),
                new Vector2(1f, 0f), new Vector2(-665f, 170f),
                new Vector2(300f, 150f), PanelBg);
            speedLabel = UiFactory.Label(root, "Speed", "0 km/h",
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-665f, 170f),
                new Vector2(300f, 150f), 72, Color.white);
            UiFactory.Panel(root, "InfoBg", new Vector2(0f, 1f),
                new Vector2(0f, 1f), new Vector2(310f, -196f),
                new Vector2(600f, 56f), PanelBg);
            infoLabel = UiFactory.Label(root, "Info", "",
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(310f, -196f),
                new Vector2(580f, 56f), 36, new Color(0.85f, 0.90f, 0.95f),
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
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-120f, 90f),
                new Vector2(200f, 120f), new Color(0.16f, 0.45f, 0.25f, 0.80f),
                Color.white, 46, () => DriveInput.DoorPressed = true);
            doorButtonImage = doorButton.GetComponent<Image>();
            doorButtonLabel = doorButton.GetComponentInChildren<Text>();
            UiFactory.TextButton(root, "CameraButton", "視角",
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-120f, -60f),
                new Vector2(200f, 100f), ButtonBg, Color.white, 40,
                () => DriveInput.CameraPressed = true);
            UiFactory.TextButton(root, "MenuButton", "選單",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(105f, 170f),
                new Vector2(170f, 90f), ButtonBg, Color.white, 38,
                () => DriveInput.MenuPressed = true);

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
            UiFactory.TextButton(root, "PauseButton", "暫停",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(105f, 45f),
                new Vector2(170f, 90f), ButtonBg, Color.white, 38,
                () => DriveInput.PausePressed = true);
            UiFactory.TextButton(root, "HornButton", "喇叭",
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-120f, -195f),
                new Vector2(200f, 90f), ButtonBg, Color.white, 38,
                () => DriveInput.HornPressed = true);
            extraBg = UiFactory.Panel(root, "ExtraBg", new Vector2(0f, 1f),
                new Vector2(0f, 1f), new Vector2(310f, -256f),
                new Vector2(600f, 56f), PanelBg).gameObject;
            extraLabel = UiFactory.Label(root, "Extra", "",
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(310f, -256f),
                new Vector2(580f, 56f), 34, new Color(1f, 0.90f, 0.60f),
                TextAnchor.MiddleLeft);
            signalLabel = UiFactory.Label(root, "SignalState", "",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -345f),
                new Vector2(500f, 64f), 48, new Color(1f, 0.72f, 0.20f));
            // v13 LED 跑馬燈（頂欄下方橘字黑底，台灣公車/捷運車內 LED 近似）
            // v26：左對齊＋遮罩裁切（原置中 Overflow，26 字視窗兩端被截斷，
            // 見 v25 driving/metro 截圖「迎搭乘…歡」）
            Image ledBar = UiFactory.Panel(root, "LedBar", new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -132f),
                new Vector2(1180f, 52f), new Color(0.03f, 0.03f, 0.04f, 0.78f));
            ledBar.gameObject.AddComponent<RectMask2D>();
            ledLabel = UiFactory.Label(ledBar.transform, "Led", "",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(590f, 0f), new Vector2(1160f, 52f), 40,
                new Color(1f, 0.55f, 0.15f), TextAnchor.MiddleLeft);
            // v21 時刻表加底板（原無底色、淺綠字壓建築立面不可讀）
            scheduleBg = UiFactory.Panel(root, "ScheduleBg", new Vector2(1f, 1f),
                new Vector2(1f, 1f), new Vector2(-330f, -196f),
                new Vector2(620f, 56f), PanelBg).gameObject;
            scheduleLabel = UiFactory.Label(root, "Schedule", "",
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-330f, -196f),
                new Vector2(600f, 52f), 38, new Color(0.65f, 0.95f, 0.70f),
                TextAnchor.MiddleRight);
            // v26：段位標籤移至煞車鈕上方（原 -600,440 漂在畫面中央右側，
            // 見 v25 metro 截圖「滑行」懸空無底板）
            notchLabel = UiFactory.Label(root, "Notch", "",
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-390f, 300f),
                new Vector2(340f, 80f), 58, new Color(1f, 0.80f, 0.35f));
            BuildPause(root);
            BuildSummary(root);
            gameObject.SetActive(false);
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
                        if (announceBtn != null)
                            announceBtn.text = AnnounceOn ? "播報：開" : "播報：關"; });
            UiFactory.TextButton(panel, "ShadowToggle", "陰影：開",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -100f),
                new Vector2(560f, 100f), ButtonBg, Color.white, 42,
                () => { ShadowsOn = !ShadowsOn;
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
            infoLabel.text = "乘客 " + state.PassengerCount
                             + "　滿意度 " + Mathf.RoundToInt(state.Satisfaction);
            bellLabel.gameObject.SetActive(state.Bell);
            extraLabel.text = state.ExtraInfo ?? "";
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
                    fullWidth += c < 0x2E80 ? 17f : 30f;
                float elapsed = Time.unscaledTime - ledChangedAt;
                string padded = ledSource + "　　　";
                int shift = fullWidth <= 1140f || elapsed < 1.4f
                    ? 0
                    : (int)((elapsed - 1.4f) / 0.18f) % padded.Length;
                string window = padded.Substring(shift)
                                + padded.Substring(0, shift);
                float width = 0f;
                int count = 0;
                while (count < window.Length)
                {
                    float cw = window[count] < 0x2E80 ? 17f : 30f;
                    if (width + cw > 1140f) break;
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
