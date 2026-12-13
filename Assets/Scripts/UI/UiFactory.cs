using KaohsiungSim.Core;
using UnityEngine;
using UnityEngine.UI;

namespace KaohsiungSim.UI
{
    /// <summary>
    /// uGUI 程序建構工具：場景不需手動拖 UI，全部程式生成。
    /// 文字用系統動態字型（CJK），不用 TMP 預設字型（無中文字形）。
    /// </summary>
    public static class UiFactory
    {
        public static Canvas CreateCanvas(string name, int sortingOrder)
        {
            var go = new GameObject(name);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        /// <summary>錨點定位矩形：anchor 為 (0..1,0..1)，pos/size 為參考解析度像素。</summary>
        public static RectTransform Rect(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
            return rect;
        }

        public static Image Panel(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Color color)
        {
            RectTransform rect = Rect(parent, name, anchorMin, anchorMax, pos, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Text Label(Transform parent, string name, string text,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size,
            int fontSize, Color color, TextAnchor alignment = TextAnchor.MiddleCenter)
        {
            RectTransform rect = Rect(parent, name, anchorMin, anchorMax, pos, size);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = SimMaterials.UiFont;
            label.text = text;
            label.fontSize = fontSize;
            label.color = color;
            label.alignment = alignment;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            return label;
        }

        public static Button TextButton(Transform parent, string name, string text,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size,
            Color bg, Color fg, int fontSize, UnityEngine.Events.UnityAction onClick)
        {
            RectTransform rect = Rect(parent, name, anchorMin, anchorMax, pos, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = bg;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(
                Mathf.Min(1f, bg.r + 0.12f), Mathf.Min(1f, bg.g + 0.12f),
                Mathf.Min(1f, bg.b + 0.12f), bg.a);
            colors.pressedColor = new Color(bg.r * 0.75f, bg.g * 0.75f, bg.b * 0.75f, bg.a);
            button.colors = colors;
            if (onClick != null) button.onClick.AddListener(onClick);
            Label(rect, "Text", text, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, fontSize, fg);
            return button;
        }

        /// <summary>程序生成導航箭頭 sprite（避免依賴字型箭頭字形）。</summary>
        static Sprite arrowSprite;
        public static Sprite ArrowSprite
        {
            get
            {
                if (arrowSprite != null) return arrowSprite;
                const int size = 128;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // 朝上三角形箭頭 + 尾桿
                    float cx = size * 0.5f;
                    bool inHead = y > size * 0.42f
                        && Mathf.Abs(x - cx) < (size - y) * 0.62f;
                    bool inShaft = y <= size * 0.55f && Mathf.Abs(x - cx) < size * 0.13f;
                    pixels[y * size + x] = (inHead || inShaft)
                        ? new Color32(255, 255, 255, 255)
                        : new Color32(0, 0, 0, 0);
                }
                tex.SetPixels32(pixels);
                tex.Apply();
                arrowSprite = Sprite.Create(tex, new Rect(0, 0, size, size),
                    new Vector2(0.5f, 0.5f));
                return arrowSprite;
            }
        }
    }
}
