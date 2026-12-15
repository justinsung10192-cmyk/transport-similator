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
        /// <summary>v68 手動檢查更新。</summary>
        public event Action CheckUpdateSelected;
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
                Vector2.zero, Vector2.zero, new Color(0.03f, 0.05f, 0.09f, 0.62f));
            // 頂欄：標題左、版本徽章右，資訊一眼明確
            UiFactory.Panel(root, "TopBar", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -95f), new Vector2(0f, 190f),
                new Color(0.05f, 0.08f, 0.13f, 0.92f));
            UiFactory.Panel(root, "TopAccent", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -193f), new Vector2(0f, 6f),
                new Color(0.95f, 0.55f, 0.15f, 0.95f));
            UiFactory.Label(root, "Title", "高雄交通模擬器",
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(470f, -78f),
                new Vector2(820f, 105f), 84, Color.white, TextAnchor.MiddleLeft);
            UiFactory.Label(root, "Subtitle", "公車 83 一心自強幹線 ・ 捷運紅線 ・ 真實地圖資料",
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(470f, -155f),
                new Vector2(820f, 55f), 36, new Color(0.78f, 0.85f, 0.92f),
                TextAnchor.MiddleLeft);
            UiFactory.Panel(root, "VersionBadge", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-230f, -95f), new Vector2(380f, 110f),
                new Color(0.10f, 0.16f, 0.24f, 0.95f));
            UiFactory.Label(root, "VersionText",
                "版本 v" + UpdateChecker.CurrentVersionName
                + "（" + UpdateChecker.CurrentVersionCode + "）\n自動更新",
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-230f, -95f),
                new Vector2(370f, 100f), 34, new Color(0.85f, 0.92f, 0.98f));

            UiFactory.Label(root, "PickRoute", "選擇路線開始駕駛",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -248f),
                new Vector2(900f, 60f), 44, Color.white);
            var busColor = new Color(0.16f, 0.13f, 0.10f, 0.94f);
            var mrtColor = new Color(0.16f, 0.09f, 0.11f, 0.94f);
            routeButtons = new[]
            {
                RouteCard(root, "BusOut", "83", new Color(0.95f, 0.55f, 0.15f),
                    "83 去程", "中崙四路 → 高雄車站 ・ 46 站\n去程不停七賢路口",
                    new Vector2(-440f, 185f), busColor,
                    () => Select("bus_83", "outbound")),
                RouteCard(root, "BusRet", "83", new Color(0.95f, 0.55f, 0.15f),
                    "83 返程", "高雄車站 → 中崙四路 ・ 45 站",
                    new Vector2(440f, 185f), busColor,
                    () => Select("bus_83", "return")),
                RouteCard(root, "MrtSN", "紅線", new Color(0.85f, 0.20f, 0.24f),
                    "捷運紅線 北上", "小港 → 岡山車站 ・ 25 站\n地下轉高架 ・ 真人廣播",
                    new Vector2(-440f, -45f), mrtColor,
                    () => Select("mrt_red", "south_to_north")),
                RouteCard(root, "MrtNS", "紅線", new Color(0.85f, 0.20f, 0.24f),
                    "捷運紅線 南下", "岡山車站 → 小港 ・ 25 站",
                    new Vector2(440f, -45f), mrtColor,
                    () => Select("mrt_red", "north_to_south")),
            };

            // 狀態列（資料包/載入狀態由 App 以 SetStatus 更新）
            UiFactory.Panel(root, "StatusCard", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 168f), new Vector2(1500f, 72f),
                new Color(0.06f, 0.10f, 0.16f, 0.88f));
            statusLabel = UiFactory.Label(root, "Status", "載入資料中…",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 168f),
                new Vector2(1460f, 64f), 38, new Color(0.90f, 0.94f, 0.98f));
            UiFactory.Label(root, "Credits",
                "地圖資料 © OpenStreetMap contributors（ODbL 1.0）・建築高度多為估計，詳見「使用者條款」",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 42f),
                new Vector2(1700f, 50f), 30, new Color(0.72f, 0.78f, 0.84f));
            // 底部明確按鈕列
            var navColor = new Color(0.10f, 0.15f, 0.22f, 0.94f);
            UiFactory.TextButton(root, "HowTo", "玩法說明",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-675f, 105f),
                new Vector2(420f, 78f), navColor, Color.white, 40,
                () => ShowInfo("玩法說明", HowToText, false));
            UiFactory.TextButton(root, "Settings", "設定",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-225f, 105f),
                new Vector2(420f, 78f), navColor, Color.white, 40, ShowSettings);
            UiFactory.TextButton(root, "CheckUpdate", "檢查更新",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(225f, 105f),
                new Vector2(420f, 78f), navColor, Color.white, 40,
                () => { if (CheckUpdateSelected != null) CheckUpdateSelected();
                        else SetStatus("更新檢查未接線"); });
            UiFactory.TextButton(root, "Terms", "使用者條款",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(675f, 105f),
                new Vector2(420f, 78f), navColor, Color.white, 40,
                () => ShowInfo("使用者條款", TermsText, false));
            continueButton = UiFactory.TextButton(root, "ContinueDuty",
                "繼續上次勤務",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 245f), new Vector2(760f, 84f),
                new Color(0.16f, 0.50f, 0.28f, 0.95f), Color.white, 42,
                () => { if (ContinueSelected != null) ContinueSelected(); });
            continueLabel = continueButton.GetComponentInChildren<Text>();
            gateRetryButton = UiFactory.TextButton(root, "GateRetry",
                "重新下載地圖資料包",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 245f), new Vector2(760f, 84f),
                new Color(0.85f, 0.48f, 0.14f, 0.97f), Color.white, 42,
                () => { if (GateRetrySelected != null) GateRetrySelected(); });
            gateRetryButton.gameObject.SetActive(false);
            RefreshContinue();
            BuildBriefing(root);
            BuildInfoPanel(root);
            if (PlayerPrefs.GetInt("ksim_terms_v1", 0) != 1)
                ShowInfo("使用者條款", TermsText, true);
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
            if (PlayerPrefs.GetInt("ksim_terms_v1", 0) != 1)
            { ShowInfo("使用者條款", TermsText, true); return; }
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


        Button RouteCard(Transform root, string name, string badge, Color accent,
            string title, string detail, Vector2 pos, Color bg,
            UnityEngine.Events.UnityAction onClick)
        {
            Button b = UiFactory.TextButton(root, name, "",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos,
                new Vector2(840f, 200f), bg, Color.white, 44, onClick);
            Transform t = b.transform;
            UiFactory.Panel(t, "AccentBar", new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(10f, 0f), new Vector2(20f, 0f), accent);
            UiFactory.Panel(t, "Badge", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(115f, 0f), new Vector2(150f, 110f), accent);
            UiFactory.Label(t, "BadgeText", badge,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(115f, 0f),
                new Vector2(150f, 100f), 48, Color.white);
            UiFactory.Label(t, "CardTitle", title,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(470f, 48f),
                new Vector2(560f, 70f), 52, Color.white, TextAnchor.MiddleLeft);
            UiFactory.Label(t, "CardDetail", detail,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(470f, -38f),
                new Vector2(560f, 90f), 36, new Color(0.82f, 0.87f, 0.92f),
                TextAnchor.MiddleLeft);
            return b;
        }

        // ---- 資訊面板（玩法/設定/法律文件共用，可捲動）----
        GameObject infoPanel;
        Text infoTitle, infoBody, infoAgreeLabel;
        RectTransform infoContent;
        bool infoIsConsent;

        void BuildInfoPanel(Transform root)
        {
            RectTransform panel = UiFactory.Rect(root, "InfoPanel",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1240f, 860f));
            var bg = panel.gameObject.AddComponent<Image>();
            bg.color = new Color(0.05f, 0.07f, 0.11f, 0.98f);
            infoPanel = panel.gameObject;
            infoTitle = UiFactory.Label(panel, "InfoTitle", "",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -62f),
                new Vector2(1100f, 80f), 54, Color.white);
            // 法律分頁
            string[] tabs = { "使用者條款", "隱私說明", "免責聲明", "資料來源與致謝" };
            string[] texts = { TermsText, PrivacyText, DisclaimerText, CreditsText };
            for (int i = 0; i < tabs.Length; i++)
            {
                int idx = i;
                UiFactory.TextButton(panel, "Tab" + i, tabs[i],
                    new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(-450f + i * 300f, -150f), new Vector2(280f, 72f),
                    new Color(0.12f, 0.18f, 0.26f, 0.95f), Color.white, 34,
                    () => ShowInfo(tabs[idx], texts[idx], infoIsConsent));
            }
            // ScrollRect 捲動區
            RectTransform viewport = UiFactory.Rect(panel, "Viewport",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -60f), new Vector2(1120f, 500f));
            var vpImage = viewport.gameObject.AddComponent<Image>();
            vpImage.color = new Color(0.08f, 0.11f, 0.16f, 1f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            infoContent = UiFactory.Rect(viewport, "Content",
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                Vector2.zero, new Vector2(0f, 500f));
            infoContent.pivot = new Vector2(0.5f, 1f);
            infoBody = UiFactory.Label(infoContent, "Body", "",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -20f),
                new Vector2(1040f, 460f), 38, new Color(0.92f, 0.94f, 0.96f),
                TextAnchor.UpperLeft);
            infoBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            infoBody.rectTransform.pivot = new Vector2(0.5f, 1f);
            infoBody.rectTransform.anchoredPosition = new Vector2(0f, -20f);
            scroll.viewport = viewport;
            scroll.content = infoContent;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            Button agree = UiFactory.TextButton(panel, "InfoClose", "關閉",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 72f),
                new Vector2(520f, 96f), new Color(0.16f, 0.50f, 0.28f, 0.97f),
                Color.white, 46, () =>
                {
                    if (infoIsConsent)
                    {
                        PlayerPrefs.SetInt("ksim_terms_v1", 1);
                        PlayerPrefs.Save();
                        infoIsConsent = false;
                    }
                    infoPanel.SetActive(false);
                });
            infoAgreeLabel = agree.GetComponentInChildren<Text>();
            infoPanel.SetActive(false);
        }

        void ShowInfo(string title, string body, bool consent)
        {
            infoIsConsent = consent;
            infoTitle.text = title;
            infoBody.text = body;
            // 依文字長度估算內容高度供捲動（每行約 26 字、行高 52）
            int lines = 0;
            foreach (string line in body.Split('\n'))
                lines += Mathf.Max(1, Mathf.CeilToInt(line.Length / 26f));
            float h = Mathf.Max(500f, lines * 52f + 60f);
            infoContent.sizeDelta = new Vector2(0f, h);
            infoBody.rectTransform.sizeDelta = new Vector2(1040f, h - 40f);
            infoContent.anchoredPosition = Vector2.zero;
            infoAgreeLabel.text = consent ? "我已閱讀並同意，開始使用" : "關閉";
            infoPanel.SetActive(true);
            infoPanel.transform.SetAsLastSibling();
        }

        void ShowSettings()
        {
            bool voice = PlayerPrefs.GetInt("ksim_setting_voice", 1) == 1;
            bool shadow = PlayerPrefs.GetInt("ksim_setting_shadow", 1) == 1;
            ShowInfo("設定",
                "播報：" + (voice ? "開" : "關") + "（駕駛中暫停選單可切換，設定會保存）\n"
                + "陰影：" + (shadow ? "開" : "關") + "（駕駛中暫停選單可切換）\n\n"
                + "版本 v" + UpdateChecker.CurrentVersionName
                + "（" + UpdateChecker.CurrentVersionCode + "）\n"
                + "資料包：地圖 / 廣播 / 模型於首次開啟自動下載，之後只更新有變的包。\n"
                + "更新：主頁「檢查更新」或啟動時自動檢查，下載後開啟系統安裝，資料保留。\n\n"
                + "操作：畫面按鈕駕駛，滑動環顧。",
                false);
        }

        const string HowToText =
            "玩法說明\n\n"
            + "1. 選路線後看勤務簡報，按「出勤」開始駕駛。\n"
            + "2. 油門/煞車/左右轉向用畫面按鈕（鍵盤亦可），滑動畫面環顧四周。\n"
            + "3. 公車：招手停靠、按鈴下車；靠站停妥後開門，乘客自動上下車刷卡。\n"
            + "4. 轉彎記得打方向燈；下車鈴亮起代表有人要下車。\n"
            + "5. 捷運：主控手柄段位 P1-P4 / B1-B6 / EB，注意 ATP 限速、車門連鎖與停車位置。\n"
            + "6. 依時刻表行駛，終點結算評級 S/A/B/C/D。\n"
            + "7. 勤務中途離開可從主頁「繼續上次勤務」接續。";

        const string TermsText =
            "使用者條款\n\n"
            + "1. 本遊戲為非官方模擬作品，與高雄市政府、統聯客運、高雄捷運公司無關，"
            + "不代表任何官方資訊；路線、站名、時刻表僅供遊戲參考，實際乘車請以官方公告為準。\n"
            + "2. 遊戲內建築、招牌、車輛為程式建模近似還原，非實景攝影；建築高度多為估計，"
            + "與現實可能有差異。\n"
            + "3. 請勿在駕駛真實車輛時遊玩；遊玩時注意周遭環境安全。\n"
            + "4. 本遊戲以現況提供，不保證無錯誤或不中斷；更新與資料包下載需網路連線，"
            + "流量費用由使用者自行負擔。\n"
            + "5. 遊戲存檔保存在本機；解除安裝將清除存檔與已下載資料包。\n"
            + "6. 繼續使用即表示同意本條款、隱私說明與免責聲明。";

        const string PrivacyText =
            "隱私說明\n\n"
            + "1. 本遊戲不需註冊帳號，不收集姓名、電話、地址等個人資料。\n"
            + "2. 勤務存檔與設定保存在本機（PlayerPrefs），不上傳伺服器。\n"
            + "3. 檢查更新與下載資料包時會連線至 GitHub / Cloudflare，"
            + "該服務可能記錄一般連線資訊（如 IP），依其隱私政策處理。\n"
            + "4. 本遊戲不含廣告追蹤與第三方分析 SDK。";

        const string DisclaimerText =
            "免責聲明\n\n"
            + "1. 本遊戲內容僅供娛樂與學習，不構成行車、乘車或任何專業建議。\n"
            + "2. 因使用本遊戲所生之任何直接或間接損失，開發者不負賠償責任，"
            + "但法律另有強制規定者不在此限。\n"
            + "3. 店家名稱、標誌等商標權利歸各權利人所有，遊戲內呈現僅為還原街景。";

        const string CreditsText =
            "資料來源與致謝\n\n"
            + "・地圖資料 © OpenStreetMap contributors，依 ODbL 1.0 授權使用。\n"
            + "・高雄車站舊站模型由 Meshy AI 依 Wikimedia Commons 照片生成，"
            + "依 CC BY 4.0 授權使用，照片作者與授權見 Wikimedia Commons。\n"
            + "・捷運廣播為真人錄音片段，僅供遊戲內播報。\n"
            + "・路線與站序參考公開路線資訊查證整理，站距與時刻表為遊戲估計。\n"
            + "・感謝所有提供公開資料與回報問題的玩家。";

        public void Show() { RefreshContinue(); gameObject.SetActive(true); }
        public void Hide() { gameObject.SetActive(false); }
    }
}
