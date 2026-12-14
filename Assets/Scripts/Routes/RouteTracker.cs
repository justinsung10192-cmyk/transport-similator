using UnityEngine;

namespace KaohsiungSim.Routes
{
    /// <summary>
    /// 路線進度追蹤：下一站、距離、到站/過站判定。
    /// 公車以站點座標距離判定（path 為中心線，站牌偏離約 25m，見 DataPipeline/README）；
    /// 捷運以 path 累計距離 s 判定。App 負責在停妥開門時呼叫 MarkServed。
    /// </summary>
    public sealed class RouteTracker
    {
        public RouteDirection Direction { get; private set; }
        public TransportMode Mode { get; private set; }
        /// <summary>目前目標站索引（0 = 起站，出生時已在起站，目標從 1 開始）。</summary>
        public int TargetIndex { get; private set; }
        public int ServedCount { get; private set; }
        public int MissedCount { get; private set; }
        public bool Finished { get { return TargetIndex >= Direction.Stops.Count; } }

        public StopInfo TargetStop
        {
            get { return Finished ? null : Direction.Stops[TargetIndex]; }
        }

        public RouteTracker(RouteDirection direction, TransportMode mode)
        {
            Direction = direction;
            Mode = mode;
            TargetIndex = direction.Stops.Count > 1 ? 1 : 0;
        }

        /// <summary>到目標站的距離（公尺，正值未到）。vehicleS 僅捷運使用。</summary>
        public float DistanceToTarget(Vector3 vehiclePos, float vehicleS)
        {
            StopInfo target = TargetStop;
            if (target == null) return 0f;
            if (Mode == TransportMode.Metro)
                return target.PathDistance - vehicleS;
            return Vector3.Distance(vehiclePos, target.Position);
        }

        /// <summary>是否在可停靠範圍內（公車 22m 圓、捷運 s 差 ±28m）。</summary>
        public bool InStopZone(Vector3 vehiclePos, float vehicleS)
        {
            if (Finished) return false;
            float d = DistanceToTarget(vehiclePos, vehicleS);
            return Mode == TransportMode.Metro ? Mathf.Abs(d) <= 28f : d <= 22f;
        }

        /// <summary>v13 勤務接續：還原進度（存檔讀取）。</summary>
        public void Restore(int targetIndex, int served, int missed)
        {
            TargetIndex = Mathf.Clamp(targetIndex, 1, Direction.Stops.Count);
            ServedCount = Mathf.Max(0, served);
            MissedCount = Mathf.Max(0, missed);
            lastBusDistance = float.MaxValue;
        }

        /// <summary>停妥並開門完成服務後呼叫：推進到下一站。</summary>
        public void MarkServed()
        {
            if (Finished) return;
            ServedCount++;
            TargetIndex++;
        }

        /// <summary>
        /// 過站未停偵測（每幀呼叫）：捷運 s 超過站點+60m、公車離站距離
        /// 由近轉遠且超過 90m 時記漏站並推進。回傳是否剛漏站。
        /// </summary>
        float lastBusDistance = float.MaxValue;
        public bool CheckMissed(Vector3 vehiclePos, float vehicleS)
        {
            if (Finished) return false;
            if (Mode == TransportMode.Metro)
            {
                if (vehicleS > TargetStop.PathDistance + 60f)
                {
                    MissedCount++;
                    TargetIndex++;
                    return true;
                }
                return false;
            }
            float d = DistanceToTarget(vehiclePos, vehicleS);
            bool missed = lastBusDistance < 45f && d > 90f;
            lastBusDistance = d;
            if (missed)
            {
                MissedCount++;
                TargetIndex++;
                lastBusDistance = float.MaxValue;
            }
            return missed;
        }
    }
}
