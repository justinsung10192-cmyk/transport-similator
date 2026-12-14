using System;
using UnityEngine;

namespace KaohsiungSim.Vehicles
{
    /// <summary>
    /// 載具共用介面：公車/捷運（未來輕軌/火車/汽車）共用地圖，各自實作行駛模型。
    /// 輸入由 Core.DriveInput 統一提供（WASD 四鍵不顯示提示 + 觸控按鈕）。
    /// 車門有動畫狀態與互鎖：車門未關閉不能加速；行駛中不能開門（App 判定後呼叫）。
    /// </summary>
    public abstract class VehicleController : MonoBehaviour
    {
        public float SpeedMps { get; protected set; }
        public float SpeedKmh { get { return Mathf.Abs(SpeedMps) * 3.6f; } }
        public bool DoorsOpen { get; private set; }
        public float DoorAmount { get; private set; } // 0 關 ~ 1 全開
        public int PassengerCount;

        /// <summary>急煞事件（減速度 m/s^2），NPC 抱怨與滿意度連動。</summary>
        public event Action<float> HarshBrake;
        public event Action DoorsFullyOpened;
        public event Action DoorsFullyClosed;

        protected float lastSpeedMps;
        bool harshCooldown;

        public abstract void Tick(float dt, float throttle, float brake, float steer);
        /// <summary>車門世界位置（NPC 上下車目標）。</summary>
        public abstract Vector3 DoorWorldPosition { get; }
        /// <summary>駕駛視角位置/朝向（世界座標）。</summary>
        public abstract void GetDriverView(out Vector3 pos, out Quaternion rot);
        /// <summary>v12 車內視角：隱藏車殼、顯示駕駛艙（修復相機在實心車體內）。</summary>
        public virtual void SetDriverView(bool driver) { }
        /// <summary>v13 輪椅斜坡板動畫（公車實作）。</summary>
        public virtual void PlayWheelchairRamp() { }
        /// <summary>v13 車內 LED 動態文字（下一站跑馬燈內容）。</summary>
        public virtual void SetLedText(string text) { }
        /// <summary>方向燈狀態 -1 左 / 0 關 / 1 右（App 設定，模型閃爍）。</summary>
        public int TurnSignal;
        // v32 功能狀態（App 設定）：雙黃燈/車燈/雨刷/駐車煞車/倒車檔
        public bool HazardOn;
        public bool HeadlightsOn;
        public bool WipersOn;
        public bool ParkBrakeOn;
        public bool ReverseGear;

        public void SetDoorsOpen(bool open)
        {
            if (DoorsOpen == open) return;
            DoorsOpen = open;
        }

        protected void UpdateDoors(float dt)
        {
            float target = DoorsOpen ? 1f : 0f;
            float before = DoorAmount;
            DoorAmount = Mathf.MoveTowards(DoorAmount, target, dt / 1.2f);
            if (before < 1f && DoorAmount >= 1f && DoorsFullyOpened != null)
                DoorsFullyOpened();
            if (before > 0f && DoorAmount <= 0f && DoorsFullyClosed != null)
                DoorsFullyClosed();
        }

        /// <summary>每幀結尾呼叫：急煞偵測（減速 &gt; 2.6 m/s^2 且速度 &gt; 15km/h）。</summary>
        protected void DetectHarshBrake(float dt)
        {
            if (dt > 0.0001f)
            {
                float decel = (lastSpeedMps - SpeedMps) / dt;
                if (decel > 2.6f && lastSpeedMps > 4.2f && !harshCooldown)
                {
                    harshCooldown = true;
                    if (HarshBrake != null) HarshBrake(decel);
                }
                if (decel < 1.0f) harshCooldown = false;
            }
            lastSpeedMps = SpeedMps;
        }

        protected bool DoorsInterlocked { get { return DoorAmount > 0.02f; } }
    }
}
