using KaohsiungSim.Routes;
using UnityEngine;

namespace KaohsiungSim.Vehicles
{
    /// <summary>
    /// 捷運沿軌行駛：沿路線 path 累計距離 s 前進，W 加速、S 煞車（無轉向）。
    /// 三節編組（高雄捷運列車為三節車廂），後車廂沿 path 跟隨。
    /// 軌道無高程資料，地下/高架段貼地行駛（誠實標註）。
    /// 最高速度 80km/h 為雛形參數（精細化再依營運資料查證）。
    /// </summary>
    public class MetroController : VehicleController
    {
        public float DistanceS { get; private set; }

        // v13 主控手柄段位（研究：P1 16.6%/P2 50%/P3 83.3%/P4 100%，
        // B1..B6 16.6..100%，滑行 Coast，緊急煞車 EB；來源見 Docs/V13_NOTES.md）
        // 操作：按住油門逐段進檔、按住煞車逐段退檔/進煞車段，放開保持段位。
        public int Notch { get; private set; } // -7 EB, -6..-1 B6..B1, 0 Coast, 1..4 P1..P4
        float notchTimer;
        static readonly float[] PowerFrac = { 0f, 0.166f, 0.50f, 0.833f, 1f };
        public string NotchLabel
        {
            get
            {
                if (Notch > 0) return "P" + Notch;
                if (Notch == 0) return "滑行";
                if (Notch <= -7) return "EB";
                return "B" + (-Notch);
            }
        }

        const float MaxSpeedMps = 22.2f; // 80 km/h 雛形參數
        const float CarSpacing = 20.5f;

        RouteDirection direction;
        VehicleModelBuilder.MetroModel model;

        public void Initialize(RouteDirection dir, float startS)
        {
            direction = dir;
            DistanceS = Mathf.Clamp(startS, 0f, dir.PathLength);
            SpeedMps = 0f;
            lastSpeedMps = 0f;
            Notch = 0; notchTimer = 0f;
            model = VehicleModelBuilder.BuildMetro(transform);
            PlaceCars();
        }

        public override Vector3 DoorWorldPosition
        {
            get { return transform.TransformPoint(new Vector3(1.6f, 0f, 0f)); }
        }

        public override void GetDriverView(out Vector3 pos, out Quaternion rot)
        {
            // v30 第一人稱眼位下修：2.05m 坐姿眼高，主控台/螢幕
            // 入鏡下緣，前方隧道/軌道為主要畫面。
            pos = transform.TransformPoint(new Vector3(0f, 2.00f, 7.55f));
            rot = transform.rotation * Quaternion.Euler(5f, 0f, 0f);
        }
        public override void SetDriverView(bool driver)
        { if (model != null) model.SetDriverView(driver); }
        public override void SetLedText(string text)
        { if (model != null) model.SetLedText(text); }
        /// <summary>v12 ATP：依距目標站距離限速，超速自動煞車。回傳是否介入。</summary>
        public float AtpLimitKmh { get; private set; }
        public int AtpInterventions { get; private set; }
        float atpCooldown;
        public void SetAtpDistance(float distToStopM, bool hasTarget)
        {
            AtpLimitKmh = hasTarget
                ? Mathf.Min(80f, Mathf.Sqrt(2f * 0.75f * Mathf.Max(0f, distToStopM - 1f)) * 3.6f + 4f)
                : 80f;
        }

        public override void Tick(float dt, float throttle, float brake, float steer)
        {
            UpdateDoors(dt);
            // v13 段位手柄：按住油門/煞車每 0.38 秒進/退一段，放開保持
            if (brake > 0.05f || throttle > 0.05f)
            {
                notchTimer += dt;
                if (notchTimer >= 0.38f)
                {
                    notchTimer = 0f;
                    Notch = Mathf.Clamp(Notch + (brake > 0.05f ? -1 : 1), -7, 4);
                }
            }
            else notchTimer = 0.30f; // 下次按壓快速響應第一段
            float accel = 0f;
            if (!DoorsInterlocked && Notch > 0)
                accel += PowerFrac[Notch]
                         * Mathf.Lerp(1.05f, 0.32f, SpeedMps / MaxSpeedMps);
            if (Notch < 0)
            {
                // 常用減速度上限約 1.0 m/s^2、緊急約 1.3（高運量電聯車參數近似）
                float frac = Notch <= -7 ? 1.3f : (-Notch) / 6f;
                accel -= frac * 1.0f;
            }
            // ATP 超速介入（限速+5km/h 容差）
            atpCooldown -= dt;
            if (SpeedKmh > AtpLimitKmh + 5f && SpeedMps > 0.5f)
            {
                accel -= 1.35f;
                if (atpCooldown <= 0f) { AtpInterventions++; atpCooldown = 4f; }
            }
            if (ParkBrakeOn) accel -= 1.3f; // v32 駐車煞車（捷運：緊急級制動）
            accel -= SpeedMps * 0.015f;
            SpeedMps = Mathf.Clamp(SpeedMps + accel * dt, 0f, MaxSpeedMps);
            if (throttle <= 0f && brake <= 0f && SpeedMps < 0.03f) SpeedMps = 0f;
            DistanceS = Mathf.Clamp(DistanceS + SpeedMps * dt, 0f, direction.PathLength);
            if (DistanceS >= direction.PathLength) SpeedMps = 0f;
            PlaceCars();
            if (model != null) model.UpdateVisual(DoorAmount);
            DetectHarshBrake(dt);
        }

        void PlaceCars()
        {
            Vector3 pos, forward;
            direction.PointAtDistance(DistanceS, out pos, out forward);
            transform.position = pos;
            if (model != null) model.SetUnderground(pos.y < -2f);
            if (forward.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            if (model != null)
            {
                for (int i = 0; i < model.TrailingCars.Length; i++)
                {
                    Vector3 carPos, carForward;
                    direction.PointAtDistance(
                        Mathf.Max(0f, DistanceS - CarSpacing * (i + 1)),
                        out carPos, out carForward);
                    Transform car = model.TrailingCars[i];
                    car.position = carPos;
                    if (carForward.sqrMagnitude > 0.01f)
                        car.rotation = Quaternion.LookRotation(carForward, Vector3.up);
                }
            }
        }

        void OnDestroy()
        {
            if (model != null && model.TrailingCars != null)
                foreach (Transform car in model.TrailingCars)
                    if (car != null) Destroy(car.gameObject);
        }
    }
}
