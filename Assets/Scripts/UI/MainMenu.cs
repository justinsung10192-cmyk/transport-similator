using System;
using UnityEngine;
using UnityEngine.UI;

namespace KaohsiungSim.UI
{
    /// <summary>
    /// 主選單：選擇 83（去/返）或紅線（雙向）。透過回呼通知 App，
    /// UI 不依賴 App（asmdef 依賴方向正確）。含 ODbL 授權標註（必須保留）。
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        /// <summary>參數：routeId（bus_83/mrt_red）、directionKey。</summary>
        public event Action<string, string> RouteSelected;
        /// <summary>v13 繼續未完成勤務（讀取存檔）。</summary>
        public event Action ContinueSelected;
        /// <summary>必要資料包閘門重試（無地圖且下載失敗時顯示）。</summary>
        public event Action GateRetrySelected;
        Button continueButton;
        Text continueLabel;
        Button gateRetryButton;

        Text statusLabel;
        Button[] routeButtons;
        GameObject briefingPanel;
        Text briefingText;
        string pendingRoute, pendingDir;

        public void Build()
        {
            Canvas canvas = UiFactory.CreateCanvas("MainMenu", 20);
            canvas.transform.SetParent(transform, false);
            Transform root = canvas.transform;

            UiFactory.Panel(root, "Shade", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, new Color(0.04f, 0.06f, 0.10f, 0.45f));
            UiFactory.Label(root, "Title", "高雄交通模擬器",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -130f),
                new Vector2(1200f, 130f), 96, Color.white);
            UiFactory.Label(root, "Subtitle", "公車 83 一心自強幹線 ・ 捷運紅線",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -235f),
                new Vector2(1200f, 70f), 44, new Color(0.85f, 0.90f, 0.95f));

            var busColor = new Color(0.85f, 0.48f, 0.14f, 0.92f);
            var mrtColor = new Color(0.72f, 0.14f, 0.18f, 0.92f);
            routeButtons = new[]
            {
                UiFactory.TextButton(root, "BusOut", "83 去程\n中崙四路 → 高雄車站（46 站）",
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-430f, 150f),
                    new Vector2(800f, 190f), busColor, Color.white, 46,
                    () => Select("bus_83", "outbound")),
                UiFactory.TextButton(root, "BusRet", "83 返程\n高雄車站 → 中崙四路（45 站）",
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(430f, 150f),
                    new Vector2(800f, 190f), busColor, Color.white, 46,
                    () => Select("bus_83", "return")),
                UiFactory.TextButton(root, "MrtSN", "捷運紅線\n小港 → 岡山車站（25 站）",
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-430f, -80f),
                    new Vector2(800f, 190f), mrtColor, Color.white, 46,
                    () => Select("mrt_red", "south_to_north")),
                UiFactory.TextButton(root, "MrtNS", "捷運紅線\n岡山車站 → 小港（25 站）",
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(430f, -80f),
                    new Vector2(800f, 190f), mrtColor, Color.white, 46,
                    () => Select("mrt_red", "north_to_south")),
            };

            statusLabel = UiFactory.Label(root, "Status", "載入資料中…",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 150f),
                new Vector2(1500f, 64f), 40, new Color(0.90f, 0.92f, 0.95f));
            UiFactory.Label(root, "Credits",
                "地圖資料 © OpenStreetMap contributors（ODbL 1.0）・建築高度多為估計，見遊戲內說明",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 62f),
                new Vector2(1700f, 56f), 32, new Color(0.75f, 0.80f, 0.85f));
            // v12 玩法說明 + 出勤簡報（勤務流程：選路線→簡報→出勤）
            UiFactory.TextButton(root, "HowTo", "玩法說明",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 235f),
                new Vector2(420f, 84f), new Color(0.12f, 0.16f, 0.22f, 0.85f),
                Color.white, 40, () => ShowBriefing(null, null,
                    "玩法說明\n\n油門/煞車/左右轉向：畫面按鈕（鍵盤亦可）\n"
                    + "靠站停妥後開門上下客，乘客自動刷卡\n"
                    + "轉彎記得打方向燈；下車鈴亮起代表有人要下車\n"
                    + "捷運注意 ATP 限速與停車位置\n"
                    + "終點結算評級 S/A/B/C/D"));
            // v13 繼續勤務（有存檔才顯示）
            continueButton = UiFactory.TextButton(root, "ContinueDuty",
                "繼續上次勤務",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 330f), new Vector2(720f, 92f),
                new Color(0.16f, 0.50f, 0.28f, 0.95f), Color.white, 44,
                () => { if (ContinueSelected != null) ContinueSelected(); });
            continueLabel = continueButton.GetComponentInChildren<Text>();
            gateRetryButton = UiFactory.TextButton(root, "GateRetry",
                "重新下載地圖資料包",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 330f), new Vector2(720f, 92f),
                new Color(0.85f, 0.48f, 0.14f, 0.97f), Color.white, 44,
                () => { if (GateRetrySelected != null) GateRetrySelected(); });
            gateRetryButton.gameObject.SetActive(false);
            RefreshContinue();
            BuildBriefing(root);
            SetInteractable(false);
        }

        void BuildBriefing(Transform root)
        {
            RectTransform panel = UiFactory.Rect(root, "Briefing",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1080f, 720f));
            var bg = panel.gameObject.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.08f, 0.12f, 0.96f);
            briefingPanel = panel.gameObject;
            briefingText = UiFactory.Label(panel, "Body", "",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 90f),
                new Vector2(940f, 460f), 44, Color.white);
            UiFactory.TextButton(panel, "StartDuty", "出勤",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-260f, 85f),
                new Vector2(440f, 110f), new Color(0.16f, 0.50f, 0.28f, 0.97f),
                Color.white, 50, () =>
                {
                    briefingPanel.SetActive(false);
                    if (pendingRoute != null && RouteSelected != null)
                        RouteSelected(pendingRoute, pendingDir);
                });
            UiFactory.TextButton(panel, "CancelBriefing", "返回",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(260f, 85f),
                new Vector2(440f, 110f), new Color(0.30f, 0.32f, 0.36f, 0.97f),
                Color.white, 50, () => briefingPanel.SetActive(false));
            briefingPanel.SetActive(false);
        }

        void ShowBriefing(string routeId, string dirKey, string text)
        {
            pendingRoute = routeId; pendingDir = dirKey;
            briefingText.text = text;
            briefingPanel.SetActive(true);
        }

        void Select(string routeId, string directionKey)
        {
            string text = routeId == "bus_83"
                ? "勤務簡報：83 一心自強幹線\n\n"
                  + (directionKey == "outbound"
                      ? "去程 中崙四路 → 高雄車站（46 站）\n去程不停七賢路口"
                      : "返程 高雄車站 → 中崙四路（45 站）")
                  + "\n招手停靠、按鈴下車、上下車刷卡（月票/QR/鎖卡解卡）"
                  + "\n轉彎打方向燈，靠站停妥再開門\n依時刻表行駛，勿早到勿晚點"
                : "勤務簡報：捷運紅線\n\n"
                  + (directionKey == "south_to_north"
                      ? "小港（地下）→ 岡山車站（25 站）"
                      : "岡山車站 → 小港（25 站）")
                  + "\nR3-R16 地下、R17 起高架\n主控手柄段位：按住油門進 P1-P4、"
                  + "按住煞車退至 B1-B6/EB，放開保持段位"
                  + "\n注意 ATP 限速、車門連鎖、停車誤差與時刻表\n真人廣播播報";
            ShowBriefing(routeId, directionKey, text);
        }

        public void SetStatus(string text) { statusLabel.text = text; }

        public void SetInteractable(bool interactable)
        {
            if (routeButtons == null) return;
            foreach (Button b in routeButtons) b.interactable = interactable;
            if (continueButton != null) continueButton.interactable = interactable;
        }

        /// <summary>閘門阻塞時顯示重試鈕（取代繼續勤務位置，避免重疊）。</summary>
        public void SetGateRetryVisible(bool visible)
        {
            if (gateRetryButton != null)
                gateRetryButton.gameObject.SetActive(visible);
            if (visible && continueButton != null)
                continueButton.gameObject.SetActive(false);
            else if (!visible) RefreshContinue();
        }

        /// <summary>v13 依存檔更新繼續勤務按鈕（App 回選單時呼叫）。</summary>
        public void RefreshContinue()
        {
            if (continueButton == null) return;
            bool has = PlayerPrefs.GetInt("ksim_save", 0) == 1;
            continueButton.gameObject.SetActive(has);
            if (has && continueLabel != null)
                continueLabel.text = "繼續上次勤務（"
                    + PlayerPrefs.GetString("ksim_route_label", "勤務")
                    + " 第 " + PlayerPrefs.GetInt("ksim_target", 1) + " 站）";
        }

        public void Show() { RefreshContinue(); gameObject.SetActive(true); }
        public void Hide() { gameObject.SetActive(false); }
    }
}
