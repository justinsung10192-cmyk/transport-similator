using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// 共用材質庫：所有程序生成幾何只用少量共用材質（依顏色快取），
    /// 分塊釋放時只需銷毀 mesh，不銷毀材質（避免材質洩漏與重建成本）。
    /// 管線：Editor 設定腳本會建立 URP 資產；若尚未設定（currentRenderPipeline==null），
    /// 自動改用內建管線 Standard，確保雛形在任何狀態都能跑、不會整片洋紅。
    /// 注意：URP Lit 不吃 vertex color，故採「依顏色分桶合併 mesh」而非 vertex color。
    /// </summary>
    public static class SimMaterials
    {
        static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();
        static Shader litShader;
        static Shader unlitShader;
        static bool resolved;

        static void Resolve()
        {
            if (resolved) return;
            resolved = true;
            bool urp = GraphicsSettings.currentRenderPipeline != null;
            // Resources 材質資產引用 shader，確保不被 stripEngineCode 剝離
            // （Shader.Find 找不到未被任何資產引用的 shader，曾造成 lit=null 例外中斷 Awake）。
            if (urp)
            {
                Material litMat = Resources.Load<Material>("SimLit");
                Material unlitMat = Resources.Load<Material>("SimUnlit");
                if (litMat != null) litShader = litMat.shader;
                if (unlitMat != null) unlitShader = unlitMat.shader;
            }
            if (urp && litShader == null)
                litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (urp && unlitShader == null)
                unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!urp)
            {
                Material stdMat = Resources.Load<Material>("SimStandard");
                Material ucMat = Resources.Load<Material>("SimUnlitColor");
                if (stdMat != null) litShader = stdMat.shader;
                if (ucMat != null) unlitShader = ucMat.shader;
            }
            if (litShader == null) litShader = Shader.Find("Standard");
            if (unlitShader == null) unlitShader = Shader.Find("Unlit/Color");
            if (litShader == null) litShader = unlitShader;
            if (unlitShader == null) unlitShader = litShader;
            if (litShader == null)
            {
                // 最後防線：絕不讓 new Material(null) 例外中斷啟動
                litShader = Shader.Find("Hidden/InternalErrorShader");
                unlitShader = litShader;
                Debug.LogError("[Materials] 所有 shader 都找不到，退回 error shader");
            }
            Debug.Log("[Materials] urp=" + urp + " lit=" + (litShader != null ? litShader.name : "null"));
        }

        public static Material Get(Color color, bool unlit = false, float smoothness = 0.15f)
        {
            Resolve();
            string key = (unlit ? "u" : "l") + ColorUtility.ToHtmlStringRGBA(color)
                         + "_" + smoothness.ToString("0.00");
            Material m;
            if (Cache.TryGetValue(key, out m) && m != null) return m;
            m = new Material(unlit ? unlitShader : litShader);
            m.name = "Sim_" + key;
            // URP Lit/Unlit 用 _BaseColor，內建 Standard/Unlit 用 _Color；兩者都設，缺的會被忽略。
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (!unlit && m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (!unlit && m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            m.enableInstancing = true;
            Cache[key] = m;
            return m;
        }


        static Texture2D facadeTex;

        /// <summary>台灣建築立面貼圖（程序生成）：一格 = 一開間 x 一層樓。
        /// 窗框/深色玻璃/冷氣室外機/陽台欄杆/樓板陰影，repeat 平鋪。</summary>
        static Texture2D FacadeTexture()
        {
            if (facadeTex != null) return facadeTex;
            const int W = 256, H = 256;
            var px = new Color32[W * H];
            var wall = new Color32(238, 234, 226, 255);
            var slab = new Color32(196, 190, 178, 255);
            var frame = new Color32(120, 118, 112, 255);
            var glass = new Color32(52, 66, 78, 255);
            var glassHi = new Color32(96, 118, 132, 255);
            var ac = new Color32(210, 210, 205, 255);
            var acDark = new Color32(150, 150, 145, 255);
            var rail = new Color32(105, 105, 100, 255);
            for (int i = 0; i < px.Length; i++) px[i] = wall;
            void Rect(int x0, int y0, int x1, int y1, Color32 c)
            {
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                        px[y * W + x] = c;
            }
            Rect(0, 0, W, 14, slab);                 // 樓板帶
            Rect(0, 14, W, 20, frame);               // 陽台欄杆下緣
            for (int x = 8; x < W; x += 16) Rect(x, 20, x + 3, 62, rail); // 欄杆直條
            Rect(0, 62, W, 68, rail);                // 欄杆上緣
            Rect(38, 78, 218, 228, frame);           // 窗框
            Rect(46, 86, 210, 220, glass);           // 玻璃
            Rect(46, 170, 210, 220, glassHi);        // 玻璃反光上半
            Rect(124, 86, 132, 220, frame);          // 中柱
            Rect(46, 148, 210, 154, frame);          // 橫檔
            Rect(196, 26, 244, 66, ac);              // 冷氣室外機
            Rect(200, 30, 240, 62, acDark);
            for (int y = 34; y < 60; y += 6) Rect(200, y, 240, y + 2, ac);
            Rect(0, 240, W, 256, slab);              // 上層樓板陰影
            facadeTex = new Texture2D(W, H, TextureFormat.RGBA32, true)
            {
                name = "FacadeTile",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4
            };
            facadeTex.SetPixels32(px);
            facadeTex.Apply(true, true);
            return facadeTex;
        }

        /// <summary>建築牆面材質：牆色乘立面貼圖。</summary>
        public static Material GetFacade(Color color)
        {
            Resolve();
            string key = "facade_" + ColorUtility.ToHtmlStringRGBA(color);
            Material m;
            if (Cache.TryGetValue(key, out m) && m != null) return m;
            m = new Material(litShader);
            m.name = "Sim_" + key;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", FacadeTexture());
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", FacadeTexture());
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.12f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            m.enableInstancing = true;
            Cache[key] = m;
            return m;
        }

        /// <summary>中文字型：TMP 預設字型無 CJK 字形，改用系統動態字型（Android 內建 Noto Sans CJK）。</summary>
        static Font uiFont;
        public static Font UiFont
        {
            get
            {
                if (uiFont == null)
                {
                    uiFont = Font.CreateDynamicFontFromOSFont(
                        new[] { "Noto Sans CJK TC", "Noto Sans TC", "Microsoft JhengHei",
                                "PingFang TC", "sans-serif" }, 32);
                    if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                }
                return uiFont;
            }
        }
    }

    /// <summary>全域配色（台灣市區近似色，精細化階段再依查證調整）。</summary>
    public static class SimPalette
    {
        // v10 去過曝：舊配色在日光+環境光下整片洗成米白（v9 截圖證據），
        // 地面/路面/人行道拉開明度階，市區地面改灰綠混凝土色。
        public static readonly Color Ground = new Color(0.20f, 0.24f, 0.19f);
        public static readonly Color RoadMajor = new Color(0.15f, 0.15f, 0.17f);
        public static readonly Color RoadMinor = new Color(0.22f, 0.22f, 0.24f);
        public static readonly Color RoadPath = new Color(0.36f, 0.34f, 0.31f);
        public static readonly Color RoadMarking = new Color(0.95f, 0.93f, 0.85f);
        public static readonly Color Sidewalk = new Color(0.38f, 0.37f, 0.35f);
        public static readonly Color Curb = new Color(0.30f, 0.29f, 0.28f);
        public static readonly Color CenterYellow = new Color(0.92f, 0.72f, 0.16f);
        public static readonly Color CurbRed = new Color(0.78f, 0.16f, 0.14f);
        public static readonly Color Green = new Color(0.14f, 0.32f, 0.13f);
        public static readonly Color GreenDark = new Color(0.09f, 0.24f, 0.11f);
        public static readonly Color Water = new Color(0.20f, 0.45f, 0.65f);
        public static readonly Color LandResidential = new Color(0.32f, 0.30f, 0.25f);
        public static readonly Color LandCommercial = new Color(0.34f, 0.28f, 0.24f);
        public static readonly Color LandIndustrial = new Color(0.30f, 0.30f, 0.32f);
        public static readonly Color LandFarm = new Color(0.30f, 0.44f, 0.18f);
        public static readonly Color RailBallast = new Color(0.45f, 0.43f, 0.40f);
        public static readonly Color RailSteel = new Color(0.75f, 0.77f, 0.80f);
        public static readonly Color Roof = new Color(0.24f, 0.22f, 0.21f);
        // v9 街道家具/屋頂細節（近似色，非逐處查證）
        public static readonly Color TreeTrunk = new Color(0.36f, 0.27f, 0.20f);
        public static readonly Color TreePit = new Color(0.55f, 0.50f, 0.42f);
        public static readonly Color LampPole = new Color(0.30f, 0.34f, 0.33f);
        public static readonly Color LampHead = new Color(0.92f, 0.88f, 0.70f);
        public static readonly Color RoofTrim = new Color(0.46f, 0.44f, 0.41f);
        public static readonly Color WaterTank = new Color(0.78f, 0.81f, 0.83f);

        static readonly Color[] TreeCanopies =
        {
            new Color(0.24f, 0.48f, 0.24f), new Color(0.30f, 0.55f, 0.27f),
            new Color(0.20f, 0.42f, 0.26f),
        };

        public static Color TreeCanopy(int variant)
        {
            int i = variant % TreeCanopies.Length;
            if (i < 0) i += TreeCanopies.Length;
            return TreeCanopies[i];
        }

        static readonly Color[] SheetMetal =
        {
            new Color(0.45f, 0.58f, 0.66f), // 藍灰鐵皮
            new Color(0.62f, 0.45f, 0.36f), // 鏽色鐵皮
            new Color(0.70f, 0.71f, 0.69f), // 銀灰鐵皮
        };

        public static Color SheetMetalRoof(int variant)
        {
            int i = variant % SheetMetal.Length;
            if (i < 0) i += SheetMetal.Length;
            return SheetMetal[i];
        }

        static readonly Color[] BuildingWalls =
        {
            new Color(0.55f, 0.48f, 0.40f), new Color(0.46f, 0.40f, 0.34f),
            new Color(0.52f, 0.45f, 0.39f), new Color(0.40f, 0.43f, 0.46f),
            new Color(0.57f, 0.47f, 0.37f), new Color(0.43f, 0.37f, 0.32f),
            new Color(0.50f, 0.53f, 0.50f), new Color(0.60f, 0.55f, 0.48f),
        };

        /// <summary>依 OSM id 雜湊決定牆面色，同一棟每次載入顏色一致。</summary>
        public static Color BuildingWall(string osmId)
        {
            int h = 0;
            if (osmId != null)
                for (int i = 0; i < osmId.Length; i++) h = h * 31 + osmId[i];
            return BuildingWalls[(h & int.MaxValue) % BuildingWalls.Length];
        }
    }
}
