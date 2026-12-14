using KaohsiungSim.MapStreaming;
using UnityEngine;

namespace KaohsiungSim.Vehicles
{
    /// <summary>
    /// 公車自由駕駛（運動學自行車模型）：W 油門、S 煞車（停妥後續按倒車）、A/D 轉向。
    /// 轉向角隨速度收斂，建築 AABB 碰撞推擠（CollisionWorld），撞擊減速。
    /// 車長約 11m 級距（市區公車近似，精細化再依車型查證）。
    /// </summary>
    public class BusController : VehicleController
    {
        public float HeadingDeg { get; private set; }
        public float SteerAngleDeg { get; private set; }

        const float MaxSpeedMps = 16.7f;      // 約 60 km/h（市區上限近似）
        const float MaxReverseMps = 3.0f;
        const float WheelBase = 6.0f;
        const float MaxSteerDeg = 34f;

        VehicleModelBuilder.BusModel model;

        public void Initialize(Vector3 spawnPos, Vector3 forward, string routeLabel)
        {
            transform.position = new Vector3(spawnPos.x, 0f, spawnPos.z);
            HeadingDeg = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, HeadingDeg, 0f);
            SpeedMps = 0f;
            lastSpeedMps = 0f;
            model = VehicleModelBuilder.BuildBus(transform, routeLabel);
        }

        public override Vector3 DoorWorldPosition
        {
            get { return transform.TransformPoint(new Vector3(1.35f, 0f, 3.4f)); }
        }

        public override void GetDriverView(out Vector3 pos, out Quaternion rot)
        {
            // v30 第一人稱眼位下修：舊眼位 2.08m 太高，儀表/方向盤
            // 幾乎在畫面外；1.78m 坐姿眼高 + 微俯 6°，儀表盤與
            // 方向盤入鏡下緣、路況仍佔主要畫面。
            pos = transform.TransformPoint(new Vector3(-0.72f, 1.86f, 3.85f));
            rot = transform.rotation * Quaternion.Euler(6f, 0f, 0f);
        }
        public override void SetDriverView(bool driver)
        { if (model != null) model.SetDriverView(driver); }
        public override void PlayWheelchairRamp()
        { if (model != null) model.PlayRamp(); }
        public override void SetLedText(string text)
        { if (model != null) model.SetLedText(text); }

        public override void Tick(float dt, float throttle, float brake, float steer)
        {
            UpdateDoors(dt);

            // 縱向：油門加速隨速度衰減、煞車、倒車、阻力
            float accel = 0f;
            if (ParkBrakeOn)
            {
                // v32 駐車煞車：強力制動至停妥，油門無效
                accel -= Mathf.Sign(SpeedMps) * 4.5f;
                if (Mathf.Abs(SpeedMps) < 0.2f) SpeedMps = 0f;
            }
            else if (ReverseGear)
            {
                // v32 倒車檔：油門倒車（上限 3m/s）、煞車只制動不前進
                if (!DoorsInterlocked && throttle > 0f && SpeedMps > -MaxReverseMps)
                    accel -= throttle * 1.2f;
                if (brake > 0f && SpeedMps < -0.15f) accel += brake * 3.6f;
            }
            else
            {
                if (!DoorsInterlocked && throttle > 0f && SpeedMps < MaxSpeedMps)
                    accel += throttle * Mathf.Lerp(1.9f, 0.5f, SpeedMps / MaxSpeedMps);
                if (brake > 0f)
                {
                    if (SpeedMps > 0.15f) accel -= brake * 3.6f;
                    else if (!DoorsInterlocked) accel -= brake * 1.2f; // 倒車
                }
            }
            accel -= SpeedMps * 0.06f; // 滾動/空氣阻力近似
            SpeedMps = Mathf.Clamp(SpeedMps + accel * dt, -MaxReverseMps, MaxSpeedMps);
            if (throttle <= 0f && brake <= 0f && Mathf.Abs(SpeedMps) < 0.05f)
                SpeedMps = 0f;

            // 轉向：目標角速度感知，方向盤回正
            float speedFactor = Mathf.Lerp(1f, 0.35f, Mathf.Abs(SpeedMps) / MaxSpeedMps);
            float targetSteer = steer * MaxSteerDeg * speedFactor;
            SteerAngleDeg = Mathf.MoveTowards(SteerAngleDeg, targetSteer, dt * 140f);
            if (Mathf.Abs(SpeedMps) > 0.01f)
            {
                float yawRate = SpeedMps / WheelBase
                                * Mathf.Tan(SteerAngleDeg * Mathf.Deg2Rad);
                HeadingDeg += yawRate * Mathf.Rad2Deg * dt;
            }
            transform.rotation = Quaternion.Euler(0f, HeadingDeg, 0f);
            Vector3 pos = transform.position + transform.forward * SpeedMps * dt;
            pos.y = 0f;

            // 建築碰撞：車頭/車尾雙圓推擠
            bool hitFront, hitRear;
            Vector3 front = pos + transform.forward * 3.6f;
            Vector3 rear = pos - transform.forward * 3.6f;
            Vector3 resolvedFront = CollisionWorld.ResolveCircle(front, 1.35f, out hitFront);
            Vector3 resolvedRear = CollisionWorld.ResolveCircle(rear, 1.35f, out hitRear);
            if (hitFront || hitRear)
            {
                Vector3 correction = (resolvedFront - front) + (resolvedRear - rear);
                pos += correction * 0.5f;
                SpeedMps *= 0.35f;
            }
            transform.position = pos;

            if (model != null)
                model.UpdateVisual(SpeedMps, SteerAngleDeg, DoorAmount, dt, TurnSignal,
                    HazardOn, HeadlightsOn, WipersOn);
            DetectHarshBrake(dt);
        }
    }
}
