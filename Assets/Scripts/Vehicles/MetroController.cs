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
            model = VehicleModelBuilder.BuildMetro(transform);
            PlaceCars();
        }

        public override Vector3 DoorWorldPosition
        {
            get { return transform.TransformPoint(new Vector3(1.6f, 0f, 0f)); }
        }

        public override void GetDriverView(out Vector3 pos, out Quaternion rot)
        {
            pos = transform.TransformPoint(new Vector3(0f, 2.35f, 8.2f));
            rot = transform.rotation * Quaternion.Euler(3f, 0f, 0f);
        }
        public override void SetDriverView(bool driver)
        { if (model != null) model.SetDriverView(driver); }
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
            float accel = 0f;
            if (!DoorsInterlocked && throttle > 0f)
                accel += throttle * Mathf.Lerp(1.1f, 0.35f, SpeedMps / MaxSpeedMps);
            if (brake > 0f) accel -= brake * 1.25f;
            // ATP 超速介入（限速+5km/h 容差）
            atpCooldown -= dt;
            if (SpeedKmh > AtpLimitKmh + 5f && SpeedMps > 0.5f)
            {
                accel -= 1.35f;
                if (atpCooldown <= 0f) { AtpInterventions++; atpCooldown = 4f; }
            }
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
