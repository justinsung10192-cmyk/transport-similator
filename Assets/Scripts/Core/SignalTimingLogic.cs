using System;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// v70 台灣版號誌時序（純邏輯，無 UnityEngine 依賴，
    /// 見 tools/signal_timing_test.py）。
    ///
    /// 車行號誌雙相位（沿用 v19 週期，全圖同步近似、非逐路口
    /// 實測時制）：週期 60s，綠 26s → 黃 3s → 紅 31s，
    /// 另一相位偏移半週期 30s（形成 1s 全紅）。
    ///
    /// 行人號誌（小綠人）與同方向車行綠燈同步：綠燈前段
    /// 小綠人常亮（可通行），最後 FlashSeconds 秒閃爍
    /// （台灣行人綠燈閃爍表示剩餘時間不足、勿再起步；
    /// 閃爍秒數依路寬而異，此處取固定近似 7s），
    /// 黃燈起小紅人常亮（禁止通行）。
    /// 倒數顯示：行人綠燈（含閃爍）顯示剩餘綠燈秒數，
    /// 小紅人顯示距下次綠燈秒數（台灣常見雙向倒數近似），
    /// 皆向上取整、封頂 99（兩位數七段顯示）。
    /// </summary>
    public static class SignalTimingLogic
    {
        public const float CycleSeconds = 60f;
        public const float GreenSeconds = 26f;
        public const float YellowSeconds = 3f;
        public const float PedFlashSeconds = 7f;

        // 車行燈態：0 紅 / 1 黃 / 2 綠
        // 行人燈態：0 小紅人 / 1 小綠人常亮 / 2 小綠人閃爍

        /// <summary>相位內時間（0..CycleSeconds），相位 1 偏移半週期。</summary>
        public static float PhaseTime(int phase, float time)
        {
            float t = time + (phase & 1) * (CycleSeconds * 0.5f);
            t %= CycleSeconds;
            if (t < 0f) t += CycleSeconds;
            return t;
        }

        public static int VehicleStateAt(int phase, float time)
        {
            float t = PhaseTime(phase, time);
            return t < GreenSeconds ? 2
                 : t < GreenSeconds + YellowSeconds ? 1 : 0;
        }

        public static float GreenRemaining(int phase, float time)
        {
            float t = PhaseTime(phase, time);
            return t < GreenSeconds ? GreenSeconds - t : 0f;
        }

        public static int PedStateAt(int phase, float time)
        {
            float t = PhaseTime(phase, time);
            if (t >= GreenSeconds) return 0;
            return GreenSeconds - t <= PedFlashSeconds ? 2 : 1;
        }

        /// <summary>閃爍期小綠人此刻是否亮（1Hz，亮半秒滅半秒）。</summary>
        public static bool PedFlashOn(float time)
        {
            float frac = time - (float)Math.Floor(time);
            return frac < 0.5f;
        }

        /// <summary>行人倒數秒數（1..99）：綠燈剩餘或距下次綠燈。</summary>
        public static int PedCountdownAt(int phase, float time)
        {
            float t = PhaseTime(phase, time);
            float remain = t < GreenSeconds
                ? GreenSeconds - t
                : CycleSeconds - t;
            int v = (int)Math.Ceiling(remain - 0.0001f);
            if (v < 1) v = 1;
            if (v > 99) v = 99;
            return v;
        }

        /// <summary>
        /// 七段顯示遮罩（bit0=a 上、1=b 右上、2=c 右下、3=d 下、
        /// 4=e 左下、5=f 左上、6=g 中）。digit 超出 0..9 回 0（全滅）。
        /// </summary>
        public static int SevenSegmentMask(int digit)
        {
            switch (digit)
            {
                case 0: return 0x3F;
                case 1: return 0x06;
                case 2: return 0x5B;
                case 3: return 0x4F;
                case 4: return 0x66;
                case 5: return 0x6D;
                case 6: return 0x7D;
                case 7: return 0x07;
                case 8: return 0x7F;
                case 9: return 0x6F;
                default: return 0;
            }
        }

        /// <summary>倒數拆十位/個位；十位為 0 時不顯示（台灣倒數慣例）。</summary>
        public static void CountdownDigits(int value,
            out int tens, out int ones, out bool showTens)
        {
            if (value < 0) value = 0;
            if (value > 99) value = 99;
            tens = value / 10;
            ones = value % 10;
            showTens = tens > 0;
        }
    }
}
