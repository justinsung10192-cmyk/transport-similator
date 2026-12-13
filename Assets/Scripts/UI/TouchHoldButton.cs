using KaohsiungSim.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KaohsiungSim.UI
{
    /// <summary>
    /// 觸控按住按鈕（油門/煞車/左右轉向）：按下寫入 DriveInput.Touch*，放開歸零。
    /// 觸控抽象介面的一部分；鍵盤 WASD 不在畫面顯示任何提示（使用者規格）。
    /// </summary>
    public class TouchHoldButton : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public enum Channel { Throttle, Brake, SteerLeft, SteerRight }

        public Channel Kind;
        Image image;
        Color normalColor;

        public static TouchHoldButton Create(Transform parent, string name, string label,
            Channel kind, Vector2 anchor, Vector2 pos, Vector2 size, Color bg)
        {
            RectTransform rect = UiFactory.Rect(parent, name, anchor, anchor, pos, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = bg;
            UiFactory.Label(rect, "Text", label, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, 44, Color.white);
            var button = rect.gameObject.AddComponent<TouchHoldButton>();
            button.Kind = kind;
            button.image = image;
            button.normalColor = bg;
            return button;
        }

        void SetValue(float value)
        {
            switch (Kind)
            {
                case Channel.Throttle: DriveInput.TouchThrottle = value; break;
                case Channel.Brake: DriveInput.TouchBrake = value; break;
                case Channel.SteerLeft: DriveInput.TouchSteer = -value; break;
                case Channel.SteerRight: DriveInput.TouchSteer = value; break;
            }
            if (image != null)
                image.color = value > 0f
                    ? new Color(normalColor.r + 0.18f, normalColor.g + 0.18f,
                                normalColor.b + 0.18f, 0.85f)
                    : normalColor;
        }

        public void OnPointerDown(PointerEventData eventData) { SetValue(1f); }
        public void OnPointerUp(PointerEventData eventData) { SetValue(0f); }
        public void OnPointerExit(PointerEventData eventData) { SetValue(0f); }
        void OnDisable() { SetValue(0f); }
    }
}
