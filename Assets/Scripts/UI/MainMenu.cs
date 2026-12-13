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

        Text statusLabel;
        Button[] routeButtons;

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
            SetInteractable(false);
        }

        void Select(string routeId, string directionKey)
        {
            if (RouteSelected != null) RouteSelected(routeId, directionKey);
        }

        public void SetStatus(string text) { statusLabel.text = text; }

        public void SetInteractable(bool interactable)
        {
            if (routeButtons == null) return;
            foreach (Button b in routeButtons) b.interactable = interactable;
        }

        public void Show() { gameObject.SetActive(true); }
        public void Hide() { gameObject.SetActive(false); }
    }
}
