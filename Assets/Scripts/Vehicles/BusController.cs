using KaohsiungSim.Core;
using KaohsiungSim.MapStreaming;
using UnityEngine;

namespace KaohsiungSim.Vehicles
{
    /// <summary>
    /// 公車自由駕駛（運動學自行車模型）：W 油門、S 煞車（停妥後續按倒車）、A/D 轉向。
    /// 轉向角隨速度收斂，建築 AABB 碰撞推擠（CollisionWorld）；
    /// v71 起 NPC 車輛 OBB 碰撞與行人圓碰撞（CollisionLogic），
    /// 依撞擊分級減速並回報管理器後果（停等/倒地）。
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

        // v71 碰撞統計（供 HUD/評分後續使用）與減速冷卻
        public int VehicleHitCount { get; private set; }
        public int PedestrianHitCount { get; private set; }
        public int LastHitSeverity { get; private set; }
        float hitCooldown;

        // v74 尺寸集中於 CollisionLogic 並涵蓋視覺外廓
        // （舊 1.27/5.4 小於窗柱 1.305/保險桿 5.61，視覺先穿透）
        const float BusHalfW = CollisionLogic.BusHalfW;
        const float BusHalfL = CollisionLogic.BusHalfL;

        public void Initialize(Vector3 spawnPos, Vector3 forward, string routeLabel)
        {
            transform.position = new Vector3(spawnPos.x, 0f, spawnPos.z);
            HeadingDeg = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, HeadingDeg, 0f);
            SpeedMps = 0f;
            lastSpeedMps = 0f;
            model = VehicleModelBuilder.BuildBus(transform, routeLabel);
        }

        /// <summary>v71 撞擊自測專用：重置位置/朝向/速度（不重建模型）。</summary>
        public void ResetPoseForTest(Vector3 pos, Vector3 forward)
        {
            transform.position = new Vector3(pos.x, 0f, pos.z);
            HeadingDeg = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, HeadingDeg, 0f);
            SpeedMps = 0f;
            lastSpeedMps = 0f;
            SteerAngleDeg = 0f;
            hitCooldown = 0f;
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

            // 建築碰撞：車頭/車尾雙圓推擠（減速加冷卻，
            // 避免貼牆滑行每幀乘 0.35 把車黏死）
            hitCooldown = Mathf.Max(0f, hitCooldown - dt);
            bool hitFront, hitRear;
            Vector3 front = pos + transform.forward * 3.6f;
            Vector3 rear = pos - transform.forward * 3.6f;
            Vector3 resolvedFront = CollisionWorld.ResolveCircle(front, 1.35f, out hitFront);
            Vector3 resolvedRear = CollisionWorld.ResolveCircle(rear, 1.35f, out hitRear);
            if (hitFront || hitRear)
            {
                Vector3 correction = (resolvedFront - front) + (resolvedRear - rear);
                pos += correction * 0.5f;
                if (hitCooldown <= 0f && Mathf.Abs(SpeedMps) > 1f)
                {
                    SpeedMps *= 0.35f;
                    hitCooldown = 0.5f;
                }
            }

            // v71 NPC 車輛碰撞：公車 OBB vs 車輛 OBB（SAT 推擠）
            var busObb = new CollisionLogic.Obb
            {
                Cx = pos.x, Cz = pos.z, HalfW = BusHalfW, HalfL = BusHalfL,
                HeadingRad = HeadingDeg * Mathf.Deg2Rad,
            };
            Vector3 busVel = transform.forward * SpeedMps;
            foreach (CollisionWorld.DynVehicle v in CollisionWorld.Vehicles)
            {
                float dx = v.Pos.x - pos.x, dz = v.Pos.z - pos.z;
                if (dx * dx + dz * dz > 15f * 15f) continue;
                var other = new CollisionLogic.Obb
                {
                    Cx = v.Pos.x, Cz = v.Pos.z, HalfW = v.HalfW, HalfL = v.HalfL,
                    HeadingRad = v.HeadingDeg * Mathf.Deg2Rad,
                };
                float nx, nz, depth;
                if (!CollisionLogic.TryObbOverlap(busObb, other,
                        out nx, out nz, out depth)) continue;
                pos.x += nx * depth;
                pos.z += nz * depth;
                busObb.Cx = pos.x; busObb.Cz = pos.z;
                float closing = CollisionLogic.ClosingSpeed(
                    busVel.x, busVel.z, v.Vel.x, v.Vel.z, nx, nz);
                int severity = CollisionLogic.ImpactSeverity(closing);
                if (severity > 0 && hitCooldown <= 0f)
                {
                    SpeedMps *= CollisionLogic.BusSpeedRetention(severity);
                    busVel = transform.forward * SpeedMps;
                    hitCooldown = 0.5f;
                    VehicleHitCount++;
                    LastHitSeverity = severity;
                    if (CollisionWorld.OnVehicleHit != null)
                        CollisionWorld.OnVehicleHit(v.Id, -nx, -nz, severity);
                    Debug.Log("[Collision] 撞擊車輛 id=" + v.Id
                              + " severity=" + severity
                              + " closing=" + closing.ToString("0.0"));
                }
            }

            // v71 行人碰撞：行人圓 vs 公車 OBB；v72 掃掠取樣
            // （前一幀位置/中點/本幀）防低幀率高速穿透行人
            Vector3 prevPos = transform.position;
            foreach (CollisionWorld.DynPedestrian ped in CollisionWorld.Pedestrians)
            {
                float dx = ped.Pos.x - pos.x, dz = ped.Pos.z - pos.z;
                if (dx * dx + dz * dz > 12f * 12f) continue;
                bool overlap = false;
                for (int sample = 0; sample < 3 && !overlap; sample++)
                {
                    float t = sample * 0.5f;
                    var swept = busObb;
                    swept.Cx = Mathf.Lerp(prevPos.x, pos.x, t);
                    swept.Cz = Mathf.Lerp(prevPos.z, pos.z, t);
                    float nx, nz, depth;
                    overlap = CollisionLogic.TryCircleObbOverlap(
                        ped.Pos.x, ped.Pos.z, CollisionLogic.PedRadius, swept,
                        out nx, out nz, out depth);
                }
                if (!overlap) continue;
                if (Mathf.Abs(SpeedMps) < 0.3f) continue; // 靜止時行人自行繞行近似
                float hitSpeed = SpeedMps;
                SpeedMps *= CollisionLogic.BusRetentionAfterPedHit(hitSpeed);
                PedestrianHitCount++;
                LastHitSeverity = CollisionLogic.ImpactSeverity(
                    Mathf.Abs(hitSpeed));
                if (CollisionWorld.OnPedestrianHit != null)
                    CollisionWorld.OnPedestrianHit(ped.Id, ped.Pos, hitSpeed);
                Debug.Log("[Collision] 撞擊行人 id=" + ped.Id
                          + " speed=" + hitSpeed.ToString("0.0"));
            }
            transform.position = pos;

            if (model != null)
                model.UpdateVisual(SpeedMps, SteerAngleDeg, DoorAmount, dt, TurnSignal,
                    HazardOn, HeadlightsOn, WipersOn);
            DetectHarshBrake(dt);
        }
    }
}
