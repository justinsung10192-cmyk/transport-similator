using UnityEngine;
using UnityEngine.InputSystem;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// 駕駛輸入抽象：鍵盤 WASD 四鍵（油門/煞車/左/右，畫面不顯示提示——使用者規格）
    /// 與觸控按鈕（UI 模組寫入 Touch* 欄位）合併成同一組數值，載具只讀這裡。
    /// 開關門/視角/選單為 UI 按鈕觸發的一次性事件旗標，由 App 消費。
    /// 使用 InputSystem 套件（Packages/manifest 已含 com.unity.inputsystem）；
    /// Editor 設定腳本會把 Active Input Handling 設為 Both，確保鍵盤與 uGUI 觸控同時可用。
    /// </summary>
    public static class DriveInput
    {
        // 觸控按鈕寫入（0/1 或 -1..1）
        public static float TouchThrottle;
        public static float TouchBrake;
        public static float TouchSteer;

        // 鍵盤寫入
        static float kbThrottle, kbBrake, kbSteer;

        // 一次性事件（UI 按鈕設定，App 讀取後清除）
        public static bool DoorPressed;
        public static bool CameraPressed;
        public static bool MenuPressed;
        public static bool PausePressed;
        public static bool SignalLeftPressed;
        public static bool SignalRightPressed;
        public static bool HornPressed;
        // v32 補齊功能按鈕（參考網頁版）：雙黃燈/車燈/雨刷/駐車煞車/
        // 倒車檔/LED切換/手動播報/小地圖開關
        public static bool HazardPressed;
        public static bool LightPressed;
        public static bool WiperPressed;
        public static bool ParkBrakePressed;
        public static bool ReversePressed;
        public static bool LedPressed;
        public static bool AnnouncePressed;
        public static bool MapPressed;

        public static float Throttle { get { return Mathf.Clamp01(Mathf.Max(kbThrottle, TouchThrottle)); } }
        public static float Brake { get { return Mathf.Clamp01(Mathf.Max(kbBrake, TouchBrake)); } }
        public static float Steer { get { return Mathf.Clamp(kbSteer + TouchSteer, -1f, 1f); } }

        /// <summary>每幀呼叫一次。只讀 WASD，不讀其他駕駛鍵。</summary>
        public static void PollKeyboard()
        {
            kbThrottle = 0f; kbBrake = 0f; kbSteer = 0f;
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            if (kb.wKey.isPressed) kbThrottle = 1f;
            if (kb.sKey.isPressed) kbBrake = 1f;
            if (kb.aKey.isPressed) kbSteer -= 1f;
            if (kb.dKey.isPressed) kbSteer += 1f;
        }

        public static void ResetTouch()
        {
            TouchThrottle = 0f; TouchBrake = 0f; TouchSteer = 0f;
            DoorPressed = false; CameraPressed = false; MenuPressed = false;
            PausePressed = false; SignalLeftPressed = false;
            SignalRightPressed = false; HornPressed = false;
            HazardPressed = false; LightPressed = false; WiperPressed = false;
            ParkBrakePressed = false; ReversePressed = false;
            LedPressed = false; AnnouncePressed = false; MapPressed = false;
        }
    }
}
