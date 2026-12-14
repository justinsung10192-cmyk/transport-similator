using UnityEngine;
using UnityEngine.InputSystem;

namespace KaohsiungSim.Vehicles
{
    /// <summary>
    /// 視角：駕駛視角（第一人稱，預設）與車外追蹤視角切換（HUD 按鈕）。
    /// v32 第一人稱滑動環顧：畫面中央區觸控/滑鼠拖曳看左右後照鏡與車內
    /// （yaw ±130°、pitch -32~28°），放開 3 秒後平滑回正；
    /// 按鈕區（左右下駕駛鈕、右側功能鈕、左側選單鈕）起始的拖曳不環顧，
    /// 避免與油門/煞車/轉向觸控衝突。
    /// 路況優先：駕駛視角不被 UI 面板遮擋（使用者規格），追蹤視角平滑跟隨。
    /// </summary>
    public class CameraRig : MonoBehaviour
    {
        public enum Mode { Driver, Chase }

        public Mode CurrentMode { get; private set; }
        public Camera Camera { get; private set; }
        /// <summary>v32 環顧偏移（度），自測/除錯可讀。</summary>
        public float LookYaw { get; private set; }
        public float LookPitch { get; private set; }

        VehicleController vehicle;
        Vector3 chaseVelocity;
        bool dragging;
        Vector2 lastPointer;
        float lastDragTime = -100f;

        public void Initialize(Camera cam)
        {
            Camera = cam;
            // v30 使用者指示：遊戲預設第一人稱（駕駛艙/駕駛室），
            // 追蹤視角保留可切換但非預設。
            CurrentMode = Mode.Driver;
        }

        public void SetVehicle(VehicleController v)
        {
            vehicle = v;
            chaseVelocity = Vector3.zero;
            LookYaw = 0f; LookPitch = 0f; dragging = false;
            if (vehicle != null) vehicle.SetDriverView(CurrentMode == Mode.Driver);
        }

        public void ToggleMode()
        {
            SetMode(CurrentMode == Mode.Driver ? Mode.Chase : Mode.Driver);
        }

        public void SetMode(Mode mode)
        {
            CurrentMode = mode;
            LookYaw = 0f; LookPitch = 0f; dragging = false;
            if (vehicle != null) vehicle.SetDriverView(mode == Mode.Driver);
        }

        /// <summary>v32 自測用：直接設定環顧角（截圖驗證滑動環顧效果）。</summary>
        public void SetLookForTest(float yaw, float pitch)
        {
            LookYaw = Mathf.Clamp(yaw, -130f, 130f);
            LookPitch = Mathf.Clamp(pitch, -32f, 28f);
            lastDragTime = Time.time + 60f; // 自測期間不回正
        }

        /// <summary>選單背景相機：緩慢環繞指定中心。</summary>
        public void MenuOrbit(Vector3 center, float time)
        {
            float angle = time * 4f;
            Vector3 offset = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 150f, -330f);
            Camera.transform.position = center + offset;
            Camera.transform.LookAt(center + Vector3.up * 10f);
        }

        // 拖曳起始點是否在中央環顧區（避開按鈕）：x 24%~76%、y 18%~86%
        static bool InLookZone(Vector2 pos)
        {
            float x = pos.x / Mathf.Max(1f, Screen.width);
            float y = pos.y / Mathf.Max(1f, Screen.height);
            return x > 0.24f && x < 0.76f && y > 0.18f && y < 0.86f;
        }

        void PollLookDrag()
        {
            bool pressed = false;
            Vector2 pos = Vector2.zero;
            Touchscreen ts = Touchscreen.current;
            if (ts != null && ts.primaryTouch.press.isPressed)
            {
                pressed = true;
                pos = ts.primaryTouch.position.ReadValue();
            }
            else
            {
                Mouse mouse = Mouse.current;
                if (mouse != null && mouse.leftButton.isPressed)
                {
                    pressed = true;
                    pos = mouse.position.ReadValue();
                }
            }
            if (pressed)
            {
                if (!dragging)
                {
                    if (InLookZone(pos))
                    {
                        dragging = true;
                        lastPointer = pos;
                    }
                }
                else
                {
                    Vector2 delta = pos - lastPointer;
                    lastPointer = pos;
                    float scale = 160f / Mathf.Max(1f, Screen.height);
                    LookYaw = Mathf.Clamp(LookYaw + delta.x * scale * 0.55f,
                                          -130f, 130f);
                    LookPitch = Mathf.Clamp(LookPitch - delta.y * scale * 0.45f,
                                            -32f, 28f);
                    lastDragTime = Time.time;
                }
            }
            else dragging = false;
            // 放開 3 秒後平滑回正（瞥看後照鏡後自動回前方）
            if (!dragging && Time.time - lastDragTime > 3f
                && (Mathf.Abs(LookYaw) > 0.1f || Mathf.Abs(LookPitch) > 0.1f))
            {
                float k = 1f - Mathf.Exp(-2.2f * Time.deltaTime);
                LookYaw = Mathf.Lerp(LookYaw, 0f, k);
                LookPitch = Mathf.Lerp(LookPitch, 0f, k);
            }
        }

        void LateUpdate()
        {
            if (vehicle == null || Camera == null) return;
            if (CurrentMode == Mode.Driver)
            {
                PollLookDrag();
                Vector3 pos;
                Quaternion rot;
                vehicle.GetDriverView(out pos, out rot);
                Camera.transform.position = pos;
                // 環顧：在駕駛朝向基礎上疊加 yaw/pitch（先 yaw 後 pitch，
                // 轉頭看後照鏡時俯仰仍自然）
                Camera.transform.rotation = rot
                    * Quaternion.Euler(0f, LookYaw, 0f)
                    * Quaternion.Euler(LookPitch, 0f, 0f);
                Camera.fieldOfView = 68f;
            }
            else
            {
                bool underground = vehicle.transform.position.y < -2f;
                // v13 地下追蹤視角防遮擋：相機收進隧道斷面內（距車 10.5m、
                // 高度夾在軌面+1.4~+5.0 之間，避免穿牆/被站體遮擋），
                // 跟隨更緊（0.16s）避免轉彎時甩進牆內。
                Vector3 target = vehicle.transform.position
                                 + Vector3.up * (underground ? 2.6f : 3.2f);
                // 地下改左後側視角：正後方相機會落在車廂內（車長 19.5m、
                // 三節編組），側移至隧道壁與列車之間才看得到列車與前方。
                Vector3 desired = vehicle.transform.position
                                  - vehicle.transform.forward * (underground ? 15f : 17f)
                                  + vehicle.transform.right * (underground ? -3.7f : 0f)
                                  + Vector3.up * (underground ? 4.1f : 7.5f);
                Vector3 pos = Vector3.SmoothDamp(
                    Camera.transform.position, desired, ref chaseVelocity,
                    underground ? 0.16f : 0.35f);
                if (underground)
                {
                    float floorY = vehicle.transform.position.y;
                    pos.y = Mathf.Clamp(pos.y, floorY + 1.4f, floorY + 5.0f);
                }
                Camera.transform.position = pos;
                Camera.transform.LookAt(target);
                float fov = 60f + Mathf.Clamp01(vehicle.SpeedKmh / 80f) * 8f;
                Camera.fieldOfView = Mathf.Lerp(Camera.fieldOfView, fov, Time.deltaTime * 3f);
            }
        }
    }
}
