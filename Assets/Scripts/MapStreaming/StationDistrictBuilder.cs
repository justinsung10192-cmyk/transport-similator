using System.Collections.Generic;
using KaohsiungSim.Content;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.MapStreaming
{
    /// <summary>
    /// v36 高雄車站特區精做範例（2026-12-14 重做：拱形高度場天棚/十字有機
    /// 輪廓/南端分岔/兩棟 57.7m 大樓/去方塊原語，程序近似、非逐處測繪）。
    ///
    /// 查證來源（2026-12-14 網路查證）：
    /// - 高雄市政府《高雄畫刊》takao.kcg.gov.tw/article/3529：雲朵天棚由
    ///   Mecanoo 設計、國內車站最大無柱拱頂桁架、79 支花托造型支柱最高
    ///   15m、燈籠形照明呼應廟埕；天棚上方「高雄綠之丘」空中花園向東西
    ///   延伸橫跨站東/站西路串聯綠園道；下沉式廣場成圓連通臺鐵與捷運；
    ///   舊站帝冠式、唐破風屋檐、2002 南遷 82m、2021 遷回南側入口；
    ///   紅鯉魚噴泉將於站前廣場重現。
    /// - 天棚跨度約東西 677m × 南北 340m（公開報導值，與 OSM 環
    ///   665×335m 接近，採 OSM 環佔地）。
    /// - 舊站 1941 竣工、帝冠式（西式 RC 主體+日式大屋頂）、正面「高」
    ///   字輪廓、車寄門廊（維基/中央社）。
    /// - 公車站：高雄車站（中山路）53/83/100/205、（建國路）多路線、
    ///   （站東路）、（九如路）（維基/TDX 整理）；建國二路為電腦街
    ///   （日本橋3C/原價屋/順發等，店名查證、位置近似）。
    /// - 周邊具名建築位置依 OSM（康橋商旅/御宿商旅/國光客運高雄站/
    ///   JOHO HOTEL/頭等艙高雄駅前館/高雄站前保安宮/國城資訊廣場/
    ///   台灣港務公司/長明派出所/上陞商務大飯店/中將電子），招牌
    ///   造型為台灣常見燈箱/橫式招牌近似，非逐店實景。
    /// 座標：原點高雄車站附近，x 東、z 北（公尺）。舊站中心約 (42,-176)，
    /// 建國路 z≈-255（東段）/-230（西段），中山一路 x≈13~42，
    /// 站東路 x≈145、站西路 x≈-40、九如二路 z≈150、博愛一路 x≈55。
    /// 全部幾何進分塊合併分桶（不新增逐件 GameObject，僅招牌文字）。
    /// </summary>
    public static class StationDistrictBuilder
    {
        delegate TileMeshBuilder.Bucket BucketFn(string key, Color color,
            bool shadow, float smoothness);

        static BucketFn B;
        static TileMeshBuilder.BuiltTile Built;
        static readonly Dictionary<string, TileMeshBuilder.Bucket> BucketRefs
            = new Dictionary<string, TileMeshBuilder.Bucket>();
        // v58 delta 量測：首次取桶時記錄該桶既有面數為 baseline。
        // 單次特區建置期間無一般幾何交錯寫入（TileMeshBuilder
        // 逐 feature 呼叫），結束時 current-baseline 總和即特區
        // 新增面數，不含共享分桶內的一般幾何，避免與效能預算
        // 已註冊的建築/地面等重複計數（舊版累計分桶總量）。
        static readonly Dictionary<string, int> BucketBaseline
            = new Dictionary<string, int>();
        /// <summary>最近一次特區建置的 delta 面數（v58，供校準
        /// BuildingTemplateLibrary 規劃常數；未建置為 -1）。</summary>
        public static int LastDeltaTriangles = -1;
        public static string LastDeltaWhere = "";

        static BucketFn Wrap(
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket)
        {
            BucketRefs.Clear();
            BucketBaseline.Clear();
            return (key, color, shadow, smooth) =>
            {
                TileMeshBuilder.Bucket b = getBucket(key, color, shadow, smooth);
                if (!BucketRefs.ContainsKey(key))
                {
                    BucketRefs[key] = b;
                    BucketBaseline[key] = b.Builder.TriangleCount;
                }
                return b;
            };
        }

        static void LogTriangleBudget(string where)
        {
            int delta = 0;
            foreach (KeyValuePair<string, TileMeshBuilder.Bucket> kv in BucketRefs)
                delta += kv.Value.Builder.TriangleCount
                    - BucketBaseline[kv.Key];
            LastDeltaTriangles = delta;
            LastDeltaWhere = where;
            Debug.Log("[StationDistrict] " + where + " buckets="
                + BucketRefs.Count + " deltaTris=" + delta
                + " (district-only, excl. shared generic)");
        }

        // ---- 共用材質桶（v36 重做去過曝：White 0.93->0.78、
        // Paving 0.47->0.34、天棚 0.92->0.74；鋪面/草/瓦/磚走紋理桶）----
        static MeshBuilder White { get { return B("st_white", new Color(0.78f, 0.78f, 0.75f), true, 0.35f).Builder; } }
        static MeshBuilder Cream { get { return B("st_cream", new Color(0.70f, 0.64f, 0.52f), true, 0.15f).Builder; } }
        static MeshBuilder WarmUnder { get { return B("st_under", new Color(0.66f, 0.61f, 0.52f), false, 0.2f).Builder; } }
        static MeshBuilder Steel { get { return B("st_steel", new Color(0.46f, 0.49f, 0.51f), true, 0.55f).Builder; } }
        static MeshBuilder DarkSteel { get { return B("st_darksteel", new Color(0.23f, 0.25f, 0.27f), true, 0.45f).Builder; } }
        static MeshBuilder Glass { get { return B("st_glass", new Color(0.20f, 0.34f, 0.42f), false, 0.8f).Builder; } }
        static MeshBuilder GlassLight { get { return B("st_glass_l", new Color(0.40f, 0.56f, 0.62f), false, 0.8f).Builder; } }
        static MeshBuilder Green { get { return B("tex7_st_leaf", new Color(0.17f, 0.38f, 0.18f), false, 0.0f).Builder; } }
        static MeshBuilder GreenDark { get { return B("tex7_st_leaf_d", new Color(0.09f, 0.23f, 0.11f), false, 0.0f).Builder; } }
        static MeshBuilder GreenLight { get { return B("tex7_st_leaf_l", new Color(0.26f, 0.47f, 0.20f), false, 0.0f).Builder; } }
        static MeshBuilder Paving { get { return B("tex0_st_paving", new Color(0.47f, 0.45f, 0.41f), false, 0.08f).Builder; } }
        static MeshBuilder PavingDark { get { return B("tex0_st_paving_d", new Color(0.34f, 0.33f, 0.31f), false, 0.15f).Builder; } }
        static MeshBuilder PavingWarm { get { return B("tex0_st_paving_w", new Color(0.48f, 0.41f, 0.32f), false, 0.15f).Builder; } }
        static MeshBuilder Trunk { get { return B("st_trunk", new Color(0.30f, 0.22f, 0.16f), true, 0.1f).Builder; } }
        static MeshBuilder LampGlow { get { return B("st_lamp", new Color(0.92f, 0.80f, 0.55f), false, 0.2f).Builder; } }
        static MeshBuilder Red { get { return B("st_red", new Color(0.68f, 0.12f, 0.12f), false, 0.3f).Builder; } }
        static MeshBuilder Blue { get { return B("st_blue", new Color(0.09f, 0.27f, 0.52f), false, 0.3f).Builder; } }
        static MeshBuilder Water { get { return B("st_water", new Color(0.13f, 0.30f, 0.42f), false, 0.45f).Builder; } }
        static MeshBuilder Wood { get { return B("st_wood", new Color(0.46f, 0.33f, 0.22f), false, 0.15f).Builder; } }
        // 紋理桶：tex0 鋪面2m磚 / tex1 草 / tex2 菱形瓦 / tex3 紅磚 /
        // tex4 洗石子 / tex5 鋁板 / tex6 混凝土（SimMaterials 程序紋理）
        static MeshBuilder CanopyTop { get { return B("tex5_station_canopy", new Color(0.64f, 0.63f, 0.59f), true, 0.25f).Builder; } }
        static MeshBuilder CanopyUnder { get { return B("tex5_station_canopy_under", new Color(0.76f, 0.72f, 0.64f), false, 0.15f).Builder; } }
        static MeshBuilder GreenHill { get { return B("tex1_st_greenhill", new Color(0.15f, 0.33f, 0.16f), false, 0.0f).Builder; } }
        static MeshBuilder RoofTile { get { return B("tex2_st_rooftile", new Color(0.34f, 0.35f, 0.33f), true, 0.2f).Builder; } }
        static MeshBuilder BrickTex { get { return B("tex3_khs_brick", new Color(0.66f, 0.30f, 0.22f), true, 0.15f).Builder; } }
        static MeshBuilder WashStone { get { return B("tex4_oldstation_wall", new Color(0.74f, 0.71f, 0.65f), true, 0.15f).Builder; } }
        static MeshBuilder Concrete { get { return B("tex6_st_concrete", new Color(0.52f, 0.51f, 0.48f), true, 0.2f).Builder; } }

        static MeshBuilder Colored(string key, Color c, bool shadow = false)
        {
            return B(key, c, shadow, 0.25f).Builder;
        }

        static float YawOf(Vector2 dir)
        {
            return Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
        }

        static void Label(string text, Vector3 pos, Vector2 faceDir,
            float charHeight, Color color)
        {
            LandmarkBuilder.AddLabel(text, pos, faceDir, charHeight, color);
        }

        /// <summary>招牌板（v36 重做：深色邊框實體牌、字高受寬度約束
        /// 防浮字溢出、背後支架貼附立面）。faceDir 為可讀面朝向。</summary>
        static void SignBoard(string text, Vector3 center, Vector2 faceDir,
            float width, float height, Color board, Color textColor,
            float charHeight)
        {
            Vector2 d = faceDir.normalized;
            Vector2 side = new Vector2(d.y, -d.x);
            float yaw = YawOf(faceDir);
            // 深邊框底板（略大於牌面）+牌面
            DarkSteel.AddBox(center - new Vector3(d.x, 0f, d.y) * 0.06f,
                new Vector3(width + 0.34f, height + 0.34f, 0.14f), yaw);
            string key = "st_sign_" + ColorUtility.ToHtmlStringRGB(board);
            Colored(key, board).AddBox(center,
                new Vector3(width, height, 0.16f), yaw);
            // 支架：兩支斜撐連回立面（-faceDir 方向）
            foreach (float f in new[] { -0.36f, 0.36f })
            {
                Vector2 p = new Vector2(center.x, center.z) + side * (width * f);
                DarkSteel.AddBeam(
                    new Vector3(p.x, center.y - height * 0.32f, p.y),
                    new Vector3(p.x - d.x * 1.1f, center.y - height * 0.32f - 0.55f,
                        p.y - d.y * 1.1f), 0.09f);
            }
            // 字高約束：CJK 全形約 1.0 字寬、ASCII 約 0.55，取保守估計
            float estWidth = 0f;
            for (int i = 0; i < text.Length; i++)
                estWidth += text[i] < 128 ? 0.58f : 1.02f;
            float fit = estWidth > 0.1f ? (width * 0.92f) / estWidth : charHeight;
            float ch = Mathf.Min(charHeight, Mathf.Min(fit, height * 0.78f));
            Label(text, center + new Vector3(d.x, 0f, d.y) * 0.15f,
                faceDir, ch, textColor);
        }

        /// <summary>兩行 fascia 站名牌（中文大字+英文小字，實體牌面）。</summary>
        static void FasciaSign(string line1, string line2, Vector3 center,
            Vector2 faceDir, float width, float height)
        {
            Vector2 d = faceDir.normalized;
            float yaw = YawOf(faceDir);
            DarkSteel.AddBox(center - new Vector3(d.x, 0f, d.y) * 0.08f,
                new Vector3(width + 0.5f, height + 0.5f, 0.22f), yaw);
            Colored("st_fascia", new Color(0.80f, 0.79f, 0.75f)).AddBox(
                center, new Vector3(width, height, 0.24f), yaw);
            Vector3 face = center + new Vector3(d.x, 0f, d.y) * 0.20f;
            Label(line1, face + Vector3.up * (height * 0.20f), faceDir,
                Mathf.Min(height * 0.52f, width / (line1.Length * 1.05f)),
                new Color(0.10f, 0.15f, 0.24f));
            Label(line2, face - Vector3.up * (height * 0.30f), faceDir,
                Mathf.Min(height * 0.26f, width / (line2.Length * 0.62f)),
                new Color(0.25f, 0.32f, 0.42f));
        }

        /// <summary>直式燈箱招牌（縮小貼附：寬 0.62、雙支架臂連立面）。</summary>
        static void VerticalSign(string text, Vector2 at, Vector2 faceDir,
            Color board, float baseY = 0f)
        {
            string display = text.Length > 7 ? text.Substring(0, 7) : text;
            float h = 0.55f + display.Length * 0.52f;
            Vector2 d = faceDir.normalized;
            string key = "st_sign_" + ColorUtility.ToHtmlStringRGB(board);
            Colored(key, board).AddBox(
                new Vector3(at.x, baseY + 1.15f + h * 0.5f, at.y),
                new Vector3(0.62f, h, 0.14f), YawOf(faceDir));
            DarkSteel.AddBox(
                new Vector3(at.x, baseY + 1.15f + h * 0.5f, at.y)
                    - new Vector3(d.x, 0f, d.y) * 0.05f,
                new Vector3(0.74f, h + 0.14f, 0.08f), YawOf(faceDir));
            foreach (float f in new[] { 0.22f, 0.78f })
                DarkSteel.AddBeam(
                    new Vector3(at.x, baseY + 1.15f + h * f, at.y),
                    new Vector3(at.x - d.x * 1.3f, baseY + 1.15f + h * f,
                        at.y - d.y * 1.3f), 0.07f);
            Label(string.Join("\n", display.ToCharArray()),
                new Vector3(at.x + d.x * 0.13f, baseY + 1.15f + h * 0.5f,
                    at.y + d.y * 0.13f),
                faceDir, 0.44f, Color.white);
        }

        static float Hash01(float x, float z, float salt)
        {
            float v = Mathf.Sin(x * 12.9898f + z * 78.233f + salt * 37.719f)
                      * 43758.5453f;
            return v - Mathf.Floor(v);
        }

        /// <summary>行道樹（v36 重做：分叉幹+5-7 團小冠錯落、平滑法線、
        /// 降飽和綠，非菱形傘）。</summary>
        static void Tree(Vector2 at, float baseY, float scale, int variant)
        {
            float trunkH = 3.1f * scale;
            Vector3 baseP = new Vector3(at.x, baseY, at.y);
            Vector3 fork = baseP + new Vector3(
                (Hash01(at.x, at.y, 1f) - 0.5f) * 0.5f * scale,
                trunkH, (Hash01(at.x, at.y, 2f) - 0.5f) * 0.5f * scale);
            Trunk.AddSweepTube(new List<Vector3>
                { baseP, baseP + Vector3.up * (trunkH * 0.55f), fork },
                0.21f * scale, 0.12f * scale, 6);
            int clusters = 8 + variant % 3; // v65 8-10 小團葉簇
            for (int i = 0; i < clusters; i++)
            {
                float a = i * 2.399f + variant * 0.7f; // 黃金角錯落
                float dist = (i == 0 ? 0.2f : 0.75f + Hash01(at.x, at.y, i) * 0.85f) * scale;
                float cy = baseY + trunkH + (0.9f + Hash01(at.y, at.x, i + 9) * 1.7f) * scale;
                Vector3 c = new Vector3(at.x + Mathf.Cos(a) * dist, cy,
                    at.y + Mathf.Sin(a) * dist);
                Trunk.AddSweepTube(new List<Vector3> { fork,
                    Vector3.Lerp(fork, c, 0.55f) + Vector3.up * (0.22f * scale), c },
                    0.09f * scale, 0.045f * scale, 5);
                MeshBuilder canopy = (variant + i) % 3 == 0 ? Green
                    : (variant + i) % 3 == 1 ? GreenLight : GreenDark;
                float r = (0.62f + Hash01(at.x + i, at.y, 3f) * 0.45f) * scale;
                canopy.AddCanopy(c, r, r * 0.72f, 9);
            }
        }

        static void PalmTree(Vector2 at, float baseY, float scale)
        {
            // 中山路椰子樹：弧形幹（掃掠）+弧形垂葉（二次曲線掃掠收分）
            Vector3 baseP = new Vector3(at.x, baseY, at.y);
            float lean = Hash01(at.x, at.y, 5f) * 6.283f;
            Vector3 leanDir = new Vector3(Mathf.Cos(lean), 0f, Mathf.Sin(lean));
            Vector3 top = baseP + leanDir * (1.5f * scale)
                          + Vector3.up * (6.6f * scale);
            Trunk.AddSweepTube(new List<Vector3> { baseP,
                baseP + leanDir * (0.35f * scale) + Vector3.up * (2.4f * scale),
                baseP + leanDir * (0.95f * scale) + Vector3.up * (4.6f * scale),
                top }, 0.24f * scale, 0.13f * scale, 7);
            // 椰果串
            Colored("st_coconut", new Color(0.42f, 0.36f, 0.20f))
                .AddCanopy(top - Vector3.up * (0.35f * scale),
                    0.42f * scale, 0.48f * scale, 7);
            for (int i = 0; i < 11; i++)
            {
                float a = i * Mathf.PI * 2f / 11f + lean;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var pts = new List<Vector3>();
                for (int k = 0; k <= 4; k++)
                {
                    float t = k / 4f;
                    pts.Add(top + dir * (t * 3.1f * scale)
                        + Vector3.up * ((Mathf.Sin(t * 1.9f) * 0.85f
                                         - t * t * 1.55f) * scale));
                }
                (i % 2 == 0 ? GreenDark : Green).AddSweepTube(
                    pts, 0.10f * scale, 0.02f * scale, 5);
            }
        }

        /// <summary>琉球松（雄中前庭）：斜幹分叉+多團針葉墊（v38 去圓盤感：
        /// 每層 5 團小冠錯落、枝條連到各團，不再是單片扁圓盤）。</summary>
        static void PineTree(Vector2 at, float baseY, float scale, int variant)
        {
            Vector3 baseP = new Vector3(at.x, baseY, at.y);
            float a = variant * 1.13f;
            Vector3 lean = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Vector3 top = baseP + lean * (1.1f * scale)
                          + Vector3.up * (4.6f * scale);
            Trunk.AddSweepTube(new List<Vector3> { baseP,
                baseP + lean * (0.4f * scale) + Vector3.up * (2.2f * scale),
                top }, 0.30f * scale, 0.14f * scale, 7);
            for (int tier = 0; tier < 3; tier++)
            {
                float ty = baseY + (3.0f + tier * 1.0f) * scale;
                float tr = (2.5f - tier * 0.55f) * scale;
                Vector3 c = baseP + lean * ((0.55f + tier * 0.3f) * scale)
                            + Vector3.up * (ty - baseY);
                for (int k = 0; k < 5; k++)
                {
                    float ang = a + tier * 0.9f + k * (Mathf.PI * 2f / 5f)
                                + ((k * 37 + variant * 11) % 10) * 0.05f;
                    float dist = k == 0 ? 0f : tr * (0.55f + (k % 3) * 0.16f);
                    Vector3 pad = c + new Vector3(Mathf.Cos(ang), 0f,
                        Mathf.Sin(ang)) * dist
                        + Vector3.up * (((k * 29 + tier * 7) % 5) - 2)
                            * 0.09f * scale;
                    float pr = tr * (k == 0 ? 0.52f : 0.40f + (k % 3) * 0.05f);
                    if (k > 0)
                        Trunk.AddSweepTube(new List<Vector3> {
                            c - Vector3.up * (0.25f * scale),
                            (c + pad) * 0.5f, pad }, 0.07f * scale,
                            0.04f * scale, 5);
                    ((tier + k) % 2 == 0 ? GreenDark : Green).AddCanopy(
                        pad, pr, pr * 0.42f, 9);
                }
            }
        }

        static void Shrub(Vector2 at, float baseY, float radius, int variant)
        {
            // 2-3 團小灌木錯落（非單顆球）
            for (int i = 0; i < 3; i++)
            {
                float a = i * 2.1f + variant;
                Vector2 p = at + new Vector2(Mathf.Cos(a), Mathf.Sin(a))
                            * (radius * (i == 0 ? 0f : 0.55f));
                MeshBuilder m = (variant + i) % 2 == 0 ? GreenDark : Green;
                float r = radius * (i == 0 ? 0.82f : 0.58f);
                m.AddCanopy(new Vector3(p.x, baseY + r * 0.55f, p.y),
                    r, r * 0.66f, 7);
            }
        }

        static void Lamp(Vector2 at, float baseY, float height)
        {
            DarkSteel.AddCylinder(new Vector3(at.x, baseY, at.y), 0.07f, height, 6);
            DarkSteel.AddFrustumCylinder(new Vector3(at.x, baseY, at.y),
                0.22f, 0.13f, 0.55f, 8);
            LampGlow.AddLathe(new Vector3(at.x, baseY + height, at.y),
                new List<Vector2> { new Vector2(0.05f, 0f),
                    new Vector2(0.30f, 0.10f), new Vector2(0.34f, 0.30f),
                    new Vector2(0.20f, 0.48f), new Vector2(0.05f, 0.54f) }, 9);
            DarkSteel.AddFrustumCylinder(
                new Vector3(at.x, baseY + height + 0.52f, at.y),
                0.42f, 0.10f, 0.26f, 8);
        }

        static void Bench(Vector2 at, float baseY, float yawDeg)
        {
            // 木條椅：4 座條+3 背條+鑄鐵側架+扶手（細節密度）
            float yaw = yawDeg * Mathf.Deg2Rad;
            Vector2 along = new Vector2(Mathf.Cos(yaw), -Mathf.Sin(yaw));
            Vector2 fwd = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
            for (int i = 0; i < 4; i++)
            {
                Vector2 p = at + fwd * (-0.21f + i * 0.14f);
                Wood.AddBox(new Vector3(p.x, baseY + 0.46f, p.y),
                    new Vector3(2.2f, 0.055f, 0.11f), yawDeg);
            }
            for (int i = 0; i < 3; i++)
            {
                Vector2 p = at - fwd * 0.30f;
                Wood.AddOrientedBox(
                    new Vector3(p.x, baseY + 0.66f + i * 0.19f, p.y),
                    new Vector3(2.2f, 0.13f, 0.05f),
                    Quaternion.Euler(0f, yawDeg, 0f)
                        * Quaternion.Euler(-12f, 0f, 0f));
            }
            foreach (float s in new[] { -0.95f, 0.95f })
            {
                Vector2 p = at + along * s;
                DarkSteel.AddBox(new Vector3(p.x, baseY + 0.23f, p.y),
                    new Vector3(0.09f, 0.46f, 0.52f), yawDeg);
                Vector2 arm = p + fwd * 0.02f;
                DarkSteel.AddBox(new Vector3(arm.x, baseY + 0.68f, arm.y),
                    new Vector3(0.08f, 0.06f, 0.58f), yawDeg);
                DarkSteel.AddBox(new Vector3(p.x, baseY + 0.82f, p.y)
                        - new Vector3(fwd.x, 0f, fwd.y) * 0.28f,
                    new Vector3(0.08f, 0.72f, 0.08f), yawDeg);
            }
        }

        /// <summary>欄杆段：上下橫桿（掃掠）+直欄杆，a/b 為底端點。</summary>
        static void Railing(Vector3 a, Vector3 b, float height, MeshBuilder m)
        {
            m.AddSweepTube(new List<Vector3> {
                a + Vector3.up * height, b + Vector3.up * height },
                0.045f, 0.045f, 6);
            m.AddSweepTube(new List<Vector3> {
                a + Vector3.up * (height * 0.55f),
                b + Vector3.up * (height * 0.55f) }, 0.03f, 0.03f, 5);
            float len = (b - a).magnitude;
            // v59 直柱間距依品質級分級（單一來源見
            // BuildingTemplateLibrary.RailingPostSpacingFor；
            // High/Ultra 0.55m 與 v58 相同）
            float spacing = BuildingTemplateLibrary
                .RailingPostSpacingFor(ContentRegistry.CurrentTier);
            int n = Mathf.Max(2, Mathf.FloorToInt(len / spacing));
            for (int i = 0; i <= n; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, (float)i / n);
                m.AddCylinder(p, 0.028f, height, 5);
            }
        }

        /// <summary>植栽槽：混凝土槽+土+灌木/花。</summary>
        static void Planter(Vector2 at, float baseY, float yawDeg, int variant)
        {
            Concrete.AddRoundedBox(new Vector3(at.x, baseY + 0.32f, at.y),
                new Vector3(2.6f, 0.64f, 1.1f), 0.16f, yawDeg, 3);
            Colored("st_soil", new Color(0.24f, 0.18f, 0.13f)).AddBox(
                new Vector3(at.x, baseY + 0.62f, at.y),
                new Vector3(2.35f, 0.08f, 0.88f), yawDeg);
            float yaw = yawDeg * Mathf.Deg2Rad;
            Vector2 along = new Vector2(Mathf.Cos(yaw), -Mathf.Sin(yaw));
            Shrub(at - along * 0.7f, baseY + 0.6f, 0.55f, variant);
            Shrub(at + along * 0.65f, baseY + 0.6f, 0.48f, variant + 1);
            Colored("st_flower", new Color(0.72f, 0.30f, 0.38f))
                .AddCanopy(new Vector3(at.x, baseY + 1.0f, at.y),
                    0.42f, 0.30f, 7);
        }

        static void Bollard(Vector2 at, float baseY)
        {
            DarkSteel.AddLathe(new Vector3(at.x, baseY, at.y),
                new List<Vector2> { new Vector2(0.13f, 0f),
                    new Vector2(0.11f, 0.55f), new Vector2(0.13f, 0.72f),
                    new Vector2(0.05f, 0.82f) }, 8);
            LampGlow.AddCylinder(new Vector3(at.x, baseY + 0.58f, at.y),
                0.115f, 0.07f, 8);
        }

        static readonly Color[] PeopleColors =
        {
            new Color(0.62f, 0.30f, 0.26f), new Color(0.28f, 0.40f, 0.58f),
            new Color(0.72f, 0.58f, 0.30f), new Color(0.34f, 0.48f, 0.36f),
            new Color(0.78f, 0.77f, 0.74f), new Color(0.28f, 0.28f, 0.32f),
            new Color(0.64f, 0.48f, 0.52f), new Color(0.30f, 0.50f, 0.52f),
        };

        /// <summary>靜態候車/行人（低多邊形，位置近似，非即時 NPC）。</summary>
        static void Person(Vector2 at, float baseY, int variant, bool sitting)
        {
            Color shirt = PeopleColors[variant % PeopleColors.Length];
            Color pants = PeopleColors[(variant + 3) % PeopleColors.Length];
            MeshBuilder shirtM = Colored("st_ppl_" + (variant % PeopleColors.Length), shirt);
            MeshBuilder pantsM = Colored("st_ppl_" + ((variant + 3) % PeopleColors.Length), pants);
            MeshBuilder skin = Colored("st_skin", new Color(0.92f, 0.76f, 0.62f));
            if (sitting)
            {
                pantsM.AddBox(new Vector3(at.x, baseY + 0.48f, at.y),
                    new Vector3(0.34f, 0.16f, 0.55f), 0f);
                shirtM.AddFrustumCylinder(new Vector3(at.x, baseY + 0.55f, at.y - 0.1f),
                    0.20f, 0.16f, 0.62f, 7);
                skin.AddCanopy(new Vector3(at.x, baseY + 1.32f, at.y - 0.1f),
                    0.16f, 0.18f, 7);
            }
            else
            {
                pantsM.AddFrustumCylinder(new Vector3(at.x, baseY, at.y),
                    0.17f, 0.15f, 0.82f, 7);
                shirtM.AddFrustumCylinder(new Vector3(at.x, baseY + 0.82f, at.y),
                    0.21f, 0.17f, 0.62f, 7);
                skin.AddCanopy(new Vector3(at.x, baseY + 1.62f, at.y),
                    0.17f, 0.19f, 7);
                // 背包/提袋小盒增加辨識
                if (variant % 2 == 0)
                    pantsM.AddBox(new Vector3(at.x, baseY + 1.08f, at.y - 0.26f),
                        new Vector3(0.34f, 0.46f, 0.16f), 0f);
            }
        }

        static bool PointInRing(List<Vector2> ring, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                Vector2 a = ring[i], b = ring[j];
                if ((a.y > p.y) != (b.y > p.y)
                    && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        static List<Vector2> ScaleRing(List<Vector2> ring, Vector2 center, float f)
        {
            var result = new List<Vector2>(ring.Count);
            for (int i = 0; i < ring.Count; i++)
                result.Add(center + (ring[i] - center) * f);
            return result;
        }

        /// <summary>
        /// 車站本體+特區入口。ring 為 OSM 高雄車站天棚環，c 為其重心。
        /// 由 LandmarkBuilder.BuildKaohsiungStation 呼叫（同分塊合併）。
        /// </summary>
        public static void BuildStation(List<Vector2> ring, Vector2 c,
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket,
            TileMeshBuilder.BuiltTile built)
        {
            B = Wrap(getBucket);
            Built = built;
            BuildCanopyAndGreenHill(ring, c);
            BuildHallsAndSunkenPlaza();
            BuildSouthPlaza();
            BuildNorthPlaza();
            BuildBusStops();
            BuildSurroundingSigns();
            BuildStreetFurniture();
            LogTriangleBudget("station district");
            built.Landmarks++;
        }

        // ================= 雲朵天棚 + 綠之丘（v36 重做） =================
        // 查證：天棚 677x340m、中央拱頂高 23m、無柱跨 75m、79 支花柱
        // 最高 15m、十字/有機曲線形（東西翼長、南北短、南端分岔環抱
        // 舊站）、雲朵鋁板霧白、綠之丘覆蓋棚頂大部分（植栽 17500m2）。
        // 形狀以超橢圓葉瓣聯集近似：東西翼 + 南北脊 + 南端雙岔，
        // 中軸南端挖 notch 環抱舊站；邊界加正弦波浪（刪 scallop 飛碟邊）。
        static float LobeQ(float x, float z, float cx, float cz,
            float rx, float rz)
        {
            float dx = Mathf.Abs(x - cx) / rx;
            float dz = Mathf.Abs(z - cz) / rz;
            return Mathf.Pow(dx, 2.6f) + Mathf.Pow(dz, 2.6f);
        }

        static float CanopyQ(float x, float z)
        {
            float q = LobeQ(x, z, 42f, -42f, 338f, 108f);       // 東西翼
            q = Mathf.Min(q, LobeQ(x, z, 42f, -48f, 92f, 168f)); // 南北脊
            q = Mathf.Min(q, LobeQ(x, z, -28f, -178f, 95f, 58f)); // 南西岔
            q = Mathf.Min(q, LobeQ(x, z, 112f, -178f, 95f, 58f)); // 南東岔
            return q;
        }

        static bool CanopyInside(float x, float z)
        {
            // 南端 notch：環抱舊站（42,-176）與站前廣場中軸
            if (LobeQ(x, z, 42f, -204f, 42f, 54f) < 1.0f) return false;
            float ang = Mathf.Atan2(z + 50f, x - 42f);
            float wave = 1.0f + 0.030f * Mathf.Sin(ang * 9f + 1.3f)
                             + 0.018f * Mathf.Sin(ang * 17f);
            return CanopyQ(x, z) < wave;
        }

        /// <summary>天棚拱形高度場：邊緣 12.9m -> 中央拱頂 23m。</summary>
        static float CanopyHeight(float x, float z)
        {
            float t = Mathf.Clamp01(1f - CanopyQ(x, z));
            float arch = Mathf.Pow(t, 0.85f);
            float wingFall = 1f - 0.35f * Mathf.Pow(
                Mathf.Clamp01(Mathf.Abs(x - 42f) / 338f), 2f);
            return 12.9f + 10.1f * arch * wingFall;
        }

        static bool GreenInside(float x, float z)
        {
            if (!CanopyInside(x, z)) return false;
            if (CanopyQ(x, z) > 0.955f) return false; // v65 綠丘覆至邊緣，刪寬白邊帶
            if (Mathf.Abs(z + 42f) < 4.6f) return false;   // 東西步道
            if (Mathf.Abs(z + 34.5f) < 2.2f) return false; // 自行車道
            if (Mathf.Abs(x - 42f) < 3.8f && z > -150f) return false; // 南北步道
            return true;
        }

        static float GreenHeight(float x, float z)
        {
            return CanopyHeight(x, z) + 0.42f
                + 0.85f * Mathf.Sin(x * 0.021f + z * 0.013f)
                + 0.60f * Mathf.Sin(x * 0.007f - z * 0.017f)
                + 0.35f * Mathf.Sin(x * 0.045f - z * 0.031f);
        }

        /// <summary>沿高度場的步道帶（分段四邊形+路緣掃掠管）。</summary>
        static void HillPath(Vector2 from, Vector2 to, float width,
            MeshBuilder m)
        {
            Vector2 dir = (to - from).normalized;
            Vector2 side = new Vector2(dir.y, -dir.x);
            float len = (to - from).magnitude;
            int steps = Mathf.Max(2, Mathf.FloorToInt(len / 7f));
            Vector3 prevL = Vector3.zero, prevR = Vector3.zero;
            bool hasPrev = false;
            var curbL = new List<Vector3>();
            var curbR = new List<Vector3>();
            for (int i = 0; i <= steps; i++)
            {
                Vector2 p = Vector2.Lerp(from, to, (float)i / steps);
                if (!CanopyInside(p.x, p.y)) { hasPrev = false; continue; }
                float y = CanopyHeight(p.x, p.y) + 0.52f;
                Vector3 l = new Vector3(p.x - side.x * width * 0.5f, y,
                    p.y - side.y * width * 0.5f);
                Vector3 r = new Vector3(p.x + side.x * width * 0.5f, y,
                    p.y + side.y * width * 0.5f);
                if (hasPrev) m.AddQuad(prevR, prevL, l, r);
                prevL = l; prevR = r; hasPrev = true;
                curbL.Add(l); curbR.Add(r);
            }
            if (curbL.Count > 1)
            {
                Concrete.AddSweepTube(curbL, 0.13f, 0.13f, 5);
                Concrete.AddSweepTube(curbR, 0.13f, 0.13f, 5);
            }
        }

        static void BuildCanopyAndGreenHill(List<Vector2> osmRing, Vector2 osmC)
        {
            const float step = 7f;
            const float ox = -308f, oz = -245f;
            const int nx = 100, nz = 54; // x -308..392, z -245..133
            // 拱頂面（鋁板紋理）+暖色底面（下移 1.5m 殼厚）
            CanopyTop.AddHeightFieldGrid(ox, oz, step, step, nx, nz,
                (x, z) => CanopyHeight(x, z),
                (x, z) => CanopyInside(x, z), false, 0.05f);
            CanopyUnder.AddHeightFieldGrid(ox, oz, step, step, nx, nz,
                (x, z) => CanopyHeight(x, z) - 1.5f,
                (x, z) => CanopyInside(x, z), true, 0.05f);
            // 波浪邊 fascia 帶：邊界格外緣立面（頂面->底面）
            for (int iz = 0; iz < nz; iz++)
                for (int ix = 0; ix < nx; ix++)
                {
                    float cx = ox + (ix + 0.5f) * step;
                    float cz = oz + (iz + 0.5f) * step;
                    if (!CanopyInside(cx, cz)) continue;
                    float x0 = ox + ix * step, x1 = x0 + step;
                    float z0 = oz + iz * step, z1 = z0 + step;
                    // 四鄰居外側 -> 該邊立面
                    if (!CanopyInside(cx, cz - step))
                        FasciaEdge(x0, z0, x1, z0);
                    if (!CanopyInside(cx, cz + step))
                        FasciaEdge(x1, z1, x0, z1);
                    if (!CanopyInside(cx - step, cz))
                        FasciaEdge(x0, z1, x0, z0);
                    if (!CanopyInside(cx + step, cz))
                        FasciaEdge(x1, z0, x1, z1);
                }
            // 綠之丘高度場（覆蓋棚頂大部分）
            GreenHill.AddHeightFieldGrid(ox, oz, step, step, nx, nz,
                (x, z) => GreenHeight(x, z),
                (x, z) => GreenInside(x, z), false, 0.08f);
            // 綠丘邊緣欄杆：綠格鄰非綠格的邊上立柱+扶手段（步道開口除外）
            for (int iz = 0; iz < nz; iz++)
                for (int ix = 0; ix < nx; ix++)
                {
                    float cx = ox + (ix + 0.5f) * step;
                    float cz = oz + (iz + 0.5f) * step;
                    if (!GreenInside(cx, cz)) continue;
                    if (CanopyQ(cx, cz) < 0.80f) continue; // 只做外緣
                    float x0 = ox + ix * step, x1 = x0 + step;
                    float z0 = oz + iz * step, z1 = z0 + step;
                    if (!GreenInside(cx, cz - step) && CanopyInside(cx, cz - step))
                        RailEdge(x0, z0, x1, z0);
                    if (!GreenInside(cx, cz + step) && CanopyInside(cx, cz + step))
                        RailEdge(x0, z1, x1, z1);
                    if (!GreenInside(cx - step, cz) && CanopyInside(cx - step, cz))
                        RailEdge(x0, z0, x0, z1);
                    if (!GreenInside(cx + step, cz) && CanopyInside(cx + step, cz))
                        RailEdge(x1, z0, x1, z1);
                }
            // 步道/自行車道（貼合拱面）
            HillPath(new Vector2(-272f, -42f), new Vector2(356f, -42f),
                7f, PavingWarm);
            HillPath(new Vector2(-272f, -34.5f), new Vector2(356f, -34.5f),
                3f, Colored("st_bikepath", new Color(0.50f, 0.24f, 0.19f)));
            HillPath(new Vector2(42f, -148f), new Vector2(42f, 108f),
                6f, PavingWarm);
            // v65 綠丘曲線散步道（照片：白色曲線步道蜿蜒綠坡）+
            // 植栽色帶（深淺灌木帶交錯，打破均勻綠薄餅）
            for (int seg = 0; seg < 16; seg++)
            {
                float x0 = -250f + seg * 38f, x1 = x0 + 38f;
                HillPath(new Vector2(x0, -96f + Mathf.Sin(seg * 0.9f) * 16f),
                    new Vector2(x1, -96f + Mathf.Sin((seg + 1) * 0.9f) * 16f),
                    3.2f, Paving);
                HillPath(new Vector2(x0, 22f + Mathf.Cos(seg * 0.8f) * 14f),
                    new Vector2(x1, 22f + Mathf.Cos((seg + 1) * 0.8f) * 14f),
                    3.2f, Paving);
            }
            for (float gx = -240f; gx <= 345f; gx += 24f)
            {
                Vector2 p1 = new Vector2(gx, -52f);
                Vector2 p2 = new Vector2(gx + 12f, -32f);
                if (GreenInside(p1.x, p1.y))
                    Tree(p1, GreenHeight(p1.x, p1.y), 0.95f, (int)gx);
                if (GreenInside(p2.x, p2.y))
                    Tree(p2, GreenHeight(p2.x, p2.y), 0.9f, (int)gx + 7);
            }
            int band = 0;
            for (float gx = -255f; gx <= 350f; gx += 13f)
                for (float gz = -200f; gz <= 105f; gz += 15f)
                {
                    band++;
                    float wob = Mathf.Sin(gx * 0.018f + gz * 0.011f);
                    if (wob < 0.25f) continue;
                    Vector2 p = new Vector2(gx + ((band * 17) % 7) - 3f,
                        gz + ((band * 23) % 7) - 3f);
                    if (!GreenInside(p.x, p.y)) continue;
                    if (Mathf.Abs(p.y + 96f - Mathf.Sin(p.x * 0.024f) * 16f) < 4f) continue;
                    Shrub(p, GreenHeight(p.x, p.y),
                        1.9f + (band % 3) * 0.6f, band);
                }
            // 草丘起伏+植栽（貼合高度場，避步道由 GreenInside 保證）
            // v59 步距依品質級放大（GreenHillPlantStepScaleFor；
            // High/Ultra 1.0 與 v58 相同）
            float plantScale = BuildingTemplateLibrary
                .GreenHillPlantStepScaleFor(
                    ContentRegistry.CurrentTier);
            int mound = 0;
            for (float gx = -260f; gx <= 350f; gx += 21f * plantScale)
                for (float gz = -210f; gz <= 110f;
                    gz += 20f * plantScale)
                {
                    Vector2 p = new Vector2(gx + ((mound * 37) % 15) - 7f,
                        gz + ((mound * 53) % 13) - 6f);
                    mound++;
                    if (!GreenInside(p.x, p.y)) continue;
                    float y = GreenHeight(p.x, p.y);
                    // v65 刪扁圓盤草丘（鳥瞰呈綠色圓點陣）；改不規則
                    // 灌木叢塊+地被色帶，色相隨位置變化
                    for (int k = 0; k < 4; k++)
                    {
                        float a = k * 1.7f + mound * 0.6f;
                        Vector2 q = p + new Vector2(Mathf.Cos(a),
                            Mathf.Sin(a)) * (k == 0 ? 0f : 2.6f + (k % 2) * 1.4f);
                        if (!GreenInside(q.x, q.y)) continue;
                        Shrub(q, GreenHeight(q.x, q.y),
                            2.4f + ((mound + k) % 3) * 0.8f, mound + k);
                    }
                }
            int treeIdx = 0;
            for (float gx = -255f; gx <= 345f; gx += 26f * plantScale)
                for (float gz = -205f; gz <= 105f;
                    gz += 25f * plantScale)
                {
                    Vector2 p = new Vector2(gx + ((treeIdx * 29) % 11) - 5f,
                        gz + ((treeIdx * 41) % 9) - 4f);
                    treeIdx++;
                    if (!GreenInside(p.x, p.y)) continue;
                    float y = GreenHeight(p.x, p.y);
                    if (treeIdx % 3 == 0) Tree(p, y, 0.8f, treeIdx);
                    else Shrub(p, y, 1.5f + (treeIdx % 3) * 0.45f, treeIdx);
                    if (treeIdx % 7 == 0) Bench(p + new Vector2(2.2f, 0f),
                        y, (treeIdx * 37) % 180);
                    if (treeIdx % 9 == 0) Lamp(p + new Vector2(-2f, 1.5f),
                        y, 3.6f);
                }
            // 東側觀景平台（貼拱面高度）+環欄杆
            Vector2 deck = new Vector2(298f, -42f);
            float deckY = CanopyHeight(deck.x, deck.y) + 0.62f;
            Paving.AddDisc(new Vector3(deck.x, 0f, deck.y), 15f, deckY, 28);
            PavingDark.AddRing(new Vector3(deck.x, 0f, deck.y),
                13.6f, 15f, deckY + 0.04f, 28);
            for (int i = 0; i < 20; i++)
            {
                float a0 = i * Mathf.PI * 2f / 20f;
                float a1 = (i + 1) * Mathf.PI * 2f / 20f;
                if (Mathf.Abs(Mathf.Sin(a0)) < 0.32f
                    && Mathf.Cos(a0) < 0f) continue; // 西側入口
                Vector3 pa = new Vector3(deck.x + Mathf.Cos(a0) * 14.6f,
                    deckY, deck.y + Mathf.Sin(a0) * 14.6f);
                Vector3 pb = new Vector3(deck.x + Mathf.Cos(a1) * 14.6f,
                    deckY, deck.y + Mathf.Sin(a1) * 14.6f);
                Railing(pa, pb, 1.1f, Steel);
            }
            Bench(new Vector2(290f, -50f), deckY, 90f);
            Bench(new Vector2(306f, -34f), deckY, -90f);
            Planter(new Vector2(298f, -54f), deckY, 0f, 3);

            // 天窗：綠丘外圈鋁板帶的圓形天窗（貼拱面）
            int sky = 0;
            for (float gx = -250f; gx <= 350f; gx += 46f)
                for (float gz = -205f; gz <= 105f; gz += 44f)
                {
                    Vector2 p = new Vector2(gx + ((sky * 31) % 15) - 7f,
                        gz + ((sky * 47) % 13) - 6f);
                    sky++;
                    if (!CanopyInside(p.x, p.y)) continue;
                    if (CanopyQ(p.x, p.y) < 0.88f) continue;
                    float y = CanopyHeight(p.x, p.y) + 0.07f;
                    float r = 5.0f + (sky % 3) * 1.4f;
                    White.AddRing(new Vector3(p.x, 0f, p.y), r, r + 0.9f, y, 20);
                    GlassLight.AddDisc(new Vector3(p.x, 0f, p.y), r, y + 0.03f, 20);
                    // 天窗十字框
                    Steel.AddBox(new Vector3(p.x, y + 0.06f, p.y),
                        new Vector3(r * 2f, 0.08f, 0.22f), 0f);
                    Steel.AddBox(new Vector3(p.x, y + 0.06f, p.y),
                        new Vector3(0.22f, 0.08f, r * 2f), 0f);
                }

            // 花托支柱（查證 79 支、最高 15m）：lathe 花托 profile，
            // 柱高貼合拱面下緣並夾 15m 上限（中央拱由桁架跨越）。
            int cols = 0;
            for (float gx = -262f; gx <= 348f; gx += 38f)
                for (float gz = -208f; gz <= 108f; gz += 35f)
                {
                    Vector2 p = new Vector2(gx + ((cols * 23) % 9) - 4f,
                        gz + ((cols * 37) % 9) - 4f);
                    if (!CanopyInside(p.x, p.y)) continue;
                    if (CanopyQ(p.x, p.y) > 0.94f) continue;
                    if (Mathf.Abs(p.x - 145f) < 13f
                        || Mathf.Abs(p.x + 40f) < 13f) continue; // 站東/站西路
                    if ((p - new Vector2(42f, -95f)).magnitude < 45f) continue;
                    if (Mathf.Abs(p.y + 138f) < 21f
                        && p.x > -75f && p.x < 160f) continue; // 南大廳
                    if (Mathf.Abs(p.y - 48f) < 21f
                        && p.x > -65f && p.x < 150f) continue; // 北大廳
                    // 鐵道二街（南 z~-74/北 z~3）/大連街/鐵道三街：
                    // 花柱不得落在車道（audit_station_front_clearance）
                    if (Mathf.Abs(p.y + 74f) < 9f && p.x > 140f) continue;
                    if (Mathf.Abs(p.x - 276f) < 8f && p.y > -80f) continue;
                    if (Mathf.Abs(p.y - 3f) < 10f && p.x > 145f) continue;
                    if (p.x < -35f && Mathf.Abs(p.y - 29f) < 9f) continue;
                    if (p.x < -35f && Mathf.Abs(p.y
                        - (-43f - 0.147f * (p.x + 112f))) < 9f) continue;
                    float top = Mathf.Min(15f, CanopyHeight(p.x, p.y) - 1.6f);
                    if (top < 7f) continue;
                    White.AddLathe(new Vector3(p.x, 0f, p.y),
                        new List<Vector2> {
                            new Vector2(0.95f, 0f), new Vector2(0.78f, 0.5f),
                            new Vector2(0.60f, top * 0.52f),
                            new Vector2(0.56f, top - 2.4f),
                            new Vector2(1.15f, top - 1.5f),
                            new Vector2(2.6f, top - 0.65f),
                            new Vector2(3.7f, top - 0.18f),
                            new Vector2(3.85f, top) }, 11);
                    // 柱基石座
                    Concrete.AddCylinder(new Vector3(p.x, 0f, p.y),
                        1.25f, 0.45f, 11);
                    cols++;
                }
            Debug.Log("[StationDistrict] flower columns=" + cols
                      + " (verified 79)");

            // 天棚下拱肋桁架：南北向拱肋（貼合拱面）+東西向次肋+斜撐
            for (float gx = -250f; gx <= 340f; gx += 49f)
            {
                var pts = new List<Vector3>();
                for (float gz = -225f; gz <= 125f; gz += 14f)
                {
                    if (!CanopyInside(gx, gz))
                    {
                        if (pts.Count > 1)
                            Steel.AddSweepTube(pts, 0.30f, 0.30f, 6);
                        pts = new List<Vector3>();
                        continue;
                    }
                    pts.Add(new Vector3(gx, CanopyHeight(gx, gz) - 1.85f, gz));
                }
                if (pts.Count > 1) Steel.AddSweepTube(pts, 0.30f, 0.30f, 6);
            }
            for (float gz = -196f; gz <= 98f; gz += 42f)
            {
                var pts = new List<Vector3>();
                for (float gx = -295f; gx <= 380f; gx += 16f)
                {
                    if (!CanopyInside(gx, gz))
                    {
                        if (pts.Count > 1)
                            Steel.AddSweepTube(pts, 0.22f, 0.22f, 6);
                        pts = new List<Vector3>();
                        continue;
                    }
                    pts.Add(new Vector3(gx, CanopyHeight(gx, gz) - 2.15f, gz));
                }
                if (pts.Count > 1) Steel.AddSweepTube(pts, 0.22f, 0.22f, 6);
            }
            // 燈籠形照明（廟埕意象）：吊桿貼拱面+lathe 燈籠+紅蓋
            int lantern = 0;
            for (float gx = -225f; gx <= 330f; gx += 42f)
                for (float gz = -190f; gz <= 90f; gz += 40f)
                {
                    Vector2 p = new Vector2(gx, gz);
                    lantern++;
                    if (!CanopyInside(p.x, p.y)) continue;
                    if ((p - new Vector2(42f, -95f)).magnitude < 42f) continue;
                    float ceil = CanopyHeight(p.x, p.y) - 1.6f;
                    DarkSteel.AddCylinder(new Vector3(p.x, ceil - 1.7f, p.y),
                        0.035f, 1.7f, 5);
                    LampGlow.AddLathe(new Vector3(p.x, ceil - 3.15f, p.y),
                        new List<Vector2> { new Vector2(0.18f, 0f),
                            new Vector2(0.78f, 0.28f), new Vector2(0.92f, 0.72f),
                            new Vector2(0.70f, 1.18f),
                            new Vector2(0.22f, 1.42f) }, 10);
                    Red.AddCylinder(new Vector3(p.x, ceil - 1.78f, p.y),
                        0.34f, 0.20f, 8);
                }
        }

        static void FasciaEdge(float x0, float z0, float x1, float z1)
        {
            Vector3 a = new Vector3(x0, CanopyHeight(x0, z0), z0);
            Vector3 b = new Vector3(x1, CanopyHeight(x1, z1), z1);
            Vector3 a2 = a - Vector3.up * 1.55f;
            Vector3 b2 = b - Vector3.up * 1.55f;
            // v65 fascia 改暖灰鋁板（舊版純白厚板如飛碟邊）+上下壓條
            CanopyUnder.AddQuad(a, b, b2, a2);
            Steel.AddSweepTube(new List<Vector3> { a, b }, 0.14f, 0.14f, 5);
            DarkSteel.AddSweepTube(new List<Vector3> { a2, b2 }, 0.10f, 0.10f, 5);
        }

        static void RailEdge(float x0, float z0, float x1, float z1)
        {
            Vector3 a = new Vector3(x0, GreenHeight(x0, z0), z0);
            Vector3 b = new Vector3(x1, GreenHeight(x1, z1), z1);
            Railing(a, b, 1.05f, Steel);
        }


        // ================= 大廳（分段量體）+ 兩棟 57.7m 大樓 + 下沉廣場 =================
        /// <summary>玻璃大廳（v36 重做：3 段量體+圓角、玻璃大格+實體框、
        /// 弧形 fascia 收邊、入口弧形雨棚）。faceDir 僅 ±z 使用。</summary>
        static void GlassHall(Vector2 center, float width, float depth,
            float height, Vector2 faceDir, string sign, Color signColor)
        {
            Vector2 d = faceDir.normalized;
            float yaw = YawOf(faceDir);
            TileMeshBuilder.Bucket glass = B("facade3_" +
                ColorUtility.ToHtmlStringRGB(new Color(0.50f, 0.60f, 0.66f)),
                new Color(0.50f, 0.60f, 0.66f), true, 0.15f);
            int segments = 3;
            float segW = (width - (segments - 1) * 2.4f) / segments;
            for (int sIdx = 0; sIdx < segments; sIdx++)
            {
                float segH = height * (sIdx == 1 ? 1.0f : 0.88f);
                Vector2 segC = center + new Vector2(
                    -width * 0.5f + segW * 0.5f + sIdx * (segW + 2.4f), 0f);
                List<Vector2> pts = MeshBuilder.RoundedRectPoints(
                    segW, depth, 5f, 4);
                var ring = new List<Vector2>();
                for (int i = 0; i < pts.Count; i++) ring.Add(segC + pts[i]);
                glass.Builder.AddExtrudedPolygon(ring, segH, Concrete, 0f);
                // 屋頂板（圓角薄板）+弧形 fascia 管
                White.AddRoundedBox(
                    new Vector3(segC.x, segH + 0.32f, segC.y),
                    new Vector3(segW + 2.6f, 0.64f, depth + 2.6f), 0.3f, 0f, 4);
                Vector2 front = segC + d * (depth * 0.5f + 0.55f);
                var fasciaPts = new List<Vector3>();
                for (int i = 0; i <= 8; i++)
                {
                    float t = i / 8f;
                    float x = segC.x - segW * 0.5f + segW * t;
                    float bulge = Mathf.Sin(t * Mathf.PI) * 1.1f;
                    fasciaPts.Add(new Vector3(x, segH - 0.25f,
                        front.y + d.y * bulge));
                }
                Steel.AddSweepTube(fasciaPts, 0.30f, 0.30f, 7);
                // 正面玻璃大格：豎框每 3.6m + 橫框每 2.75m（實體框）
                Vector2 face = segC + d * (depth * 0.5f + 0.10f);
                int mullions = Mathf.FloorToInt(segW / 3.6f);
                for (int i = 0; i <= mullions; i++)
                {
                    float x = segC.x - segW * 0.5f + segW * i / mullions;
                    White.AddBox(new Vector3(x, segH * 0.5f, face.y),
                        new Vector3(0.24f, segH * 0.94f, 0.24f), yaw);
                }
                for (float y = 2.75f; y < segH - 0.4f; y += 2.75f)
                    White.AddBox(new Vector3(segC.x, y, face.y),
                        new Vector3(segW * 0.98f, 0.20f, 0.22f), yaw);
                // 玻璃格明暗交錯（少數亮格）
                for (int i = 0; i < mullions; i += 3)
                {
                    float x = segC.x - segW * 0.5f
                              + segW * (i + 0.5f) / mullions;
                    GlassLight.AddBox(
                        new Vector3(x, segH * 0.62f, face.y + d.y * 0.05f),
                        new Vector3(segW / mullions - 0.4f, segH * 0.34f, 0.08f),
                        yaw);
                }
            }
            // 基座+入口（中央段）：弧形雨棚分段+門洞+台階+欄杆
            PavingDark.AddRoundedBox(new Vector3(center.x, 0.32f, center.y),
                new Vector3(width + 2f, 0.64f, depth + 2f), 0.3f, 0f, 3);
            Vector2 door = center + d * (depth * 0.5f + 0.22f);
            DarkSteel.AddBox(new Vector3(door.x, 2.7f, door.y),
                new Vector3(width * 0.30f, 5.4f, 0.22f), yaw);
            for (int i = -3; i <= 3; i++)
            {
                Vector2 p = door + new Vector2(i * width * 0.042f, 0f);
                Glass.AddBox(new Vector3(p.x, 2.9f, p.y + d.y * 0.08f),
                    new Vector3(width * 0.036f, 4.9f, 0.10f), yaw);
                Steel.AddCylinder(new Vector3(p.x + width * 0.021f, 0f,
                    p.y + d.y * 0.30f), 0.045f, 2.1f, 5);
            }
            // 弧形雨棚：7 段斜板沿弧
            for (int i = 0; i < 7; i++)
            {
                float t = (i - 3) / 3f;
                Vector2 p = center + new Vector2(t * width * 0.20f,
                    d.y * (depth * 0.5f + 3.4f - Mathf.Abs(t) * 1.1f));
                White.AddOrientedBox(new Vector3(p.x, 5.9f, p.y),
                    new Vector3(width * 0.075f, 0.22f, 6.4f),
                    Quaternion.Euler(d.y * -7f, t * -16f, 0f));
            }
            foreach (float f in new[] { -0.19f, -0.065f, 0.065f, 0.19f })
            {
                Vector2 p = center + new Vector2(width * f,
                    d.y * (depth * 0.5f + 6.2f));
                Steel.AddCylinder(new Vector3(p.x, 0f, p.y), 0.13f, 5.75f, 7);
            }
            for (int i = 0; i < 4; i++)
            {
                Vector2 st = center + d * (depth * 0.5f + 1.4f + i * 0.85f);
                Paving.AddBox(new Vector3(st.x, 0.48f - i * 0.13f, st.y),
                    new Vector3(width * 0.36f, 0.28f, 0.92f), yaw);
            }
            // 招牌帶貼附中央段立面（寬度約束）
            Vector2 signP = center + d * (depth * 0.5f + 0.42f);
            SignBoard(sign, new Vector3(signP.x, height - 1.7f, signP.y),
                faceDir, Mathf.Min(width * 0.42f, 40f), 2.7f,
                signColor, Color.white, 2.0f);
            Built.BuildingBounds.Add(new Bounds(
                new Vector3(center.x, height * 0.5f, center.y),
                new Vector3(width, height, depth)));
        }

        /// <summary>
        /// 兩棟 57.7m 大樓（查證：西南商業大樓灰白圓弧、東南旅館大樓
        /// 深灰，皆 57.7m，地面最醒目量體）：圓角佔地擠出+立面貼圖+
        /// 豎鰭+樓層帶+裙樓+入口雨棚+頂部小招牌。
        /// </summary>
        static void Tower57(Vector2 center, float width, float depth,
            int facadeVariant, Color color, string name, Color signColor)
        {
            const float towerH = 57.7f;
            TileMeshBuilder.Bucket walls = B("facade" + facadeVariant + "_"
                + ColorUtility.ToHtmlStringRGB(color), color, true, 0.2f);
            List<Vector2> pts = MeshBuilder.RoundedRectPoints(
                width, depth, 11f, 5);
            var ring = new List<Vector2>();
            for (int i = 0; i < pts.Count; i++) ring.Add(center + pts[i]);
            walls.Builder.AddExtrudedPolygon(ring, towerH, Concrete, 0f);
            // 樓層影帶（每 4 層一道圓角薄環）
            for (float y = 11.5f; y < towerH - 2f; y += 11.54f)
                White.AddRoundedBox(new Vector3(center.x, y, center.y),
                    new Vector3(width + 0.7f, 0.55f, depth + 0.7f),
                    0.27f, 0f, 5);
            // 豎鰭（南/北立面）
            foreach (float sz in new[] { -1f, 1f })
                for (float x = -width * 0.38f; x <= width * 0.38f; x += 7.2f)
                    White.AddBox(new Vector3(center.x + x, towerH * 0.52f,
                            center.y + sz * (depth * 0.5f + 0.22f)),
                        new Vector3(0.55f, towerH * 0.92f, 0.45f), 0f);
            // 冠部：圓角壓頂+女兒牆環管+機房量體
            White.AddRoundedBox(new Vector3(center.x, towerH + 0.4f, center.y),
                new Vector3(width + 1.6f, 0.8f, depth + 1.6f), 0.38f, 0f, 5);
            var crownPts = new List<Vector3>();
            List<Vector2> crown = MeshBuilder.RoundedRectPoints(
                width - 3f, depth - 3f, 9f, 5);
            for (int i = 0; i <= crown.Count; i++)
            {
                Vector2 p = crown[i % crown.Count];
                crownPts.Add(new Vector3(center.x + p.x, towerH + 1.7f,
                    center.y + p.y));
            }
            Steel.AddSweepTube(crownPts, 0.14f, 0.14f, 6);
            Concrete.AddRoundedBox(
                new Vector3(center.x - width * 0.16f, towerH + 2.2f, center.y),
                new Vector3(width * 0.34f, 3.2f, depth * 0.42f), 0.5f, 0f, 3);
            // 裙樓（2 層圓角）+南向入口
            Concrete.AddRoundedBox(new Vector3(center.x, 3.6f, center.y),
                new Vector3(width + 9f, 7.2f, depth + 8f), 1.2f, 0f, 4);
            Glass.AddBox(new Vector3(center.x, 3.1f,
                    center.y - depth * 0.5f - 4.15f),
                new Vector3(width * 0.62f, 5.6f, 0.18f), 0f);
            for (float x = -width * 0.30f; x <= width * 0.30f; x += 4.2f)
                White.AddBox(new Vector3(center.x + x, 3.1f,
                        center.y - depth * 0.5f - 4.30f),
                    new Vector3(0.22f, 5.8f, 0.22f), 0f);
            White.AddRoundedBox(new Vector3(center.x, 6.6f,
                    center.y - depth * 0.5f - 6.4f),
                new Vector3(width * 0.52f, 0.42f, 5.2f), 0.2f, 0f, 3);
            foreach (float f in new[] { -0.22f, 0f, 0.22f })
                Steel.AddCylinder(new Vector3(center.x + width * f, 0f,
                    center.y - depth * 0.5f - 8.6f), 0.14f, 6.4f, 7);
            // 頂部招牌（貼附南立面、縮小）+裙樓招牌
            SignBoard(name, new Vector3(center.x, towerH - 4.2f,
                    center.y - depth * 0.5f - 0.55f),
                new Vector2(0f, -1f), Mathf.Min(width * 0.55f, 30f), 3.0f,
                signColor, Color.white, 2.2f);
            SignBoard(name, new Vector3(center.x, 8.6f,
                    center.y - depth * 0.5f - 4.45f),
                new Vector2(0f, -1f), Mathf.Min(width * 0.45f, 24f), 2.2f,
                signColor, Color.white, 1.6f);
            Built.BuildingBounds.Add(new Bounds(
                new Vector3(center.x, towerH * 0.5f, center.y),
                new Vector3(width + 9f, towerH + 4f, depth + 8f)));
        }

        static void BuildHallsAndSunkenPlaza()
        {
            GlassHall(new Vector2(42f, -138f), 160f, 30f, 11.5f,
                new Vector2(0f, -1f), "高雄車站  臺鐵 TRA", BlueColor);
            GlassHall(new Vector2(42f, 48f), 132f, 32f, 11.5f,
                new Vector2(0f, 1f), "高雄車站  捷運 R11", RedColor);
            // 東西翼低裙樓（天棚翼下）
            GlassHall(new Vector2(-190f, 2f), 80f, 32f, 8.5f,
                new Vector2(0f, -1f), "站西商業空間",
                new Color(0.28f, 0.35f, 0.42f));
            GlassHall(new Vector2(200f, -42f), 80f, 46f, 8.5f,
                new Vector2(0f, -1f), "站東商業空間",
                new Color(0.28f, 0.35f, 0.42f));
            // 兩棟 57.7m 大樓（西南商業灰白圓弧/東南旅館深灰）
            Tower57(new Vector2(-105f, -193f), 62f, 36f, 5,
                new Color(0.62f, 0.62f, 0.60f), "商業大樓",
                new Color(0.24f, 0.32f, 0.42f));
            Tower57(new Vector2(190f, -208f), 62f, 36f, 3,
                new Color(0.30f, 0.32f, 0.36f), "旅館大樓",
                new Color(0.16f, 0.18f, 0.22f));
            // 站名 fascia 實體牌（南/北大廳屋簷，兩行、寬度約束）
            FasciaSign("高雄車站", "KAOHSIUNG STATION",
                new Vector3(42f, 13.6f, -154.6f), new Vector2(0f, -1f),
                46f, 5.2f);
            FasciaSign("高雄車站", "KAOHSIUNG STATION",
                new Vector3(42f, 13.6f, 65.6f), new Vector2(0f, 1f),
                46f, 5.2f);

            // 下沉式廣場（成圓）：直徑約 76m（估計 70-80）、下沉 5.5m
            // （估計 5-6）；同心階梯+擋土牆+玻璃欄杆+手扶梯+中央採光。
            Vector3 plaza = new Vector3(42f, 0f, -95f);
            Paving.AddRing(plaza, 38f, 45f, 0.22f, 48);
            PavingWarm.AddRing(plaza, 40.5f, 45f, 0.26f, 48);
            PavingDark.AddRing(plaza, 39.6f, 40.5f, 0.30f, 48);
            const int steps = 6;
            for (int i = 0; i < steps; i++)
            {
                float rOut = 38f - i * 3.3f;
                float y = 0.22f - i * 0.92f;
                (i % 2 == 0 ? Paving : PavingWarm).AddRing(
                    plaza, rOut - 3.3f, rOut, y, 48);
                // 階梯立面（擋土面）
                Concrete.AddFrustumCylinder(
                    new Vector3(plaza.x, y - 0.92f, plaza.z),
                    rOut - 3.3f, rOut - 3.3f, 0.92f, 48, false);
                // 階緣警示帶
                Colored("st_yellow", new Color(0.80f, 0.64f, 0.16f))
                    .AddRing(plaza, rOut - 3.55f, rOut - 3.3f, y + 0.02f, 48);
            }
            float bottomY = 0.22f - steps * 0.92f; // 約 -5.3
            PavingWarm.AddDisc(plaza, 18.4f, bottomY, 40);
            GlassLight.AddDisc(plaza, 8.5f, bottomY + 0.08f, 28);
            White.AddRing(plaza, 8.5f, 9.8f, bottomY + 0.12f, 28);
            Steel.AddBox(new Vector3(42f, bottomY + 0.16f, -95f),
                new Vector3(17f, 0.08f, 0.3f), 0f);
            Steel.AddBox(new Vector3(42f, bottomY + 0.16f, -95f),
                new Vector3(0.3f, 0.08f, 17f), 0f);
            // 中央標誌柱+燈（自廣場底升起）
            Steel.AddLathe(new Vector3(42f, bottomY, -95f),
                new List<Vector2> { new Vector2(0.55f, 0f),
                    new Vector2(0.34f, 1.2f), new Vector2(0.28f, 8.6f),
                    new Vector2(0.60f, 9.4f) }, 10);
            LampGlow.AddLathe(new Vector3(42f, bottomY + 9.4f, -95f),
                new List<Vector2> { new Vector2(0.25f, 0f),
                    new Vector2(1.35f, 0.55f), new Vector2(1.5f, 1.15f),
                    new Vector2(0.9f, 1.75f), new Vector2(0.25f, 2.0f) }, 12);
            // 玻璃欄杆環（外圈，留南北開口）+扶手管
            for (int i = 0; i < 48; i++)
            {
                float a = i * Mathf.PI * 2f / 48f;
                if (Mathf.Abs(Mathf.Sin(a)) > 0.94f) continue;
                Vector2 p = new Vector2(plaza.x + Mathf.Cos(a) * 39.4f,
                    plaza.z + Mathf.Sin(a) * 39.4f);
                GlassLight.AddBox(new Vector3(p.x, 0.85f, p.y),
                    new Vector3(4.9f, 1.05f, 0.08f),
                    -a * Mathf.Rad2Deg + 90f);
                Steel.AddBox(new Vector3(p.x, 1.44f, p.y),
                    new Vector3(4.9f, 0.09f, 0.16f),
                    -a * Mathf.Rad2Deg + 90f);
                Steel.AddCylinder(new Vector3(p.x, 0.22f, p.y),
                    0.05f, 1.25f, 5);
            }
            // 手扶梯（南北兩組）：斜帶+玻璃側板+扶手管+踏階紋
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 a = new Vector3(42f, 0.35f, -95f + s * 40f);
                Vector3 b = new Vector3(42f, bottomY + 0.25f, -95f + s * 15f);
                Steel.AddBeam(a, b, 2.8f);
                foreach (float sideOff in new[] { -1.55f, 1.55f })
                {
                    Vector3 a2 = a + new Vector3(sideOff, 0.75f, 0f);
                    Vector3 b2 = b + new Vector3(sideOff, 0.75f, 0f);
                    GlassLight.AddBeam(a2 - Vector3.up * 0.35f,
                        b2 - Vector3.up * 0.35f, 0.55f);
                    DarkSteel.AddSweepTube(
                        new List<Vector3> { a2, b2 }, 0.07f, 0.07f, 6);
                }
                for (int i = 1; i < 9; i++)
                {
                    Vector3 p = Vector3.Lerp(a, b, i / 9f);
                    DarkSteel.AddBox(p + Vector3.up * 0.28f,
                        new Vector3(2.5f, 0.10f, 0.55f), 0f);
                }
            }
            // 環形座椅/植栽/行人（不同階層）
            for (int i = 0; i < 14; i++)
            {
                float a = i * Mathf.PI * 2f / 14f + 0.22f;
                Vector2 p = new Vector2(plaza.x + Mathf.Cos(a) * 34f,
                    plaza.z + Mathf.Sin(a) * 34f);
                if (i % 2 == 0) Bench(p, -0.75f, -a * Mathf.Rad2Deg);
                else Planter(p, -0.75f, -a * Mathf.Rad2Deg + 90f, i);
                if (i % 3 == 0)
                    Person(p + new Vector2(1.8f, 0.9f), -0.75f, i, false);
            }
            Person(new Vector2(34f, -86f), bottomY + 0.05f, 2, false);
            Person(new Vector2(50f, -104f), bottomY + 0.05f, 5, false);
            Person(new Vector2(42f, -66f), 0.25f, 7, false);
            // 廣場入口 totem（實體柱牌，非浮字）
            DarkSteel.AddCylinder(new Vector3(58f, 0f, -134f), 0.09f, 3.4f, 7);
            SignBoard("下沉式廣場", new Vector3(58f, 2.9f, -134f),
                new Vector2(0f, -1f), 4.6f, 1.15f,
                new Color(0.12f, 0.28f, 0.40f), Color.white, 0.85f);
        }


        static readonly Color BlueColor = new Color(0.10f, 0.32f, 0.62f);
        static readonly Color RedColor = new Color(0.80f, 0.14f, 0.14f);

        // ================= 站前（南）廣場 =================
        static void MrtEntrance(Vector2 at, Vector2 faceDir)
        {
            float yaw = YawOf(faceDir);
            // 玻璃出入口亭+紅色捷運標誌柱
            Glass.AddBox(new Vector3(at.x, 1.9f, at.y),
                new Vector3(7f, 3.8f, 5f), yaw);
            White.AddBox(new Vector3(at.x, 4.05f, at.y),
                new Vector3(8.2f, 0.4f, 6.2f), yaw);
            Vector2 d = faceDir.normalized;
            Vector2 signP = at + d * 2.7f;
            SignBoard("R11 高雄車站", new Vector3(signP.x, 3.1f, signP.y),
                faceDir, 6.4f, 1.15f, RedColor, Color.white, 0.85f);
            DarkSteel.AddBox(new Vector3(signP.x, 1.35f, signP.y),
                new Vector3(3.6f, 2.7f, 0.18f), yaw);
            Person(at + d * 4.2f + new Vector2(1.2f, 0f), 0.15f,
                (int)(at.x + at.y) & 7, false);
        }

        static void BuildSouthPlaza()
        {
            // 站前廣場鋪面：多邊形南緣沿站西路斜切/建國路/站東路
            // 北側退讓（舊矩形壓入三條車道，見淨空稽核工具）
            Paving.AddExtrudedPolygon(new List<Vector2> {
                new Vector2(-28f, -202f), new Vector2(-20f, -210f),
                new Vector2(-4f, -220f), new Vector2(20f, -227f),
                new Vector2(52f, -228f), new Vector2(76f, -224f),
                new Vector2(92f, -217f), new Vector2(104f, -207f),
                new Vector2(112f, -196f), new Vector2(112f, -191f),
                new Vector2(-28f, -191f) }, 0.2f, Paving, 0f);
            // 鋪面格紋（深色伸縮縫帶，長度隨南緣退讓截短）
            for (float x = -22f; x <= 106f; x += 16f)
            {
                float zSouth = x < 0f ? -206f : x < 60f ? -226f
                    : x < 90f ? -220f : -205f;
                PavingDark.AddBox(new Vector3(x, 0.215f,
                    (zSouth - 194f) * 0.5f),
                    new Vector3(0.35f, 0.03f, -194f - zSouth), 0f);
            }
            foreach (float[] row in new[] {
                new[] { -227f, 21f, 98f }, new[] { -216f, 42f, 140f },
                new[] { -205f, 42f, 140f }, new[] { -194f, 42f, 140f } })
                PavingDark.AddBox(new Vector3(row[1], 0.215f, row[0]),
                    new Vector3(row[2], 0.03f, 0.35f), 0f);
            // 中軸步道（中山路軸線意象，暖色帶通往舊站）
            PavingWarm.AddBox(new Vector3(42f, 0.23f, -211f),
                new Vector3(13f, 0.05f, 34f), 0f);
            PavingDark.AddRing(new Vector3(42f, 0f, -216f), 12.5f, 13.4f, 0.27f, 36);

            // 紅鯉魚噴泉（查證：將於站前廣場重現；造型近似）
            Vector3 fountain = new Vector3(42f, 0f, -216f);
            PavingDark.AddFrustumCylinder(new Vector3(42f, 0.2f, -216f),
                8.6f, 8.0f, 0.85f, 28, false);
            Water.AddDisc(fountain, 8.0f, 0.92f, 28);
            Paving.AddRing(fountain, 8.0f, 8.8f, 1.08f, 28);
            // 鯉魚：紅色流線身（扁長 canopy 旋轉）+尾鰭+水柱
            MeshBuilder koi = Colored("st_koi", new Color(0.85f, 0.22f, 0.16f), true);
            // v65 鯉魚流線身：弧形掃掠收分（刪紅色方盒）
            koi.AddSweepTube(new List<Vector3> {
                new Vector3(40.4f, 1.35f, -219.6f),
                new Vector3(41.2f, 2.15f, -217.8f),
                new Vector3(42.3f, 2.95f, -215.6f),
                new Vector3(43.1f, 3.35f, -213.8f) }, 0.62f, 0.30f, 9);
            koi.AddOrientedBox(new Vector3(40.2f, 1.30f, -220.1f),
                new Vector3(2.3f, 0.16f, 1.5f),
                Quaternion.Euler(24f, 18f, 0f));
            foreach (float fx in new[] { 41.0f, 43.2f })
                koi.AddOrientedBox(new Vector3(fx, 2.35f, -216.6f),
                    new Vector3(1.15f, 0.14f, 0.8f),
                    Quaternion.Euler(0f, fx < 42f ? -35f : 35f, 18f));
            White.AddCanopy(new Vector3(43.2f, 3.15f, -213.6f), 0.55f, 0.5f, 8);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 2f / 8f;
                Vector3 from = new Vector3(42f + Mathf.Cos(a) * 5.6f, 1.0f,
                    -216f + Mathf.Sin(a) * 5.6f);
                Vector3 to = new Vector3(42f + Mathf.Cos(a) * 2.2f, 2.5f,
                    -216f + Mathf.Sin(a) * 2.2f);
                Water.AddBeam(from, to, 0.14f);
            }

            // 廣場樹陣/燈/椅/人/自行車
            int idx = 0;
            foreach (float x in new[] { 6f, 26f, 82f, 90f })
                foreach (float z in new[] { -223f, -216f, -200f })
                {
                    // 樹穴花台
                    PavingDark.AddBox(new Vector3(x, 0.42f, z),
                        new Vector3(3.4f, 0.65f, 3.4f), 0f);
                    Tree(new Vector2(x, z), 0.7f, 1.25f, idx++);
                }
            foreach (Vector2 lp in new[] { new Vector2(12f, -227f),
                new Vector2(36f, -227f), new Vector2(64f, -227f),
                new Vector2(88f, -222f), new Vector2(-8f, -196f),
                new Vector2(20f, -196f), new Vector2(64f, -196f),
                new Vector2(92f, -196f) })
                Lamp(lp, 0.2f, 5.2f);
            Bench(new Vector2(18f, -210f), 0.2f, 90f);
            Bench(new Vector2(66f, -210f), 0.2f, -90f);
            Bench(new Vector2(18f, -224f), 0.2f, 90f);
            Bench(new Vector2(66f, -224f), 0.2f, -90f);
            Person(new Vector2(30f, -208f), 0.2f, 1, false);
            Person(new Vector2(55f, -226f), 0.2f, 3, false);
            Person(new Vector2(42f, -202f), 0.2f, 4, false);
            Person(new Vector2(19.5f, -210f), 0.2f, 6, true);
            // v65 廣場生活感：旅客群組/行李箱/植栽列/資訊亭
            for (int i = 0; i < 16; i++)
            {
                float px = -14f + (i * 37 % 112);
                float pz = -226f + (i * 29 % 32);
                if (Mathf.Abs(px - 42f) < 11f && Mathf.Abs(pz + 216f) < 11f) continue;
                Person(new Vector2(px, pz), 0.2f, i, i % 5 == 0);
                if (i % 3 == 0)
                    Colored("st_luggage_" + (i % 4),
                        PeopleColors[i % PeopleColors.Length]).AddBox(
                        new Vector3(px + 0.55f, 0.55f, pz),
                        new Vector3(0.45f, 0.7f, 0.28f), i * 23f);
            }
            foreach (float x in new[] { -10f, 14f, 70f, 94f })
            {
                Planter(new Vector2(x, -208f), 0.2f, 90f, (int)x);
                Planter(new Vector2(x, -226f), 0.2f, 90f, (int)x + 3);
            }

            // 細節密度：車阻/植栽槽/導盲磚帶/人孔蓋/資訊牌（合併桶）
            foreach (Vector2 bp in new[] { new Vector2(16f, -227.5f),
                new Vector2(28.4f, -227.5f), new Vector2(40.8f, -227.5f),
                new Vector2(53.2f, -227.5f), new Vector2(66f, -225f),
                new Vector2(78f, -222f), new Vector2(90f, -218f) })
                Bollard(bp, 0.2f);
            for (float x = -20f; x <= 104f; x += 12.4f)
                if (((int)x & 1) == 0)
                    Planter(new Vector2(x + 6f, -196.5f), 0.2f, 0f, (int)x);
            Colored("st_tactile", new Color(0.78f, 0.58f, 0.14f)).AddBox(
                new Vector3(42f, 0.27f, -216f),
                new Vector3(0.55f, 0.04f, 34f), 0f);
            for (int i = 0; i < 8; i++)
                DarkSteel.AddDisc(new Vector3(-14f + i * 16f, 0f,
                    -206f - (i % 3) * 9f), 0.55f, 0.26f, 12);
            SignBoard("站前廣場  臺鐵・捷運・公車",
                new Vector3(-14f, 2.7f, -204f), new Vector2(0f, -1f),
                8.5f, 1.25f, new Color(0.12f, 0.28f, 0.40f),
                Color.white, 0.9f);
            DarkSteel.AddCylinder(new Vector3(-17.5f, 0f, -204f),
                0.08f, 3.3f, 6);
            DarkSteel.AddCylinder(new Vector3(-10.5f, 0f, -204f),
                0.08f, 3.3f, 6);
            MrtEntrance(new Vector2(-6f, -204f), new Vector2(0f, -1f));
            MrtEntrance(new Vector2(90f, -204f), new Vector2(0f, -1f));

            // YouBike 站（橘色車架近似）+計程車招呼站牌
            MeshBuilder youbike = Colored("st_youbike", new Color(0.95f, 0.55f, 0.10f));
            SignBoard("YouBike 高雄車站", new Vector3(24f, 2.6f, -226.5f),
                new Vector2(0f, -1f), 6.5f, 1.1f,
                new Color(0.95f, 0.55f, 0.10f), Color.white, 0.8f);
            for (int i = 0; i < 8; i++)
            {
                float x = 17f + i * 2.0f;
                DarkSteel.AddBox(new Vector3(x, 0.55f, -229.5f),
                    new Vector3(0.35f, 1.1f, 1.6f), 0f);
                youbike.AddBox(new Vector3(x, 0.78f, -229.5f),
                    new Vector3(0.16f, 0.5f, 1.5f), 0f);
                DarkSteel.AddCylinder(new Vector3(x, 0.05f, -230.15f), 0.34f, 0.08f, 10);
                DarkSteel.AddCylinder(new Vector3(x, 0.05f, -228.85f), 0.34f, 0.08f, 10);
            }
            VerticalSign("計程車招呼站", new Vector2(104f, -214f),
                new Vector2(0f, -1f), new Color(0.95f, 0.75f, 0.15f));
        }

        static void BuildNorthPlaza()
        {
            // 後站（北）廣場：博愛一路軸線、鋪面+樹陣+捷運入口
            Paving.AddBox(new Vector3(42f, 0.10f, 92f),
                new Vector3(120f, 0.2f, 44f), 0f);
            PavingWarm.AddBox(new Vector3(42f, 0.23f, 92f),
                new Vector3(12f, 0.05f, 44f), 0f);
            int idx = 0;
            foreach (float x in new[] { -6f, 14f, 70f, 90f })
                foreach (float z in new[] { 80f, 98f })
                {
                    PavingDark.AddBox(new Vector3(x, 0.42f, z),
                        new Vector3(3.2f, 0.65f, 3.2f), 0f);
                    Tree(new Vector2(x, z), 0.7f, 1.2f, idx++);
                }
            MrtEntrance(new Vector2(42f, 108f), new Vector2(0f, 1f));
            Lamp(new Vector2(10f, 110f), 0.2f, 5.2f);
            Lamp(new Vector2(74f, 110f), 0.2f, 5.2f);
            Bench(new Vector2(24f, 88f), 0.2f, 90f);
            Bench(new Vector2(60f, 88f), 0.2f, -90f);
            Person(new Vector2(38f, 96f), 0.2f, 0, false);
            Person(new Vector2(52f, 84f), 0.2f, 5, false);
            SignBoard("高雄車站 後站", new Vector3(42f, 4.6f, 116f),
                new Vector2(0f, 1f), 14f, 1.9f,
                new Color(0.12f, 0.18f, 0.28f), Color.white, 1.4f);
        }

        // ================= 公車站 =================
        /// <summary>候車亭：弧形頂（分段）+玻璃背板+長椅+資訊牌+站名柱。
        /// at 為亭中心，faceDir 朝路面，length 沿路向。</summary>
        static void BusShelter(Vector2 at, Vector2 faceDir, float length,
            string stopName, string routes, int peopleSeed)
        {
            float yaw = YawOf(faceDir);
            Vector2 d = faceDir.normalized;
            Vector2 side = new Vector2(d.y, -d.x);
            // 月台鋪面+黃色警示帶
            Paving.AddBox(new Vector3(at.x, 0.14f, at.y),
                new Vector3(length + 3f, 0.28f, 3.6f), yaw);
            Vector2 edge = at + d * 1.55f;
            Colored("st_yellow", new Color(0.92f, 0.75f, 0.20f)).AddBox(
                new Vector3(edge.x, 0.30f, edge.y),
                new Vector3(length + 3f, 0.04f, 0.45f), yaw);
            // 柱列
            int posts = Mathf.Max(3, Mathf.FloorToInt(length / 4.5f));
            for (int i = 0; i <= posts; i++)
            {
                Vector2 p = at + side * (-length * 0.5f + length * i / posts)
                    - d * 1.25f;
                Steel.AddCylinder(new Vector3(p.x, 0.28f, p.y), 0.09f, 2.9f, 7);
            }
            // 弧形頂：5 段斜板
            for (int i = 0; i < 5; i++)
            {
                float t = (i - 2) / 2f; // -1..1
                Vector2 p = at + d * (-t * 1.55f);
                float y = 3.55f - Mathf.Abs(t) * 0.42f;
                Quaternion rot = Quaternion.Euler(0f, yaw, 0f)
                    * Quaternion.Euler(t * 26f, 0f, 0f);
                Colored("st_shelter_roof", new Color(0.16f, 0.42f, 0.38f), true)
                    .AddOrientedBox(new Vector3(p.x, y, p.y),
                        new Vector3(length + 1.2f, 0.12f, 1.05f), rot);
            }
            // 玻璃背板+廣告燈箱（兩端）
            Vector2 back = at - d * 1.32f;
            GlassLight.AddBox(new Vector3(back.x, 1.65f, back.y),
                new Vector3(length * 0.72f, 2.2f, 0.08f), yaw);
            foreach (float s in new[] { -0.44f, 0.44f })
            {
                Vector2 p = back + side * (length * s);
                Colored("st_ad", new Color(0.95f, 0.80f, 0.35f)).AddBox(
                    new Vector3(p.x, 1.65f, p.y),
                    new Vector3(length * 0.13f, 2.2f, 0.14f), yaw);
            }
            // 長椅（木條）+垃圾桶
            Vector2 benchP = at - d * 0.75f;
            Wood.AddBox(new Vector3(benchP.x, 0.78f, benchP.y),
                new Vector3(length * 0.8f, 0.10f, 0.55f), yaw);
            Wood.AddBox(new Vector3(benchP.x - d.x * 0.28f, 1.15f,
                    benchP.y - d.y * 0.28f),
                new Vector3(length * 0.8f, 0.45f, 0.08f), yaw);
            Vector2 bin = at + side * (length * 0.55f) - d * 0.8f;
            Colored("st_bin", new Color(0.20f, 0.45f, 0.30f))
                .AddFrustumCylinder(new Vector3(bin.x, 0.28f, bin.y),
                    0.34f, 0.30f, 0.85f, 9);
            // 站名柱（雙面）+路線資訊牌
            Vector2 totem = at + side * (length * 0.5f + 1.6f) + d * 0.9f;
            DarkSteel.AddCylinder(new Vector3(totem.x, 0f, totem.y), 0.08f, 3.6f, 7);
            SignBoard(stopName, new Vector3(totem.x, 3.05f, totem.y),
                faceDir, 3.4f, 1.05f,
                new Color(0.10f, 0.45f, 0.30f), Color.white, 0.72f);
            SignBoard(stopName, new Vector3(totem.x, 3.05f, totem.y),
                -faceDir, 3.4f, 1.05f,
                new Color(0.10f, 0.45f, 0.30f), Color.white, 0.72f);
            Vector2 panel = at + side * (-length * 0.38f) - d * 1.15f;
            SignBoard(routes, new Vector3(panel.x, 1.85f, panel.y),
                faceDir, 2.6f, 1.7f, Color.white,
                new Color(0.10f, 0.20f, 0.35f), 0.52f);
            // 候車人
            Person(benchP + side * (length * 0.18f), 0.28f, peopleSeed, true);
            Person(at + side * (-length * 0.15f) + d * 0.5f, 0.28f,
                peopleSeed + 2, false);
            Person(at + side * (length * 0.32f) + d * 0.7f, 0.28f,
                peopleSeed + 5, false);
        }

        /// <summary>停靠公車/客運（簡化車體，位置近似、避開行車路徑中心）。</summary>
        static void ParkedBus(Vector2 at, float yawDeg, Color body,
            string display, Vector2 faceDir)
        {
            float yaw = yawDeg * Mathf.Deg2Rad;
            Vector2 fwd = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
            MeshBuilder bodyM = Colored("st_bus_" +
                ColorUtility.ToHtmlStringRGB(body), body, true);
            bodyM.AddBox(new Vector3(at.x, 1.75f, at.y),
                new Vector3(2.55f, 2.9f, 11f), yawDeg);
            White.AddBox(new Vector3(at.x, 3.32f, at.y),
                new Vector3(2.45f, 0.28f, 10.6f), yawDeg);
            // 車窗帶（兩側）+擋風玻璃
            Vector2 side = new Vector2(fwd.y, -fwd.x);
            foreach (float s in new[] { -1.29f, 1.29f })
            {
                Vector2 p = at + side * s;
                Glass.AddBox(new Vector3(p.x, 2.35f, p.y),
                    new Vector3(0.06f, 1.05f, 9.6f), yawDeg);
            }
            Vector2 front = at + fwd * 5.52f;
            Glass.AddBox(new Vector3(front.x, 2.3f, front.y),
                new Vector3(2.3f, 1.25f, 0.08f), yawDeg);
            // 車門（右側兩扇，深色）+輪胎+路線顯示
            foreach (float along in new[] { 3.6f, -1.2f })
            {
                Vector2 p = at + side * 1.30f + fwd * along;
                DarkSteel.AddBox(new Vector3(p.x, 1.45f, p.y),
                    new Vector3(0.07f, 2.3f, 1.25f), yawDeg);
            }
            foreach (float along in new[] { 3.7f, -3.7f })
                foreach (float s in new[] { -1.15f, 1.15f })
                {
                    Vector2 p = at + side * s + fwd * along;
                    DarkSteel.AddFrustumCylinder(
                        new Vector3(p.x, 0.05f, p.y), 0.52f, 0.52f, 0.95f, 12);
                }
            Vector2 disp = at + fwd * 5.62f;
            SignBoard(display, new Vector3(disp.x, 3.25f, disp.y),
                faceDir, 2.2f, 0.55f, new Color(0.08f, 0.08f, 0.10f),
                new Color(1.0f, 0.62f, 0.15f), 0.42f);
            Built.BuildingBounds.Add(new Bounds(
                new Vector3(at.x, 1.7f, at.y), new Vector3(3f, 3.4f, 11.5f)));
        }

        static void BuildBusStops()
        {
            // 高雄車站（中山路）：東側南行/西側北行（OSM 站點近似）
            BusShelter(new Vector2(47f, -322f), new Vector2(-1f, 0f), 20f,
                "高雄車站(中山路)", "83  53\n100  205", 1);
            BusShelter(new Vector2(-3f, -392f), new Vector2(1f, 0f), 20f,
                "高雄車站(中山路)", "83  53\n100  205", 3);
            // 高雄車站（建國路）：北側/南側
            BusShelter(new Vector2(-96f, -216f), new Vector2(0f, -1f), 22f,
                "高雄車站(建國路)", "28 60 72 82\n88 301 紅30", 2);
            BusShelter(new Vector2(-78f, -244f), new Vector2(0f, 1f), 22f,
                "高雄車站(建國路)", "28 60 72 82\n88 301 紅30", 4);
            // 站東路 / 九如路
            BusShelter(new Vector2(161f, -38f), new Vector2(-1f, 0f), 16f,
                "高雄車站(站東路)", "公車轉乘", 5);
            BusShelter(new Vector2(-34f, 166f), new Vector2(0f, -1f), 16f,
                "高雄車站(九如路)", "公車轉乘", 6);
            // 建國林森路口（電腦街東端）
            BusShelter(new Vector2(252f, -242f), new Vector2(0f, -1f), 16f,
                "建國林森路口", "60 88 301", 7);

            // 停靠車輛：建國路 83 路公車（西行靠站）、國光客運站內客運
            ParkedBus(new Vector2(-96f, -223.2f), -90f,
                new Color(0.15f, 0.55f, 0.45f), "83 高雄車站",
                new Vector2(-1f, 0f));
            ParkedBus(new Vector2(71f, -318f), 0f,
                new Color(0.85f, 0.85f, 0.88f), "國光客運",
                new Vector2(0f, 1f));
        }

        // ================= 周邊建築招牌 =================
        static void BuildingSign(string name, Vector3 center, Vector2 faceDir,
            float width, Color board)
        {
            // v36 重做：招牌縮小貼附立面（舊版過大浮空）
            float w = width * 0.68f;
            SignBoard(name, center, faceDir, w,
                Mathf.Max(1.3f, w * 0.17f), board, Color.white,
                Mathf.Max(0.9f, w * 0.11f));
        }

        static void BuildSurroundingSigns()
        {
            Vector2 south = new Vector2(0f, -1f);
            Vector2 north = new Vector2(0f, 1f);
            Vector2 west = new Vector2(-1f, 0f);
            Vector2 east = new Vector2(1f, 0f);
            // 建國二路南側（面北）：康橋/御宿/上陞（OSM 位置）
            BuildingSign("康橋商旅", new Vector3(81f, 13f, -254f), north, 15f,
                new Color(0.12f, 0.35f, 0.55f));
            VerticalSign("康橋商旅", new Vector2(67f, -252f), north,
                new Color(0.12f, 0.35f, 0.55f));
            BuildingSign("御宿商旅", new Vector3(121f, 11f, -255f), north, 13f,
                new Color(0.45f, 0.25f, 0.55f));
            BuildingSign("上陞商務大飯店", new Vector3(148f, 10f, -304f), west, 16f,
                new Color(0.65f, 0.35f, 0.15f));
            // 中山一路東側：國光客運/JOHO（面西）
            BuildingSign("國光客運高雄站", new Vector3(53f, 8.5f, -336f), west, 20f,
                new Color(0.10f, 0.45f, 0.30f));
            VerticalSign("國光客運", new Vector2(50f, -326f), west,
                new Color(0.10f, 0.45f, 0.30f));
            BuildingSign("JOHO HOTEL", new Vector3(51f, 30f, -409f), west, 15f,
                new Color(0.20f, 0.20f, 0.24f));
            VerticalSign("JOHO", new Vector2(49f, -402f), west,
                new Color(0.20f, 0.20f, 0.24f), 6f);
            // 中山一路西側：頭等艙/康橋中山八德/佳適/全聯（面東）
            BuildingSign("頭等艙高雄駅前館", new Vector3(-75f, 16f, -260f), east, 18f,
                new Color(0.15f, 0.40f, 0.70f));
            BuildingSign("康橋商旅", new Vector3(0f, 14f, -418f), east, 14f,
                new Color(0.12f, 0.35f, 0.55f));
            BuildingSign("佳適旅舍 站前館", new Vector3(-8f, 9f, -512f), east, 15f,
                new Color(0.75f, 0.45f, 0.15f));
            BuildingSign("全聯福利中心", new Vector3(-54f, 7f, -557f), east, 15f,
                new Color(0.15f, 0.55f, 0.30f));
            // 建國三路西側：國城資訊廣場/台灣港務/高雄客運建國站
            BuildingSign("國城資訊廣場", new Vector3(-113f, 34f, -176f), east, 20f,
                new Color(0.25f, 0.30f, 0.42f));
            VerticalSign("國城資訊廣場", new Vector2(-86f, -196f), east,
                new Color(0.25f, 0.30f, 0.42f));
            BuildingSign("台灣港務公司", new Vector3(-83f, 12f, -160f), east, 16f,
                new Color(0.10f, 0.38f, 0.55f));
            BuildingSign("高雄客運建國站", new Vector3(-171f, 6.5f, -240f), south, 16f,
                new Color(0.80f, 0.45f, 0.12f));
            // 長明派出所/中將電子（長明街）
            BuildingSign("長明派出所", new Vector3(169f, 7f, -159f), south, 12f,
                new Color(0.12f, 0.25f, 0.50f));
            BuildingSign("中將電子", new Vector3(355f, 8f, -189f), south, 14f,
                new Color(0.85f, 0.55f, 0.10f));

            // 建國二路電腦街（店名查證、沿街位置近似）：南側面北招牌列
            string[] shops = { "統聯客運", "和欣客運", "日本橋3C", "原價屋",
                "順發3C", "三井3C", "宇盛電玩", "子震科技", "建國電腦商場" };
            Color[] shopColors =
            {
                new Color(0.85f, 0.30f, 0.15f), new Color(0.15f, 0.55f, 0.35f),
                new Color(0.85f, 0.20f, 0.20f), new Color(0.15f, 0.40f, 0.80f),
                new Color(0.10f, 0.60f, 0.45f), new Color(0.90f, 0.60f, 0.10f),
                new Color(0.45f, 0.25f, 0.65f), new Color(0.20f, 0.55f, 0.75f),
                new Color(0.70f, 0.25f, 0.35f),
            };
            for (int i = 0; i < shops.Length; i++)
            {
                float x = 178f + i * 34f;
                // 店面：騎樓柱+玻璃店面+橫招牌+直燈箱（街屋近似，
                // 貼建國路南側建築線，深度淺避免與既有建築重疊讀感）
                DarkSteel.AddBox(new Vector3(x, 2.2f, -274.5f),
                    new Vector3(24f, 4.4f, 0.25f), 0f);
                Glass.AddBox(new Vector3(x, 2.1f, -274.2f),
                    new Vector3(22f, 3.6f, 0.15f), 0f);
                for (int k = -2; k <= 2; k++)
                    Cream.AddCylinder(new Vector3(x + k * 5.5f, 0f, -272.6f),
                        0.22f, 4.6f, 7);
                Cream.AddBox(new Vector3(x, 4.75f, -273.6f),
                    new Vector3(25f, 0.35f, 2.6f), 0f);
                SignBoard(shops[i], new Vector3(x, 6.3f, -273.4f), north,
                    17f, 2.5f, shopColors[i], Color.white, 1.85f);
                VerticalSign(shops[i], new Vector2(x - 13.5f, -271.8f), north,
                    shopColors[i]);
                Person(new Vector2(x + 4f, -269f), 0f, i, false);
            }

            // v65 建國三路速食一條街（查證 2025 自由時報：肯德基/
            // 吉野家/麥當勞/漢堡王/SUKIYA 卅多公尺五家，位置近似）
            string[] fast = { "肯德基", "吉野家", "麥當勞", "漢堡王", "SUKIYA" };
            Color[] fastC = { new Color(0.80f,0.12f,0.12f),
                new Color(0.90f,0.45f,0.10f), new Color(0.85f,0.15f,0.12f),
                new Color(0.55f,0.30f,0.15f), new Color(0.85f,0.55f,0.10f) };
            for (int i = 0; i < fast.Length; i++)
            {
                float x = -148f + i * 27f;
                Glass.AddBox(new Vector3(x, 2.0f, -274.2f),
                    new Vector3(20f, 3.4f, 0.15f), 0f);
                for (int k = -2; k <= 2; k++)
                    Cream.AddCylinder(new Vector3(x + k * 5f, 0f, -272.6f),
                        0.22f, 4.6f, 7);
                Cream.AddBox(new Vector3(x, 4.75f, -273.6f),
                    new Vector3(23f, 0.35f, 2.6f), 0f);
                SignBoard(fast[i], new Vector3(x, 6.2f, -273.4f), north,
                    15f, 2.4f, fastC[i], Color.white, 1.8f);
                VerticalSign(fast[i], new Vector2(x - 12f, -271.8f), north,
                    fastC[i]);
                Person(new Vector2(x + 3f, -269f), 0f, i + 2, false);
                Person(new Vector2(x - 4f, -270f), 0f, i + 5, false);
            }
            // v65 中山路八連棟老屋（查證：1955 蕭佛助、仿柯林斯柱式
            // 分割、獎盃/勳章飾，站前中山路東側位置近似）
            for (int i = 0; i < 8; i++)
            {
                float z = -292f - i * 11f;
                Cream.AddBox(new Vector3(52f, 5.2f, z),
                    new Vector3(0.5f, 10.4f, 10.4f), 0f);
                for (int k = 0; k < 3; k++)
                    White.AddCylinder(new Vector3(51.6f, 1.2f,
                        z - 3.6f + k * 3.6f), 0.30f, 8.6f, 8);
                White.AddBox(new Vector3(51.7f, 10.7f, z),
                    new Vector3(0.7f, 0.6f, 10.8f), 0f);
                Glass.AddBox(new Vector3(51.7f, 2.0f, z),
                    new Vector3(0.2f, 3.2f, 6.5f), 0f);
            }

            // 高雄站前保安宮（OSM -63,-282）：紅柱+燕尾脊屋頂近似
            Vector2 temple = new Vector2(-63f, -277f);
            TileMeshBuilder.Bucket templeWall = B("facade4_" +
                ColorUtility.ToHtmlStringRGB(new Color(0.80f, 0.72f, 0.60f)),
                new Color(0.80f, 0.72f, 0.60f), true, 0.15f);
            TileMeshBuilder.Bucket templeRoofB = B("st_temple_roof",
                new Color(0.72f, 0.35f, 0.18f), true, 0.2f);
            var tring = new List<Vector2>
            {
                temple + new Vector2(-11f, -8f), temple + new Vector2(11f, -8f),
                temple + new Vector2(11f, 8f), temple + new Vector2(-11f, 8f),
            };
            templeWall.Builder.AddExtrudedPolygon(tring, 6.5f,
                templeRoofB.Builder, 0f);
            templeRoofB.Builder.AddPyramidFrustum(
                new Vector3(temple.x, 0f, temple.y),
                new Vector2(26f, 20f), new Vector2(15f, 3f), 6.5f, 10.5f, 0f);
            // 燕尾脊兩端上翹
            foreach (float s in new[] { -1f, 1f })
                templeRoofB.Builder.AddOrientedBox(
                    new Vector3(temple.x + s * 8.6f, 11.0f, temple.y),
                    new Vector3(3.4f, 0.5f, 1.1f),
                    Quaternion.Euler(0f, 0f, s * 32f));
            for (int i = -2; i <= 2; i++)
                Red.AddCylinder(new Vector3(temple.x + i * 4.6f, 0f,
                    temple.y + 8.6f), 0.32f, 6.2f, 8);
            SignBoard("高雄站前保安宮", new Vector3(temple.x, 7.6f, temple.y + 9.2f),
                north, 11f, 1.7f, new Color(0.55f, 0.18f, 0.12f),
                new Color(1.0f, 0.85f, 0.45f), 1.25f);
            // 石獅（簡化）+香爐
            foreach (float s in new[] { -1f, 1f })
            {
                PavingDark.AddBox(new Vector3(temple.x + s * 6f, 0.55f,
                    temple.y + 11f), new Vector3(1.1f, 1.1f, 1.6f), 0f);
                PavingDark.AddCanopy(new Vector3(temple.x + s * 6f, 1.55f,
                    temple.y + 11f), 0.62f, 0.62f, 7);
            }
            Colored("st_censer", new Color(0.45f, 0.38f, 0.28f))
                .AddFrustumCylinder(new Vector3(temple.x, 0f, temple.y + 11f),
                    0.9f, 1.15f, 1.25f, 10);
        }

        // ================= 街道家具 =================
        static void TrafficGantry(Vector2 at, Vector2 faceDir, string roadSign)
        {
            float yaw = YawOf(faceDir);
            Vector2 d = faceDir.normalized;
            Vector2 side = new Vector2(d.y, -d.x);
            foreach (float s in new[] { -21.5f, 21.5f })
            {
                Vector2 p = at + side * s;
                DarkSteel.AddCylinder(new Vector3(p.x, 0f, p.y), 0.16f, 6.4f, 8);
            }
            DarkSteel.AddBox(new Vector3(at.x, 6.3f, at.y),
                new Vector3(44f, 0.35f, 0.35f), yaw);
            SignBoard(roadSign, new Vector3(at.x, 5.35f, at.y), faceDir,
                11f, 1.5f, new Color(0.10f, 0.42f, 0.30f), Color.white, 1.1f);
            // 號誌燈箱（紅黃綠）
            foreach (float s in new[] { -8f, 8f })
            {
                Vector2 p = at + side * s + d * 0.35f;
                DarkSteel.AddBox(new Vector3(p.x, 5.5f, p.y),
                    new Vector3(0.55f, 1.5f, 0.4f), yaw);
                Red.AddBox(new Vector3(p.x, 5.95f, p.y),
                    new Vector3(0.34f, 0.34f, 0.12f), yaw);
                Colored("st_yellow", new Color(0.92f, 0.75f, 0.20f))
                    .AddBox(new Vector3(p.x, 5.5f, p.y),
                        new Vector3(0.34f, 0.34f, 0.12f), yaw);
                GreenLight.AddBox(new Vector3(p.x, 5.05f, p.y),
                    new Vector3(0.34f, 0.34f, 0.12f), yaw);
            }
        }

        static void BuildStreetFurniture()
        {
            // 中山/建國路口號誌門架+路名牌
            TrafficGantry(new Vector2(31.5f, -252f), new Vector2(0f, -1f),
                "中山一路  建國路");
            TrafficGantry(new Vector2(31.5f, -262f), new Vector2(0f, 1f),
                "中山一路  建國路");
            // 中山一路中央分隔島椰子樹（南段）
            for (float z = -300f; z >= -470f; z -= 34f)
            {
                PavingDark.AddBox(new Vector3(27f, 0.3f, z),
                    new Vector3(2.6f, 0.6f, 7f), 0f);
                PalmTree(new Vector2(27f, z), 0.55f, 1.05f);
            }
            // 建國路行道樹（南側，電腦街前）+中山路側樹
            int idx = 0;
            for (float x = 150f; x <= 450f; x += 30f)
                Tree(new Vector2(x, -268.5f), 0f, 1.05f, idx++);
            for (float z = -280f; z >= -460f; z -= 36f)
            {
                Tree(new Vector2(48f, z), 0f, 1.05f, idx++);
                Tree(new Vector2(-6f, z - 18f), 0f, 1.05f, idx++);
            }
            // 路燈（中山/建國）
            for (float z = -270f; z >= -450f; z -= 45f)
            {
                Lamp(new Vector2(45f, z), 0f, 7f);
                Lamp(new Vector2(-2f, z - 22f), 0f, 7f);
            }
            for (float x = 120f; x <= 420f; x += 50f)
                Lamp(new Vector2(x, -266f), 0f, 7f);
            // 導引牌（轉乘資訊）
            SignBoard("臺鐵  捷運R11  公車轉乘", new Vector3(16f, 3.6f, -226f),
                new Vector2(0f, -1f), 12f, 1.7f,
                new Color(0.12f, 0.30f, 0.42f), Color.white, 1.2f);
            SignBoard("國道客運  建國路電腦街", new Vector3(116f, 3.6f, -233f),
                new Vector2(0f, -1f), 12f, 1.7f,
                new Color(0.12f, 0.30f, 0.42f), Color.white, 1.2f);
            // 站東路北上單行 / 站西路南下單行方向箭頭（查證單行方向；
            // 中山路不直穿站體，軸線止於站前廣場）
            MeshBuilder arrowM = Colored("st_arrow",
                new Color(0.82f, 0.82f, 0.78f));
            for (float z = -180f; z <= 90f; z += 45f)
            {
                // 站東 x=145 北上
                arrowM.AddBox(new Vector3(145f, 0.24f, z),
                    new Vector3(0.55f, 0.04f, 4.2f), 0f);
                arrowM.AddOrientedBox(new Vector3(143.9f, 0.24f, z + 2.6f),
                    new Vector3(0.55f, 0.04f, 2.6f),
                    Quaternion.Euler(0f, 38f, 0f));
                arrowM.AddOrientedBox(new Vector3(146.1f, 0.24f, z + 2.6f),
                    new Vector3(0.55f, 0.04f, 2.6f),
                    Quaternion.Euler(0f, -38f, 0f));
                // 站西 x=-40 南下
                arrowM.AddBox(new Vector3(-40f, 0.24f, z),
                    new Vector3(0.55f, 0.04f, 4.2f), 0f);
                arrowM.AddOrientedBox(new Vector3(-41.1f, 0.24f, z - 2.6f),
                    new Vector3(0.55f, 0.04f, 2.6f),
                    Quaternion.Euler(0f, -38f, 0f));
                arrowM.AddOrientedBox(new Vector3(-38.9f, 0.24f, z - 2.6f),
                    new Vector3(0.55f, 0.04f, 2.6f),
                    Quaternion.Euler(0f, 38f, 0f));
            }
            // 建國路機車停車列+垃圾桶（街道家具密度）
            for (int i = 0; i < 16; i++)
            {
                float x = 160f + i * 17f;
                DarkSteel.AddBox(new Vector3(x, 0.55f, -266.5f),
                    new Vector3(0.45f, 0.65f, 1.6f), 12f);
                Colored("st_scooter_" + (i % 4),
                    PeopleColors[i % PeopleColors.Length]).AddBox(
                    new Vector3(x, 0.95f, -266.5f),
                    new Vector3(0.5f, 0.35f, 1.1f), 12f);
                if (i % 4 == 0)
                    Colored("st_bin", new Color(0.18f, 0.40f, 0.27f))
                        .AddFrustumCylinder(new Vector3(x + 6f, 0f, -267f),
                            0.34f, 0.30f, 0.85f, 9);
            }
        }

        // ================= 帝冠式舊站（v36 重做） =================
        /// <summary>舊高雄車站（1941 帝冠式）：查證總高 17.5m、南中軸、
        /// 面寬約 36-40m/進深 15-18m（估計）、灰白牆 #D9D3C5、深灰瓦
        /// #4A4D48、唐破風。真拱窗（AddArchPanel）、時鐘垂直面南、
        /// 唐破風曲線掃掠、門廊柱加粗分節、洗石子紋理。</summary>
        public static void BuildOldStation(List<Vector2> ring, Vector2 c,
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket,
            TileMeshBuilder.BuiltTile built)
        {
            B = Wrap(getBucket);
            Built = built;
            float cx = 42f; // 南中軸（中山路軸線）
            float cz = c.y;
            float w = 38f, depth = 17f;
            float frontZ = cz - depth * 0.5f;
            float backZ = cz + depth * 0.5f;
            const float wallTop = 7.4f;
            const float roofTop = 13.6f;
            const float upperTop = 16.5f;
            // 總高 17.5 = upperTop + 頂飾 1.0

            // 基座平台+台階（南面）+欄杆
            Paving.AddBox(new Vector3(cx, 0.35f, cz),
                new Vector3(w + 8f, 0.7f, depth + 9f), 0f);
            for (int i = 0; i < 4; i++)
                Paving.AddBox(new Vector3(cx, 0.55f - i * 0.16f,
                        frontZ - 4.6f - i * 0.85f),
                    new Vector3(14f, 0.32f, 0.95f), 0f);
            Railing(new Vector3(cx - 7.4f, 0.7f, frontZ - 4.2f),
                new Vector3(cx - 7.4f, 0.15f, frontZ - 7.6f), 0.85f, Steel);
            Railing(new Vector3(cx + 7.4f, 0.7f, frontZ - 4.2f),
                new Vector3(cx + 7.4f, 0.15f, frontZ - 7.6f), 0.85f, Steel);

            // 主體：洗石子牆（tex4，#D9D3C5 降曝）擠出，屋頂面由瓦頂覆蓋
            var bodyRing = new List<Vector2>
            {
                new Vector2(cx - w * 0.5f, frontZ),
                new Vector2(cx + w * 0.5f, frontZ),
                new Vector2(cx + w * 0.5f, backZ),
                new Vector2(cx - w * 0.5f, backZ),
            };
            WashStone.AddExtrudedPolygon(bodyRing, wallTop - 0.7f,
                WashStone, 0.7f);
            // 白石簷口/腰線/基座帶（分節飾帶）
            Cream.AddBox(new Vector3(cx, wallTop + 0.18f, cz),
                new Vector3(w + 1.5f, 0.5f, depth + 1.5f), 0f);
            Cream.AddBox(new Vector3(cx, 4.35f, cz),
                new Vector3(w + 0.65f, 0.34f, depth + 0.65f), 0f);
            Cream.AddBox(new Vector3(cx, 1.05f, cz),
                new Vector3(w + 0.85f, 0.7f, depth + 0.85f), 0f);
            // 壁柱（南面 6、側面各 3）+柱頭/柱礎
            for (int i = 0; i < 6; i++)
            {
                float x = cx - w * 0.5f + w * i / 5f;
                Cream.AddBox(new Vector3(x, 4.05f, frontZ - 0.24f),
                    new Vector3(0.95f, 6.7f, 0.5f), 0f);
                Cream.AddBox(new Vector3(x, 7.15f, frontZ - 0.26f),
                    new Vector3(1.25f, 0.42f, 0.6f), 0f);
                Cream.AddBox(new Vector3(x, 1.0f, frontZ - 0.26f),
                    new Vector3(1.25f, 0.6f, 0.6f), 0f);
            }
            foreach (float sx in new[] { -1f, 1f })
                for (int i = 0; i < 3; i++)
                {
                    float z = cz - depth * 0.32f + i * depth * 0.32f;
                    Cream.AddBox(new Vector3(cx + sx * (w * 0.5f + 0.24f),
                            4.05f, z),
                        new Vector3(0.5f, 6.7f, 0.95f), 0f);
                }

            // 真拱窗：白石拱框面板+深玻璃拱面板+十字框+窗台
            void ArchWindow(Vector3 pos, float yawDeg, float ww, float hh)
            {
                Vector3 fwd = new Vector3(
                    Mathf.Sin(yawDeg * Mathf.Deg2Rad), 0f,
                    Mathf.Cos(yawDeg * Mathf.Deg2Rad));
                Cream.AddArchPanel(pos, ww + 0.55f, hh + 0.55f, 0.22f,
                    yawDeg, 11);
                Glass.AddArchPanel(pos + fwd * 0.10f, ww, hh, 0.16f,
                    yawDeg, 11);
                White.AddBox(pos + fwd * 0.20f,
                    new Vector3(0.14f, hh * 0.92f, 0.10f), yawDeg);
                White.AddBox(pos + fwd * 0.20f
                        + Vector3.up * (hh * 0.08f),
                    new Vector3(ww * 0.94f, 0.14f, 0.10f), yawDeg);
                Cream.AddBox(pos - Vector3.up * (hh * 0.5f + 0.32f)
                        + fwd * 0.12f,
                    new Vector3(ww + 0.85f, 0.26f, 0.55f), yawDeg);
                // 拱心石
                Cream.AddBox(pos + Vector3.up * (hh * 0.5f + 0.18f)
                        + fwd * 0.14f,
                    new Vector3(0.42f, 0.72f, 0.30f), yawDeg);
            }
            // 中央大門（拱門洞+雙扇玻璃門+門楣）
            DarkSteel.AddArchPanel(new Vector3(cx, 3.55f, frontZ - 0.18f),
                6.2f, 6.1f, 0.30f, 180f, 13);
            foreach (float sx in new[] { -1.45f, 1.45f })
            {
                Glass.AddBox(new Vector3(cx + sx, 3.1f, frontZ - 0.38f),
                    new Vector3(2.6f, 5.0f, 0.12f), 0f);
                Steel.AddCylinder(new Vector3(cx + sx * 0.35f, 1.9f,
                    frontZ - 0.52f), 0.045f, 1.15f, 6);
            }
            foreach (float sx in new[] { -1f, 1f })
            {
                ArchWindow(new Vector3(cx + sx * w * 0.30f, 4.15f,
                    frontZ - 0.16f), 180f, 2.7f, 4.9f);
                ArchWindow(new Vector3(cx + sx * w * 0.44f, 4.15f,
                    frontZ - 0.16f), 180f, 1.9f, 4.9f);
                for (int i = 0; i < 3; i++)
                {
                    float z = cz - depth * 0.32f + i * depth * 0.32f;
                    ArchWindow(new Vector3(cx + sx * (w * 0.5f + 0.16f),
                        4.15f, z), sx > 0 ? 90f : -90f, 2.3f, 4.5f);
                }
            }
            foreach (float sx in new[] { -0.32f, 0f, 0.32f })
                ArchWindow(new Vector3(cx + sx * w, 4.15f, backZ + 0.16f),
                    0f, 2.5f, 4.7f);

            // 車寄門廊：4 柱（lathe 分節加粗）+唐破風
            float porchZ = frontZ - 3.6f;
            foreach (float sx in new[] { -5.6f, -1.95f, 1.95f, 5.6f })
            {
                Cream.AddLathe(new Vector3(cx + sx, 0.7f, porchZ),
                    new List<Vector2> { new Vector2(0.62f, 0f),
                        new Vector2(0.62f, 0.45f), new Vector2(0.48f, 0.75f),
                        new Vector2(0.44f, 2.6f), new Vector2(0.50f, 2.85f),
                        new Vector2(0.44f, 4.9f), new Vector2(0.58f, 5.35f),
                        new Vector2(0.66f, 5.75f) }, 12);
                Cream.AddBox(new Vector3(cx + sx, 6.62f, porchZ),
                    new Vector3(1.35f, 0.42f, 1.35f), 0f);
            }
            RoofTile.AddBox(new Vector3(cx, 7.05f, porchZ + 1.5f),
                new Vector3(15.5f, 0.42f, 6.2f), 0f);
            // 唐破風山牆：拱形面板（瓦面）+曲線掃掠飾條（中央拱起
            // 兩側弧降的 karahafu 曲線）+白邊
            RoofTile.AddArchPanel(new Vector3(cx, 8.05f, porchZ - 1.35f),
                14.6f, 2.9f, 1.15f, 180f, 15);
            var karaPts = new List<Vector3>();
            var karaPts2 = new List<Vector3>();
            for (int i = 0; i <= 16; i++)
            {
                float t = i / 16f * 2f - 1f; // -1..1
                float x = cx + t * 7.6f;
                float y = 8.35f + (1f - t * t) * 1.55f
                          + Mathf.Pow(Mathf.Abs(t), 3f) * 0.55f; // 端部微翹
                karaPts.Add(new Vector3(x, y, porchZ - 2.05f));
                karaPts2.Add(new Vector3(x, y - 0.52f, porchZ - 2.02f));
            }
            RoofTile.AddSweepTube(karaPts, 0.34f, 0.34f, 8);
            Cream.AddSweepTube(karaPts2, 0.17f, 0.17f, 7);
            // 山牆面站名（貼附牆面）+時鐘（垂直面南，掃掠圓筒）
            Label("高雄車站", new Vector3(cx, 7.72f, porchZ - 2.02f),
                new Vector2(0f, -1f), 1.05f, new Color(0.92f, 0.88f, 0.78f));
            DarkSteel.AddSweepTube(new List<Vector3> {
                new Vector3(cx, 9.28f, porchZ - 1.95f),
                new Vector3(cx, 9.28f, porchZ - 2.22f) }, 0.88f, 0.88f, 20);
            White.AddSweepTube(new List<Vector3> {
                new Vector3(cx, 9.28f, porchZ - 2.20f),
                new Vector3(cx, 9.28f, porchZ - 2.30f) }, 0.74f, 0.74f, 20);
            DarkSteel.AddBox(new Vector3(cx, 9.58f, porchZ - 2.36f),
                new Vector3(0.09f, 0.60f, 0.06f), 0f);
            DarkSteel.AddOrientedBox(new Vector3(cx + 0.20f, 9.16f,
                    porchZ - 2.36f),
                new Vector3(0.52f, 0.09f, 0.06f),
                Quaternion.Euler(0f, 0f, -24f));
            DarkSteel.AddCanopy(new Vector3(cx, 9.28f, porchZ - 2.38f),
                0.11f, 0.11f, 8);

            // 大屋頂：真四坡（菱形瓦紋理）+上層攢尖+簷口翹角+頂飾
            RoofTile.AddHipRoof(new Vector3(cx, 0f, cz),
                new Vector2(w + 3.6f, depth + 3.6f), w * 0.46f,
                wallTop + 0.42f, roofTop, 0f, 0.30f);
            // 簷口白邊管（四邊）
            float ex = (w + 3.6f) * 0.5f, ez = (depth + 3.6f) * 0.5f;
            var eavePts = new List<Vector3> {
                new Vector3(cx - ex, wallTop + 0.42f, cz - ez),
                new Vector3(cx + ex, wallTop + 0.42f, cz - ez),
                new Vector3(cx + ex, wallTop + 0.42f, cz + ez),
                new Vector3(cx - ex, wallTop + 0.42f, cz + ez),
                new Vector3(cx - ex, wallTop + 0.42f, cz - ez) };
            Cream.AddSweepTube(eavePts, 0.17f, 0.17f, 6);
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    RoofTile.AddOrientedBox(
                        new Vector3(cx + sx * (ex + 0.35f),
                            wallTop + 0.85f, cz + sz * (ez + 0.35f)),
                        new Vector3(3.0f, 0.36f, 3.0f),
                        Quaternion.Euler(sz * -15f, 0f, sx * 15f));
            // 上層（攢尖意象）：小牆身+四坡收頂
            var upperRing = new List<Vector2> {
                new Vector2(cx - w * 0.26f, cz - depth * 0.30f),
                new Vector2(cx + w * 0.26f, cz - depth * 0.30f),
                new Vector2(cx + w * 0.26f, cz + depth * 0.30f),
                new Vector2(cx - w * 0.26f, cz + depth * 0.30f) };
            WashStone.AddExtrudedPolygon(upperRing, 1.5f, WashStone,
                roofTop - 0.6f);
            RoofTile.AddHipRoof(new Vector3(cx, 0f, cz),
                new Vector2(w * 0.58f, depth * 0.72f), 3.4f,
                roofTop + 0.85f, upperTop, 0f, 0.30f);
            Cream.AddLathe(new Vector3(cx, upperTop, cz),
                new List<Vector2> { new Vector2(0.52f, 0f),
                    new Vector2(0.30f, 0.38f), new Vector2(0.16f, 0.72f),
                    new Vector2(0.30f, 1.0f) }, 9); // 頂至 17.5m

            // 兩側低翼
            foreach (float sx in new[] { -1f, 1f })
            {
                Vector2 wing = new Vector2(cx + sx * (w * 0.5f + 7f), cz + 1f);
                var wingRing = new List<Vector2> {
                    wing + new Vector2(-6f, -8f), wing + new Vector2(6f, -8f),
                    wing + new Vector2(6f, 8f), wing + new Vector2(-6f, 8f) };
                WashStone.AddExtrudedPolygon(wingRing, 4.6f, WashStone, 0.7f);
                Cream.AddBox(new Vector3(wing.x, 5.45f, wing.y),
                    new Vector3(13.2f, 0.4f, 17.2f), 0f);
                RoofTile.AddHipRoof(new Vector3(wing.x, 0f, wing.y),
                    new Vector2(14.2f, 18.2f), 6f, 5.65f, 8.3f, 0f, 0.30f);
                ArchWindow(new Vector3(wing.x, 3.35f, wing.y - 8.16f),
                    180f, 2.3f, 3.6f);
                ArchWindow(new Vector3(wing.x + sx * 6.16f, 3.35f, wing.y),
                    sx > 0 ? 90f : -90f, 2.3f, 3.6f);
            }
            Person(new Vector2(cx - 4f, frontZ - 8f), 0.2f, 2, false);
            Person(new Vector2(cx + 5f, frontZ - 10f), 0.2f, 6, false);
            Planter(new Vector2(cx - 11f, frontZ - 5.5f), 0.2f, 0f, 5);
            Planter(new Vector2(cx + 11f, frontZ - 5.5f), 0.2f, 0f, 6);
            built.BuildingBounds.Add(new Bounds(
                new Vector3(cx, 8.75f, cz),
                new Vector3(w + 16f, 17.5f, depth + 10f)));
            LogTriangleBudget("old station");
            built.Landmarks++;
        }


        // ================= 高雄中學（雄中）精做 =================
        // 查證：1922 創校、高雄最久公立中學；三棟紅樓（1922-25 前兩棟、
        // 第三棟 1935 起造戰後增建二樓）清水紅磚英式砌法、維多利亞影響、
        // 南側外走廊遮陰、拱圈迴廊、第一棟為校門門面、正門庭園琉球松
        // （文化部/高雄市文化局/高雄畫刊）；地址建國三路50號；校園有
        // 操場（足球場）/PU跑道/游泳池/排球場/體育館/司令台/植物園
        // （校園安全地圖/OSM）。位置依 OSM：第一棟(-426,-167)、
        // 第二棟(-423,-132)、第三棟(-430,-91)、體育館(-266,-171)、
        // 游泳池(-198,-53)、排球場(-237,-87)、操場 pitch 東側。
        // 造型程序近似，非逐處測繪。
        static void EllipseDisc(Vector2 center, float rx, float rz,
            float y, MeshBuilder m, int seg = 40)
        {
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * Mathf.PI * 2f / seg;
                float a1 = (i + 1) * Mathf.PI * 2f / seg;
                Vector3 p0 = new Vector3(center.x + Mathf.Cos(a0) * rx, y,
                    center.y + Mathf.Sin(a0) * rz);
                Vector3 p1 = new Vector3(center.x + Mathf.Cos(a1) * rx, y,
                    center.y + Mathf.Sin(a1) * rz);
                Vector3 c0 = new Vector3(center.x, y, center.y);
                m.AddQuad(c0, p1, p0, c0);
            }
        }

        static void EllipseRing(Vector2 center, float rx0, float rz0,
            float rx1, float rz1, float y, MeshBuilder m, int seg = 44)
        {
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * Mathf.PI * 2f / seg;
                float a1 = (i + 1) * Mathf.PI * 2f / seg;
                Vector3 p0 = new Vector3(center.x + Mathf.Cos(a0) * rx0, y,
                    center.y + Mathf.Sin(a0) * rz0);
                Vector3 p1 = new Vector3(center.x + Mathf.Cos(a1) * rx0, y,
                    center.y + Mathf.Sin(a1) * rz0);
                Vector3 p2 = new Vector3(center.x + Mathf.Cos(a1) * rx1, y,
                    center.y + Mathf.Sin(a1) * rz1);
                Vector3 p3 = new Vector3(center.x + Mathf.Cos(a0) * rx1, y,
                    center.y + Mathf.Sin(a0) * rz1);
                m.AddQuad(p0, p3, p2, p1);
            }
        }

        public static void BuildHongLou(string name, List<Vector2> ring,
            Vector2 c,
            System.Func<string, Color, bool, float, TileMeshBuilder.Bucket> getBucket,
            TileMeshBuilder.BuiltTile built)
        {
            B = Wrap(getBucket);
            Built = built;
            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < ring.Count; i++)
            {
                minX = Mathf.Min(minX, ring[i].x); maxX = Mathf.Max(maxX, ring[i].x);
                minZ = Mathf.Min(minZ, ring[i].y); maxZ = Mathf.Max(maxZ, ring[i].y);
            }
            float w = maxX - minX, depth = maxZ - minZ;
            // 查證：東西向一字平行、南側單邊拱廊、兩層挑高（單層
            // 4.2-4.8m）、四坡深灰菱形石瓦頂、紅磚 #9E3B2C-#B05238；
            // 第三棟一樓紅磚二樓淺色。
            const float floorH = 4.5f;
            float baseY = 0.8f;
            float wallTop = baseY + floorH * 2f; // 9.8
            bool third = name == "第三棟";
            // 基座+主體（紅磚紋理桶）+白石飾帶（腰線/簷口/窗台帶）
            PavingDark.AddBox(new Vector3(c.x, 0.4f, c.y),
                new Vector3(w + 2f, 0.8f, depth + 2f), 0f);
            BrickTex.AddExtrudedPolygon(ring, wallTop - baseY,
                BrickTex, baseY);
            if (third)
            {
                // 二樓淺色粉刷面（南北/東西薄面板覆蓋上層）
                MeshBuilder plaster = Colored("khs_plaster",
                    new Color(0.72f, 0.68f, 0.60f), true);
                plaster.AddBox(new Vector3(c.x, baseY + floorH * 1.5f,
                        minZ - 0.09f),
                    new Vector3(w + 0.18f, floorH, 0.18f), 0f);
                plaster.AddBox(new Vector3(c.x, baseY + floorH * 1.5f,
                        maxZ + 0.09f),
                    new Vector3(w + 0.18f, floorH, 0.18f), 0f);
                foreach (float sx in new[] { -1f, 1f })
                    plaster.AddBox(new Vector3(
                            c.x + sx * (w * 0.5f + 0.09f),
                            baseY + floorH * 1.5f, c.y),
                        new Vector3(0.18f, floorH, depth + 0.18f), 0f);
            }
            Cream.AddBox(new Vector3(c.x, baseY + floorH, c.y),
                new Vector3(w + 0.8f, 0.42f, depth + 0.8f), 0f);
            Cream.AddBox(new Vector3(c.x, wallTop + 0.22f, c.y),
                new Vector3(w + 1.5f, 0.5f, depth + 1.5f), 0f);
            Cream.AddBox(new Vector3(c.x, baseY + 0.25f, c.y),
                new Vector3(w + 0.7f, 0.5f, depth + 0.7f), 0f);
            // 四角白石隅石（交錯塊）
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    for (int i = 0; i < 7; i++)
                        Cream.AddBox(new Vector3(
                                c.x + sx * (w * 0.5f + 0.10f),
                                baseY + 0.7f + i * 1.28f,
                                c.y + sz * (depth * 0.5f + 0.10f)),
                            new Vector3(i % 2 == 0 ? 1.15f : 0.85f, 0.62f,
                                i % 2 == 0 ? 0.85f : 1.15f), 0f);
            // 四坡頂（降高：簷口 10.25 -> 屋脊 13.3，菱形瓦紋理）
            RoofTile.AddHipRoof(new Vector3(c.x, 0f, c.y),
                new Vector2(w + 2.6f, depth + 2.6f), w * 0.72f,
                wallTop + 0.45f, wallTop + 3.5f, 0f, 0.32f);
            // 屋頂老虎窗（南坡 3 座）
            foreach (float f in new[] { -0.30f, 0f, 0.30f })
            {
                Vector3 dp = new Vector3(c.x + w * f, wallTop + 1.55f,
                    c.y - depth * 0.30f);
                BrickTex.AddBox(dp, new Vector3(2.2f, 1.9f, 1.6f), 0f);
                RoofTile.AddHipRoof(new Vector3(dp.x, 0f, dp.z),
                    new Vector2(2.9f, 2.3f), 1.2f,
                    wallTop + 2.5f, wallTop + 3.45f, 0f, 0.32f);
                Glass.AddBox(new Vector3(dp.x, wallTop + 1.6f, dp.z - 0.86f),
                    new Vector3(1.5f, 1.35f, 0.12f), 0f);
                Cream.AddBox(new Vector3(dp.x, wallTop + 1.6f, dp.z - 0.80f),
                    new Vector3(1.85f, 1.65f, 0.10f), 0f);
            }
            // 中央門廊（第一棟門面意象，三棟皆有中央入口）
            float southZ = minZ;
            BrickTex.AddBox(new Vector3(c.x, wallTop * 0.52f, southZ - 1.1f),
                new Vector3(13f, wallTop * 0.96f, 2.4f), 0f);
            RoofTile.AddHipRoof(new Vector3(c.x, 0f, southZ - 1.1f),
                new Vector2(15.2f, 4.8f), 8.5f,
                wallTop + 0.5f, wallTop + 2.6f, 0f, 0.32f);
            DarkSteel.AddArchPanel(new Vector3(c.x, 3.3f, southZ - 2.42f),
                4.8f, 5.8f, 0.26f, 180f, 12);
            Glass.AddBox(new Vector3(c.x, 3.2f, southZ - 2.62f),
                new Vector3(3.7f, 4.6f, 0.12f), 0f);
            White.AddBox(new Vector3(c.x, 3.2f, southZ - 2.70f),
                new Vector3(0.16f, 4.6f, 0.10f), 0f);
            for (int i = 0; i < 3; i++)
                Paving.AddBox(new Vector3(c.x, 0.55f - i * 0.18f,
                        southZ - 3.6f - i * 0.85f),
                    new Vector3(9f, 0.34f, 0.95f), 0f);
            // 入口小牌（貼附門廊，非浮空標籤）
            SignBoard(name, new Vector3(c.x, wallTop - 0.9f, southZ - 2.45f),
                new Vector2(0f, -1f), 5.2f, 1.05f,
                new Color(0.42f, 0.19f, 0.15f), Color.white, 0.8f);

            // 南側單邊拱廊：兩層真拱開口（拱面板框+深色洞口）+欄杆
            float corridorZ = southZ - 2.7f;
            int bays = Mathf.Max(10, Mathf.FloorToInt(w / 5.4f));
            float bayW = w / bays;
            PavingWarm.AddBox(new Vector3(c.x, 0.25f, corridorZ + 1.15f),
                new Vector3(w + 1f, 0.5f, 4.8f), 0f);
            Cream.AddBox(new Vector3(c.x, baseY + floorH - 0.18f,
                    corridorZ + 1.15f),
                new Vector3(w + 1f, 0.36f, 4.8f), 0f);
            RoofTile.AddBox(new Vector3(c.x, wallTop + 0.30f,
                    corridorZ + 1.15f),
                new Vector3(w + 1.7f, 0.34f, 5.4f), 0f);
            // 廊柱（磚柱+白石柱頭/柱礎）
            for (int i = 0; i <= bays; i++)
            {
                float x = minX + bayW * i;
                if (Mathf.Abs(x - c.x) < 7.2f) continue;
                BrickTex.AddBox(new Vector3(x, baseY + floorH * 0.5f,
                        corridorZ),
                    new Vector3(0.62f, floorH, 0.62f), 0f);
                BrickTex.AddBox(new Vector3(x,
                        baseY + floorH * 1.5f, corridorZ),
                    new Vector3(0.58f, floorH, 0.58f), 0f);
                Cream.AddBox(new Vector3(x, baseY + floorH - 0.28f,
                        corridorZ),
                    new Vector3(0.95f, 0.34f, 0.95f), 0f);
                Cream.AddBox(new Vector3(x, baseY + 0.28f, corridorZ),
                    new Vector3(0.95f, 0.56f, 0.95f), 0f);
                Cream.AddBox(new Vector3(x, wallTop - 0.25f, corridorZ),
                    new Vector3(0.92f, 0.34f, 0.92f), 0f);
            }
            // 真拱：每開間磚拱框面板（拱頂）+欄杆（下層透空、上層欄杆）
            for (int i = 0; i < bays; i++)
            {
                float x0 = minX + bayW * i, x1 = x0 + bayW;
                float xm = (x0 + x1) * 0.5f;
                if (Mathf.Abs(xm - c.x) < 7.2f) continue;
                foreach (float archY in new[] {
                    baseY + floorH - 0.95f, wallTop - 0.95f })
                {
                    // 拱帶：拱形面板只取上緣讀感（薄面板貼柱面）
                    BrickTex.AddArchPanel(
                        new Vector3(xm, archY, corridorZ),
                        bayW - 0.55f, 1.9f, 0.5f, 180f, 11);
                    // v38：拱內面改暖灰並退後 0.55m 讀出廊道深度，
                    // 不再是貼在柱面的深色實心板
                    Colored("khs_arch_shade", new Color(0.45f, 0.38f, 0.33f))
                        .AddArchPanel(
                        new Vector3(xm, archY - 0.12f, corridorZ + 0.55f),
                        bayW - 1.25f, 1.55f, 0.18f, 180f, 11);
                    // 拱心白石
                    Cream.AddBox(new Vector3(xm, archY + 0.88f,
                            corridorZ - 0.30f),
                        new Vector3(0.4f, 0.66f, 0.24f), 0f);
                }
                // 二樓欄杆：扶手管+密欄杆+下橫桿
                float railY = baseY + floorH + 0.05f;
                Railing(new Vector3(x0 + 0.35f, railY, corridorZ),
                    new Vector3(x1 - 0.35f, railY, corridorZ), 1.0f, Cream);
            }
            // 窗列（南北面）：白框+玻璃+十字框+白石窗台/楣
            for (int i = 0; i < bays; i++)
            {
                float x = minX + bayW * (i + 0.5f);
                foreach (float wy in new[] {
                    baseY + floorH * 0.52f, baseY + floorH * 1.52f })
                {
                    if (Mathf.Abs(x - c.x) >= 7.2f)
                        HongLouWindow(new Vector3(x, wy, southZ - 0.14f),
                            180f);
                    HongLouWindow(new Vector3(x, wy, maxZ + 0.14f), 0f);
                }
            }
            // 東西端牆窗
            foreach (float sx in new[] { -1f, 1f })
                foreach (float wy in new[] {
                    baseY + floorH * 0.52f, baseY + floorH * 1.52f })
                    HongLouWindow(new Vector3(c.x + sx * (w * 0.5f + 0.14f),
                        wy, c.y), sx > 0 ? 90f : -90f);
            built.BuildingBounds.Add(BuildingGenerator.FootprintBounds(
                ring, wallTop + 3.6f));
            built.Landmarks++;
            if (name == "第一棟") BuildCampusExtras();
            LogTriangleBudget("honglou " + name);
        }

        static void HongLouWindow(Vector3 pos, float yawDeg)
        {
            Vector3 fwd = new Vector3(Mathf.Sin(yawDeg * Mathf.Deg2Rad),
                0f, Mathf.Cos(yawDeg * Mathf.Deg2Rad));
            Cream.AddBox(pos, new Vector3(2.45f, 3.35f, 0.18f), yawDeg);
            Glass.AddBox(pos + fwd * 0.08f,
                new Vector3(2.05f, 2.95f, 0.14f), yawDeg);
            White.AddBox(pos + fwd * 0.17f,
                new Vector3(0.13f, 2.95f, 0.08f), yawDeg);
            White.AddBox(pos + fwd * 0.17f + Vector3.up * 0.45f,
                new Vector3(2.05f, 0.13f, 0.08f), yawDeg);
            White.AddBox(pos + fwd * 0.17f - Vector3.up * 0.75f,
                new Vector3(2.05f, 0.13f, 0.08f), yawDeg);
            Cream.AddBox(pos - Vector3.up * 1.82f + fwd * 0.10f,
                new Vector3(2.85f, 0.28f, 0.5f), yawDeg);
            Cream.AddBox(pos + Vector3.up * 1.82f + fwd * 0.10f,
                new Vector3(2.85f, 0.32f, 0.5f), yawDeg);
        }


        static void BuildCampusExtras()
        {
            // ---- 校門（建國三路南側門，軸線對第一棟 x=-426）----
            float gateX = -426f, gateZ = -216f;
            MeshBuilder brickPlain = BrickTex;
            foreach (float sx in new[] { -9f, 9f })
            {
                brickPlain.AddBox(new Vector3(gateX + sx, 2.6f, gateZ),
                    new Vector3(1.7f, 5.2f, 1.7f), 0f);
                Cream.AddBox(new Vector3(gateX + sx, 5.45f, gateZ),
                    new Vector3(2.3f, 0.5f, 2.3f), 0f);
                LampGlow.AddCanopy(new Vector3(gateX + sx, 6.15f, gateZ),
                    0.55f, 0.55f, 8);
            }
            // 校名牌（橫跨校門）
            SignBoard("高雄市立高雄高級中學",
                new Vector3(gateX, 5.1f, gateZ), new Vector2(0f, -1f),
                17f, 1.9f, new Color(0.45f, 0.20f, 0.16f),
                Color.white, 1.45f);
            // 鐵門（半開近似）+警衛室+車道
            foreach (float sx in new[] { -1f, 1f })
            {
                DarkSteel.AddBox(new Vector3(gateX + sx * 4.4f, 1.55f, gateZ + 0.8f),
                    new Vector3(8.4f, 0.14f, 0.1f), sx * 14f);
                DarkSteel.AddBox(new Vector3(gateX + sx * 4.4f, 0.55f, gateZ + 0.8f),
                    new Vector3(8.4f, 0.14f, 0.1f), sx * 14f);
                for (int i = 0; i < 9; i++)
                    DarkSteel.AddBox(new Vector3(
                            gateX + sx * (0.7f + i * 0.95f), 1.5f, gateZ + 0.8f),
                        new Vector3(0.09f, 2.6f, 0.09f), 0f);
            }
            Cream.AddBox(new Vector3(gateX + 14.5f, 1.7f, gateZ + 2f),
                new Vector3(5.5f, 3.4f, 4.5f), 0f);
            Glass.AddBox(new Vector3(gateX + 14.5f, 2.1f, gateZ - 0.35f),
                new Vector3(4.6f, 1.7f, 0.15f), 0f);
            RoofTile.AddPyramidFrustum(new Vector3(gateX + 14.5f, 0f, gateZ + 2f),
                    new Vector2(7f, 6f), new Vector2(3f, 2.5f), 3.4f, 5.0f, 0f);
            // 校園圍牆/鐵欄（建國三路側，留校門開口）
            for (float x = -505f; x <= -345f; x += 4f)
            {
                if (Mathf.Abs(x - gateX) < 12f) continue;
                brickPlain.AddBox(new Vector3(x, 0.55f, gateZ),
                    new Vector3(4.05f, 1.1f, 0.45f), 0f);
                DarkSteel.AddBox(new Vector3(x, 1.75f, gateZ),
                    new Vector3(0.09f, 1.3f, 0.09f), 0f);
            }
            DarkSteel.AddBox(new Vector3(-475f, 2.35f, gateZ),
                new Vector3(62f, 0.12f, 0.12f), 0f);
            DarkSteel.AddBox(new Vector3(-378f, 2.35f, gateZ),
                new Vector3(68f, 0.12f, 0.12f), 0f);
            // 入校車道+正門庭園琉球松（查證 6 棵）+旗桿
            Paving.AddBox(new Vector3(gateX, 0.12f, -196f),
                new Vector3(15f, 0.24f, 42f), 0f);
            Green.AddBox(new Vector3(gateX - 22f, 0.14f, -196f),
                new Vector3(28f, 0.28f, 42f), 0f);
            Green.AddBox(new Vector3(gateX + 22f, 0.14f, -196f),
                new Vector3(28f, 0.28f, 42f), 0f);
            // 前庭 6 棵琉球松中軸列植（3 對夾中軸，查證）
            int pine = 0;
            foreach (float sx in new[] { -16f, 16f })
                foreach (float z in new[] { -207f, -195f, -183f })
                {
                    PineTree(new Vector2(gateX + sx, z), 0.25f,
                        1.12f, pine);
                    // 松下植栽槽/石
                    PavingDark.AddDisc(new Vector3(gateX + sx, 0f, z),
                        2.3f, 0.30f, 14);
                    pine++;
                }
            foreach (float sx in new[] { -6f, 0f, 6f })
            {
                Steel.AddCylinder(new Vector3(gateX + sx, 0f, -182f),
                    0.07f, 11f, 6);
            }
            // 國旗（紅）+校旗（藍）簡化旗面
            Red.AddBox(new Vector3(gateX + 1.7f, 10.2f, -182f),
                new Vector3(3.4f, 1.7f, 0.06f), 0f);
            Blue.AddBox(new Vector3(gateX - 4.3f, 10.2f, -182f),
                new Vector3(3.4f, 1.7f, 0.06f), 0f);
            Person(new Vector2(gateX - 3f, -210f), 0.2f, 1, false);
            Person(new Vector2(gateX + 4f, -202f), 0.2f, 4, false);
            Person(new Vector2(gateX - 5f, -192f), 0.2f, 6, false);

            // ---- 操場：PU 跑道+足球場+司令台+照明 ----
            Vector2 track = new Vector2(-212f, -148f);
            MeshBuilder pu = Colored("khs_pu", new Color(0.62f, 0.28f, 0.22f));
            MeshBuilder puLine = Colored("khs_line", Color.white);
            // 操場東側 8 跑道（查證）：道寬 1.22m 共 8 道
            EllipseDisc(track, 37f, 66f, 0.16f, pu);
            for (int lane = 0; lane <= 8; lane++)
            {
                float rx = 37f - lane * 1.22f;
                float rz = 66f - lane * 1.22f;
                EllipseRing(track, rx - 0.14f, rz - 0.14f, rx, rz,
                    0.20f, puLine, 52);
            }
            EllipseDisc(track, 26.6f, 55.6f, 0.22f, Green);
            // 足球場白線（中線/中圈/禁區，近似）
            puLine.AddBox(new Vector3(track.x, 0.26f, track.y),
                new Vector3(44f, 0.04f, 0.35f), 0f);
            EllipseRing(track, 8.6f, 8.6f, 9.15f, 9.15f, 0.26f, puLine, 28);
            foreach (float sz in new[] { -38f, 38f })
            {
                puLine.AddBox(new Vector3(track.x, 0.26f, track.y + sz),
                    new Vector3(30f, 0.04f, 0.35f), 0f);
                puLine.AddBox(new Vector3(track.x - 15f, 0.26f, track.y + sz * 0.82f),
                    new Vector3(0.35f, 0.04f, 14f), 0f);
                puLine.AddBox(new Vector3(track.x + 15f, 0.26f, track.y + sz * 0.82f),
                    new Vector3(0.35f, 0.04f, 14f), 0f);
                // 球門
                float gz = track.y + sz * 1.18f;
                White.AddCylinder(new Vector3(track.x - 3.6f, 0.2f, gz),
                    0.09f, 2.44f, 6);
                White.AddCylinder(new Vector3(track.x + 3.6f, 0.2f, gz),
                    0.09f, 2.44f, 6);
                White.AddBox(new Vector3(track.x, 2.68f, gz),
                    new Vector3(7.4f, 0.16f, 0.16f), 0f);
            }
            // 司令台（西側）+升旗台+看台階梯（東側）
            Cream.AddBox(new Vector3(-262f, 1.6f, -148f),
                new Vector3(10f, 3.2f, 26f), 0f);
            RoofTile.AddBox(new Vector3(-262f, 5.6f, -148f),
                    new Vector3(12f, 0.4f, 29f), 0f);
            foreach (float sz in new[] { -12f, 12f })
                Steel.AddCylinder(new Vector3(-258f, 3.2f, -148f + sz),
                    0.14f, 2.4f, 7);
            SignBoard("司令台", new Vector3(-256.8f, 3.9f, -148f),
                new Vector2(1f, 0f), 10f, 1.5f,
                new Color(0.45f, 0.20f, 0.16f), Color.white, 1.1f);
            for (int i = 0; i < 5; i++)
                Paving.AddBox(new Vector3(-178f + i * 1.6f, 0.5f + i * 0.55f, -148f),
                    new Vector3(1.7f, 1.0f + i * 1.1f, 70f), 0f);
            foreach (float sz in new[] { -205f, -91f })
                foreach (float sx in new[] { -252f, -188f })
                {
                    DarkSteel.AddCylinder(new Vector3(sx, 0f, sz), 0.16f, 14f, 7);
                    LampGlow.AddBox(new Vector3(sx, 14.3f, sz),
                        new Vector3(2.6f, 0.9f, 0.5f), 0f);
                }
            // 跑道上學生
            Person(new Vector2(-220f, -86f), 0.2f, 2, false);
            Person(new Vector2(-232f, -120f), 0.2f, 5, false);
            Person(new Vector2(-208f, -175f), 0.2f, 7, false);

            // ---- 游泳池（OSM -198,-53）----
            Vector2 pool = new Vector2(-196f, -58f);
            Paving.AddBox(new Vector3(pool.x, 0.18f, pool.y),
                new Vector3(34f, 0.36f, 50f), 0f);
            Water.AddBox(new Vector3(pool.x, 0.42f, pool.y),
                new Vector3(25f, 0.25f, 42f), 0f);
            for (int i = 0; i < 8; i++)
            {
                float x = pool.x - 10.5f + i * 3f;
                Colored("khs_lane", new Color(0.15f, 0.25f, 0.55f))
                    .AddBox(new Vector3(x, 0.58f, pool.y),
                        new Vector3(0.35f, 0.06f, 41f), 0f);
                Cream.AddBox(new Vector3(x, 0.85f, pool.y - 22.5f),
                    new Vector3(1.1f, 1.0f, 1.4f), 0f);
            }
            SignBoard("游泳池", new Vector3(pool.x, 3.2f, pool.y - 26f),
                new Vector2(0f, -1f), 8f, 1.5f,
                new Color(0.10f, 0.40f, 0.65f), Color.white, 1.1f);

            // ---- 排球場/籃球場（OSM pitch 近似）----
            Vector2 volley = new Vector2(-235f, -90f);
            Colored("khs_court", new Color(0.55f, 0.62f, 0.60f))
                .AddBox(new Vector3(volley.x, 0.16f, volley.y),
                    new Vector3(20f, 0.32f, 28f), 0f);
            puLine.AddBox(new Vector3(volley.x, 0.36f, volley.y),
                new Vector3(18f, 0.04f, 0.3f), 0f);
            DarkSteel.AddCylinder(new Vector3(volley.x - 9.5f, 0f, volley.y),
                0.08f, 2.6f, 6);
            DarkSteel.AddCylinder(new Vector3(volley.x + 9.5f, 0f, volley.y),
                0.08f, 2.6f, 6);
            GlassLight.AddBox(new Vector3(volley.x, 1.95f, volley.y),
                new Vector3(19f, 1.0f, 0.06f), 0f);

            // ---- 植物園（第一/二棟間）+校園樹列+雄獅台 ----
            int idx = 0;
            for (float x = -452f; x <= -392f; x += 12f)
                for (float z = -160f; z <= -140f; z += 10f)
                {
                    Vector2 p = new Vector2(x + (idx % 3) * 2f, z);
                    idx++;
                    if (idx % 2 == 0) Tree(p, 0f, 1.15f, idx);
                    else Shrub(p, 0f, 1.7f, idx);
                }
            PavingWarm.AddRibbon(new List<Vector2>
                { new Vector2(-460f, -150f), new Vector2(-385f, -150f) },
                4f, 0.18f);
            for (float z = -180f; z <= -30f; z += 25f)
            {
                Tree(new Vector2(-372f, z), 0f, 1.1f, idx++);
                Tree(new Vector2(-478f, z - 12f), 0f, 1.1f, idx++);
            }
            SignBoard("雄獅台", new Vector3(-276f, 4.5f, -33f),
                new Vector2(0f, 1f), 9f, 1.6f,
                new Color(0.45f, 0.20f, 0.16f), Color.white, 1.2f);
            SignBoard("體育館", new Vector3(-258f, 7f, -213f),
                new Vector2(0f, -1f), 11f, 1.9f,
                new Color(0.20f, 0.35f, 0.50f), Color.white, 1.4f);
            // 自行車棚（校門東側，學生車列近似）
            Colored("st_shelter_roof", new Color(0.16f, 0.42f, 0.38f), true)
                .AddBox(new Vector3(-392f, 3.1f, -208f),
                    new Vector3(34f, 0.18f, 7f), 0f);
            for (int i = 0; i < 14; i++)
            {
                float x = -407f + i * 2.3f;
                DarkSteel.AddBox(new Vector3(x, 0.75f, -208f),
                    new Vector3(0.14f, 0.7f, 1.7f), 0f);
                if (i % 4 == 0)
                    Steel.AddCylinder(new Vector3(x, 0f, -205.2f), 0.08f, 3.1f, 6);
            }
        }

    }
}
