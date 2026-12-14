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
            // v30 使用者指示：遊戲預設第一人稱（駕駛艙/駕駛室），
            // 追蹤視角保留可切換但非預設。
            CurrentMode = Mode.Driver;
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
