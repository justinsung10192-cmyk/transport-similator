using System.Collections.Generic;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.MapStreaming
{
    /// <summary>
    /// v19 動態號誌週期：路口三色燈由靜態綠燈改為雙相位交替。
    /// TileMeshBuilder 依路口臂方向（東西向/南北向）把燈面分入相位 0/1
    /// 兩個材質桶（同路口橫交方向相位相反），本元件以共用材質顏色
    /// 切換亮/暗實現週期，不新增 GameObject、不逐燈更新。
    /// 週期 60 秒近似（台灣主要路口常見量級，非逐路口實測時制）：
    /// 綠 26s → 黃 3s → 全紅 1s → 紅 29s，另一相位偏移 30s。
    /// v70 行人號誌：小綠人常亮→最後 7s 閃爍→小紅人，附兩位數
    /// 七段倒數（綠燈剩餘/距下次綠燈），時序公式集中於
    /// Core/SignalTimingLogic（純邏輯可測），本元件只管材質切換。
    /// 誠實標註：全圖同相位同步（無逐路口時差/感應控制）、
    /// v20 起車流依號誌停等（見 TrafficManager）；玩家仍自由駕駛、不強制停等。
    /// 暫停（timeScale=0）時 Time.time 凍結，號誌同步凍結。
    /// </summary>
    public class SignalCycle : MonoBehaviour
    {
        public const float CycleSeconds = SignalTimingLogic.CycleSeconds;
        // 全紅 1s 由相位偏移自然形成（本相位 29s 轉紅、對向 30s 才轉綠）

        // 燈序：0 紅 / 1 黃 / 2 綠。相位 1 顏色加微小偏移，
        // 使 SimMaterials 依顏色快取時成為獨立材質（肉眼不可辨）。
        static readonly Color[,] BaseColors =
        {
            { new Color(0.45f, 0.10f, 0.08f),
              new Color(0.50f, 0.38f, 0.08f),
              new Color(0.10f, 0.85f, 0.30f) },
            { new Color(0.46f, 0.10f, 0.08f),
              new Color(0.51f, 0.38f, 0.08f),
              new Color(0.11f, 0.85f, 0.30f) },
        };
        static readonly Color[] Bright =
        {
            new Color(0.98f, 0.12f, 0.08f),
            new Color(1.00f, 0.72f, 0.10f),
            new Color(0.10f, 0.95f, 0.32f),
        };
        static readonly Color[] Dim =
        {
            new Color(0.22f, 0.05f, 0.04f),
            new Color(0.25f, 0.19f, 0.04f),
            new Color(0.05f, 0.22f, 0.09f),
        };

        // v20 號誌位置註冊表：TileMeshBuilder 建燈時登記（世界座標+相位），
        // 供 TrafficManager 依號誌停等。座標四捨五入 2m 去重，上限防無限成長。
        // Dir：路口臂方向（節點→外側，燈面朝向）；v70 近景自測機位推導用
        // v74 增登記路口幾何：Node 路口節點、CrossCenter 斑馬線帶中心
        // （臂中心線上）、StopPos 繪製停止線中心、HalfWidth 臂路半寬。
        // 舊版只有燈桿位置 Pos（路口近側右角：縱向 offset+1.2、橫向
        // 半寬+0.9），行人穿越以桿位為中心 ±6.5m，端點落在路中與
        // 街廓內（15m 路：桿橫向 8.4m，端點 1.9m 仍在車道內消失）；
        // 車流停等以桿位投影 -7m，車頭停在繪製停止線前約 4.4m。
        public struct SignalSpot
        {
            public Vector2 Pos; public int Phase; public Vector2 Dir;
            public Vector2 Node; public Vector2 CrossCenter;
            public Vector2 StopPos; public float HalfWidth;
        }
        public static readonly List<SignalSpot> Spots = new List<SignalSpot>();
        static readonly HashSet<long> spotKeys = new HashSet<long>();

        public static void RegisterSpot(Vector2 pos, int phase, Vector2 dir,
            Vector2 node, Vector2 crossCenter, Vector2 stopPos,
            float halfWidth)
        {
            if (Spots.Count >= 4000) return;
            long kx = Mathf.RoundToInt(pos.x * 0.5f) + 100000L;
            long kz = Mathf.RoundToInt(pos.y * 0.5f) + 100000L;
            long key = (kx << 32) | (uint)kz;
            if (!spotKeys.Add(key)) return;
            Spots.Add(new SignalSpot
            {
                Pos = pos, Phase = phase & 1, Dir = dir,
                Node = node, CrossCenter = crossCenter,
                StopPos = stopPos, HalfWidth = halfWidth,
            });
        }

        /// <summary>某相位在時間 t 的燈態：0 紅 / 1 黃 / 2 綠（與材質切換同一公式）。</summary>
        public static int StateAt(int phase, float time)
        {
            return SignalTimingLogic.VehicleStateAt(phase, time);
        }

        /// <summary>某相位在時間 t 的剩餘綠燈秒數（非綠燈回 0），
        /// 供行人穿越判斷是否來得及（v21）。</summary>
        public static float GreenRemaining(int phase, float time)
        {
            return SignalTimingLogic.GreenRemaining(phase, time);
        }

        /// <summary>TileMeshBuilder 建桶用的初始顏色（與本元件取材質一致）。</summary>
        public static Color LampColor(int phase, int lamp)
        {
            return BaseColors[phase & 1, lamp];
        }

        /// <summary>行人燈初始顏色：lamp 0 小紅人 / 1 小綠人（相位微偏移分材質）。</summary>
        public static Color PedLampColor(int phase, int lamp)
        {
            return lamp == 0
                ? new Color(0.47f + (phase & 1) * 0.01f, 0.09f, 0.07f)
                : new Color(0.09f + (phase & 1) * 0.01f, 0.86f, 0.31f);
        }

        /// <summary>倒數七段初始顏色：以藍通道微偏移編碼
        /// (phase, digit, seg) 使 28 段各成獨立材質（肉眼同為琥珀色）。</summary>
        public static Color CountdownSegColor(int phase, int digit, int seg)
        {
            int idx = (phase & 1) * 14 + digit * 7 + seg;
            return new Color(0.92f, 0.58f, 0.02f + idx * 0.004f);
        }

        readonly Material[,] mats = new Material[2, 3];
        readonly Material[,] pedMats = new Material[2, 2];
        readonly Material[,,] segMats = new Material[2, 2, 7];
        readonly int[] lastPed = { -1, -1 };       // 0 紅人/1 綠人亮/2 綠人滅(閃爍)
        readonly int[] lastCountdown = { -1, -1 };
        readonly int[] lastState = { -1, -1 }; // 0 紅 / 1 黃 / 2 綠

        void Awake()
        {
            for (int p = 0; p < 2; p++)
            {
                for (int l = 0; l < 3; l++)
                    mats[p, l] = SimMaterials.Get(BaseColors[p, l], false, 0.3f);
                for (int l = 0; l < 2; l++)
                    pedMats[p, l] = SimMaterials.Get(PedLampColor(p, l), false, 0.3f);
                for (int d = 0; d < 2; d++)
                    for (int sg = 0; sg < 7; sg++)
                        segMats[p, d, sg] = SimMaterials.Get(
                            CountdownSegColor(p, d, sg), false, 0.3f);
            }
            Apply(force: true);
            Debug.Log("[Signal] 動態號誌週期啟動 cycle=" + CycleSeconds
                      + "s 雙相位偏移30s（全圖同步近似）");
        }

        void Update()
        {
            Apply(force: false);
        }

        void Apply(bool force)
        {
            for (int p = 0; p < 2; p++)
            {
                int state = StateAt(p, Time.time);
                // continue 只跳過本相位車行燈，迴圈外 ApplyPed 每幀仍執行
                if (!force && state == lastState[p]) continue;
                lastState[p] = state;
                for (int l = 0; l < 3; l++)
                {
                    Color c = l == state ? Bright[l] : Dim[l];
                    Material m = mats[p, l];
                    if (m == null) continue;
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", c);
                }
                Debug.Log("[Signal] 相位" + p + " → "
                          + (state == 2 ? "綠" : state == 1 ? "黃" : "紅")
                          + " t=" + Time.time.ToString("0.0"));
            }
            ApplyPed(force);
        }

        static void SetMatColor(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        // v70 行人燈 + 倒數：只在狀態/秒數變化時切材質顏色，
        // 閃爍期每 0.5s 切一次，其餘每秒一次，成本可忽略。
        void ApplyPed(bool force)
        {
            float now = Time.time;
            for (int p = 0; p < 2; p++)
            {
                int ped = SignalTimingLogic.PedStateAt(p, now);
                int shown = ped == 0 ? 0
                    : ped == 1 || SignalTimingLogic.PedFlashOn(now) ? 1 : 2;
                if (force || shown != lastPed[p])
                {
                    lastPed[p] = shown;
                    SetMatColor(pedMats[p, 0], shown == 0 ? Bright[0] : Dim[0]);
                    SetMatColor(pedMats[p, 1], shown == 1 ? Bright[2] : Dim[2]);
                }
                int cd = SignalTimingLogic.PedCountdownAt(p, now);
                if (!force && cd == lastCountdown[p]) continue;
                lastCountdown[p] = cd;
                int tens, ones; bool showTens;
                SignalTimingLogic.CountdownDigits(cd, out tens, out ones,
                                                  out showTens);
                Color on = new Color(1.00f, 0.62f, 0.10f);
                Color off = new Color(0.20f, 0.12f, 0.03f);
                for (int d = 0; d < 2; d++)
                {
                    int mask = d == 0
                        ? (showTens ? SignalTimingLogic.SevenSegmentMask(tens) : 0)
                        : SignalTimingLogic.SevenSegmentMask(ones);
                    for (int sg = 0; sg < 7; sg++)
                        SetMatColor(segMats[p, d, sg],
                                    (mask & (1 << sg)) != 0 ? on : off);
                }
            }
        }
    }
}
