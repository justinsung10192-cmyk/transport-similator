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
    /// 誠實標註：全圖同相位同步（無逐路口時差/感應控制）、
    /// v20 起車流依號誌停等（見 TrafficManager）；玩家仍自由駕駛、不強制停等。
    /// 暫停（timeScale=0）時 Time.time 凍結，號誌同步凍結。
    /// </summary>
    public class SignalCycle : MonoBehaviour
    {
        public const float CycleSeconds = 60f;
        const float GreenSeconds = 26f;
        const float YellowSeconds = 3f;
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
        public struct SignalSpot { public Vector2 Pos; public int Phase; }
        public static readonly List<SignalSpot> Spots = new List<SignalSpot>();
        static readonly HashSet<long> spotKeys = new HashSet<long>();

        public static void RegisterSpot(Vector2 pos, int phase)
        {
            if (Spots.Count >= 4000) return;
            long kx = Mathf.RoundToInt(pos.x * 0.5f) + 100000L;
            long kz = Mathf.RoundToInt(pos.y * 0.5f) + 100000L;
            long key = (kx << 32) | (uint)kz;
            if (!spotKeys.Add(key)) return;
            Spots.Add(new SignalSpot { Pos = pos, Phase = phase & 1 });
        }

        /// <summary>某相位在時間 t 的燈態：0 紅 / 1 黃 / 2 綠（與材質切換同一公式）。</summary>
        public static int StateAt(int phase, float time)
        {
            float t = Mathf.Repeat(time + (phase & 1) * (CycleSeconds * 0.5f),
                                   CycleSeconds);
            return t < GreenSeconds ? 2
                 : t < GreenSeconds + YellowSeconds ? 1 : 0;
        }

        /// <summary>某相位在時間 t 的剩餘綠燈秒數（非綠燈回 0），
        /// 供行人穿越判斷是否來得及（v21）。</summary>
        public static float GreenRemaining(int phase, float time)
        {
            float t = Mathf.Repeat(time + (phase & 1) * (CycleSeconds * 0.5f),
                                   CycleSeconds);
            return t < GreenSeconds ? GreenSeconds - t : 0f;
        }

        /// <summary>TileMeshBuilder 建桶用的初始顏色（與本元件取材質一致）。</summary>
        public static Color LampColor(int phase, int lamp)
        {
            return BaseColors[phase & 1, lamp];
        }

        readonly Material[,] mats = new Material[2, 3];
        readonly int[] lastState = { -1, -1 }; // 0 紅 / 1 黃 / 2 綠

        void Awake()
        {
            for (int p = 0; p < 2; p++)
                for (int l = 0; l < 3; l++)
                    mats[p, l] = SimMaterials.Get(BaseColors[p, l], false, 0.3f);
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
        }
    }
}
