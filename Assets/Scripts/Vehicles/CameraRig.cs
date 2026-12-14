using UnityEngine;

namespace KaohsiungSim.Vehicles
{
    /// <summary>
    /// 視角：駕駛視角（第一人稱）與車外追蹤視角切換（HUD 按鈕）。
    /// 路況優先：駕駛視角不被 UI 面板遮擋（使用者規格），追蹤視角平滑跟隨。
    /// </summary>
    public class CameraRig : MonoBehaviour
    {
        public enum Mode { Driver, Chase }

        public Mode CurrentMode { get; private set; }
        public Camera Camera { get; private set; }

        VehicleController vehicle;
        Vector3 chaseVelocity;

        public void Initialize(Camera cam)
        {
            Camera = cam;
            CurrentMode = Mode.Chase;
        }

        public void SetVehicle(VehicleController v)
        {
            vehicle = v;
            chaseVelocity = Vector3.zero;
            if (vehicle != null) vehicle.SetDriverView(CurrentMode == Mode.Driver);
        }

        public void ToggleMode()
        {
            SetMode(CurrentMode == Mode.Driver ? Mode.Chase : Mode.Driver);
        }

        public void SetMode(Mode mode)
        {
            CurrentMode = mode;
            if (vehicle != null) vehicle.SetDriverView(mode == Mode.Driver);
        }

        /// <summary>選單背景相機：緩慢環繞指定中心。</summary>
        public void MenuOrbit(Vector3 center, float time)
        {
            float angle = time * 4f;
            Vector3 offset = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 150f, -330f);
            Camera.transform.position = center + offset;
            Camera.transform.LookAt(center + Vector3.up * 10f);
        }

        void LateUpdate()
        {
            if (vehicle == null || Camera == null) return;
            if (CurrentMode == Mode.Driver)
            {
                Vector3 pos;
                Quaternion rot;
                vehicle.GetDriverView(out pos, out rot);
                Camera.transform.position = pos;
                Camera.transform.rotation = rot;
                Camera.fieldOfView = 68f;
            }
            else
            {
                Vector3 target = vehicle.transform.position + Vector3.up * 3.2f;
                bool underground = vehicle.transform.position.y < -2f;
                Vector3 desired = vehicle.transform.position
                                  - vehicle.transform.forward * (underground ? 13f : 17f)
                                  + Vector3.up * (underground ? 4.0f : 7.5f);
                Camera.transform.position = Vector3.SmoothDamp(
                    Camera.transform.position, desired, ref chaseVelocity, 0.35f);
                Camera.transform.LookAt(target);
                float fov = 60f + Mathf.Clamp01(vehicle.SpeedKmh / 80f) * 8f;
                Camera.fieldOfView = Mathf.Lerp(Camera.fieldOfView, fov, Time.deltaTime * 3f);
            }
        }
    }
}
