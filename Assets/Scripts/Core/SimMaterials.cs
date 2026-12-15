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


        static readonly Texture2D[] facadeTexes = new Texture2D[11]; // v17 +2 種

        /// <summary>台灣建築立面貼圖（程序生成）：一格 = 一開間 x 一層樓。
        /// 窗框/深色玻璃/冷氣室外機/陽台欄杆/樓板陰影，repeat 平鋪。</summary>
        // v12 立面多樣化（研究：台灣街屋二丁掛磁磚/鐵窗/陽台/洗石子/玻璃帷幕）：
        // 0 公寓陽台 1 透天鐵窗 2 二丁掛磁磚 3 玻璃帷幕 4 洗石子老屋 5 現代大樓
        static Texture2D FacadeTexture(int variant)
        {
            variant = ((variant % 11) + 11) % 11;
            if (facadeTexes[variant] != null) return facadeTexes[variant];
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
                x0 = System.Math.Max(0, x0); y0 = System.Math.Max(0, y0);
                x1 = System.Math.Min(W, x1); y1 = System.Math.Min(H, y1);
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
            // --- v12 變體覆繪 + 污漬雜訊（確定性）---
            var rng = new System.Random(1234 + variant * 777);
            if (variant == 2)
            {   // 二丁掛：小磁磚格線
                var grout = new Color32(150, 138, 128, 255);
                for (int y = 0; y < H; y += 12) Rect(0, y, W, y + 2, grout);
                for (int y = 0; y < H; y += 12)
                    for (int x = (y / 12 % 2) * 16; x < W; x += 32) Rect(x, y, x + 2, y + 12, grout);
                Rect(38, 78, 218, 228, frame); Rect(46, 86, 210, 220, glass);
                Rect(46, 170, 210, 220, glassHi); Rect(124, 86, 132, 220, frame);
            }
            else if (variant == 1)
            {   // 透天鐵窗：窗外密鐵條 + 凸窗台
                Rect(30, 70, 226, 236, new Color32(88, 86, 84, 255));
                Rect(38, 78, 218, 228, glass); Rect(38, 170, 218, 228, glassHi);
                for (int x = 42; x < 218; x += 14) Rect(x, 74, x + 4, 232, new Color32(60, 60, 62, 255));
                Rect(34, 148, 222, 156, new Color32(60, 60, 62, 255));
                Rect(24, 232, 232, 244, slab);
            }
            else if (variant == 3)
            {   // 玻璃帷幕：整面玻璃 + 鋁框格
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(58, 82, 102, 255);
                Rect(0, 120, W, 200, new Color32(84, 116, 140, 255));
                Rect(0, 200, W, 256, new Color32(70, 98, 122, 255));
                for (int x = 0; x < W; x += 64) Rect(x, 0, x + 5, H, new Color32(170, 175, 180, 255));
                Rect(0, 0, W, 6, new Color32(170, 175, 180, 255));
                Rect(0, 250, W, 256, new Color32(120, 124, 128, 255));
            }
            else if (variant == 4)
            {   // 洗石子老屋：小窗 + 木框感 + 污漬
                Rect(70, 90, 186, 220, new Color32(110, 88, 66, 255));
                Rect(80, 100, 176, 210, new Color32(66, 74, 72, 255));
                Rect(124, 100, 132, 210, new Color32(110, 88, 66, 255));
                for (int i = 0; i < 2600; i++)
                {
                    int x = rng.Next(W), y = rng.Next(H);
                    px[y * W + x] = new Color32(168, 160, 148, 255);
                }
            }
            else if (variant == 5)
            {   // 現代大樓：大窗 + 深色飾帶
                Rect(0, 0, W, 26, new Color32(70, 72, 76, 255));
                Rect(24, 60, 232, 230, new Color32(46, 58, 70, 255));
                Rect(24, 150, 232, 230, new Color32(78, 102, 124, 255));
                Rect(124, 60, 132, 230, frame);
            }
            else if (variant == 6)
            {   // v13 騎樓店面層感：大片店面玻璃 + 招牌帶 + 捲門
                Rect(0, 196, W, 256, new Color32(200, 60, 45, 255)); // 招牌帶
                Rect(0, 188, W, 196, frame);
                Rect(14, 60, 150, 188, glass); Rect(14, 130, 150, 188, glassHi);
                Rect(78, 60, 86, 188, frame);
                for (int y = 60; y < 188; y += 10) Rect(162, y, 242, y + 4, acDark); // 捲門
                Rect(162, 60, 242, 188, new Color32(170, 172, 170, 255));
                for (int y = 64; y < 188; y += 10) Rect(162, y, 242, y + 3, acDark);
                Rect(0, 0, W, 40, slab);
            }
            else if (variant == 7)
            {   // v13 磁磚公寓：方磚 + 推射窗 + 曬衣架線條
                var grout = new Color32(176, 168, 156, 255);
                for (int y = 0; y < H; y += 32) Rect(0, y, W, y + 3, grout);
                for (int x = 0; x < W; x += 32) Rect(x, 0, x + 3, H, grout);
                Rect(52, 84, 204, 224, frame); Rect(60, 92, 196, 216, glass);
                Rect(60, 160, 196, 216, glassHi); Rect(124, 92, 132, 216, frame);
                for (int x = 30; x < 230; x += 22) Rect(x, 30, x + 3, 74, rail);
                Rect(24, 72, 232, 78, rail);
            }
            else if (variant == 8)
            {   // v13 鐵皮加蓋層感：波浪板橫紋 + 小窗 + 鏽痕
                for (int y = 0; y < H; y += 16)
                {
                    Rect(0, y, W, y + 7, new Color32(140, 158, 168, 255));
                    Rect(0, y + 7, W, y + 16, new Color32(108, 126, 138, 255));
                }
                Rect(88, 96, 168, 196, frame); Rect(96, 104, 160, 188, glass);
                for (int i = 0; i < 40; i++)
                {
                    int x = rng.Next(W), len = 20 + rng.Next(70);
                    Rect(x, rng.Next(120), x + 4, rng.Next(120) + len,
                         new Color32(150, 96, 64, 255));
                }
            }
            else if (variant == 9)
            {   // v17 老公寓：鐵窗陽台外推 + 曬衣 + 水管
                Rect(18, 66, 238, 240, new Color32(96, 94, 92, 255));
                Rect(26, 74, 230, 232, glass); Rect(26, 160, 230, 232, glassHi);
                for (int x = 30; x < 230; x += 16) Rect(x, 70, x + 4, 236, new Color32(66, 66, 68, 255));
                Rect(22, 148, 234, 156, new Color32(66, 66, 68, 255));
                Rect(40, 196, 92, 232, new Color32(210, 120, 130, 255)); // 曬衣
                Rect(104, 200, 150, 230, new Color32(120, 160, 200, 255));
                Rect(244, 0, 252, H, new Color32(140, 138, 134, 255)); // 水管
                Rect(0, 240, W, 256, slab);
            }
            else if (variant == 10)
            {   // v17 透天新式：深灰飾板 + 落地窗 + 格柵
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(88, 90, 94, 255);
                Rect(28, 52, 228, 236, new Color32(40, 52, 64, 255));
                Rect(28, 150, 228, 236, new Color32(72, 96, 118, 255));
                for (int x = 36; x < 228; x += 24) Rect(x, 52, x + 5, 236, new Color32(52, 54, 58, 255));
                Rect(0, 236, W, 256, new Color32(60, 62, 66, 255));
                Rect(0, 0, W, 18, new Color32(120, 122, 126, 255));
            }
            // 通用雨漬：窗下深色 streak
            if (variant != 3)
                for (int i = 0; i < 26; i++)
                {
                    int x = 40 + rng.Next(176), len = 14 + rng.Next(40);
                    Rect(x, 62, x + 3, 62 + len, new Color32(178, 172, 160, 255));
                }
            var facadeTex = new Texture2D(W, H, TextureFormat.RGBA32, true)
            {
                name = "FacadeTile",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4
            };
            facadeTex.SetPixels32(px);
            facadeTex.Apply(true, true);
            facadeTexes[variant] = facadeTex;
            return facadeTex;
        }

        /// <summary>建築牆面材質：牆色乘立面貼圖。</summary>
        public static Material GetFacade(Color color, int variant = 0)
        {
            Resolve();
            string key = "facade" + variant + "_" + ColorUtility.ToHtmlStringRGBA(color);
            Material m;
            if (Cache.TryGetValue(key, out m) && m != null) return m;
            m = new Material(litShader);
            m.name = "Sim_" + key;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", FacadeTexture(variant));
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", FacadeTexture(variant));
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.12f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            m.enableInstancing = true;
            Cache[key] = m;
            return m;
        }


        // ---- v36 重做：程序紋理桶（鋪面/草/瓦/磚/洗石子/鋁板/混凝土）----
        // 桶 key 前綴 tex<variant>_ 由 TileMeshBuilder 解析。紋理為灰階
        // 乘色圖（材質色決定色相），一格 UV repeat 對應約 10m（預設
        // UV = 世界座標*0.1），鋪面圖內含 5x5 格 => 每格 2m 磁磚。
        static readonly Texture2D[] texVariants = new Texture2D[8];

        static Texture2D ProceduralTexture(int variant)
        {
            variant = ((variant % 8) + 8) % 8;
            if (texVariants[variant] != null) return texVariants[variant];
            const int W = 256, H = 256;
            var px = new Color32[W * H];
            var rng = new System.Random(987 + variant * 131);
            for (int i = 0; i < px.Length; i++)
                px[i] = new Color32(235, 235, 235, 255);
            void Rect(int x0, int y0, int x1, int y1, byte v)
            {
                x0 = System.Math.Max(0, x0); y0 = System.Math.Max(0, y0);
                x1 = System.Math.Min(W, x1); y1 = System.Math.Min(H, y1);
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                        px[y * W + x] = new Color32(v, v, v, 255);
            }
            void Noise(int count, byte lo, byte hi)
            {
                for (int i = 0; i < count; i++)
                {
                    int x = rng.Next(W), y = rng.Next(H);
                    byte v = (byte)(lo + rng.Next(hi - lo));
                    px[y * W + x] = new Color32(v, v, v, 255);
                }
            }
            if (variant == 0)
            {   // 鋪面：5x5 格 2m 磁磚 + 磚縫 + 骨材雜訊 + 每格明度微差
                for (int gy = 0; gy < 5; gy++)
                    for (int gx = 0; gx < 5; gx++)
                    {
                        byte v = (byte)(218 + ((gx * 7 + gy * 13) % 5) * 6);
                        Rect(gx * 51, gy * 51, gx * 51 + 51, gy * 51 + 51, v);
                    }
                for (int i = 0; i <= 5; i++)
                {
                    Rect(i * 51 - 1, 0, i * 51 + 1, H, 188);
                    Rect(0, i * 51 - 1, W, i * 51 + 1, 188);
                }
                Noise(9000, 170, 250);
            }
            else if (variant == 1)
            {   // 草地：深淺斑駁 + 草葉短線
                for (int i = 0; i < 260; i++)
                {
                    int x = rng.Next(W), y = rng.Next(H), r = 8 + rng.Next(26);
                    Rect(x - r, y - r / 2, x + r, y + r / 2,
                        (byte)(140 + rng.Next(85)));
                }
                for (int i = 0; i < 5200; i++)
                {
                    int x = rng.Next(W), y = rng.Next(H);
                    Rect(x, y, x + 2, y + 4 + rng.Next(5),
                        (byte)(95 + rng.Next(150)));
                }
            }
            else if (variant == 2)
            {   // 屋瓦：菱形石瓦（雄中/舊站）斜紋交錯 + 瓦列陰影
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int d1 = ((x + y) % 36 + 36) % 36;
                        int d2 = ((x - y) % 36 + 36) % 36;
                        byte v = (d1 < 3 || d2 < 3) ? (byte)105
                            : (byte)(195 + ((x / 18 + y / 18) % 3) * 14);
                        px[y * W + x] = new Color32(v, v, v, 255);
                    }
                for (int y = 0; y < H; y += 32) Rect(0, y, W, y + 4, 90);
                Noise(3500, 150, 240);
            }
            else if (variant == 3)
            {   // 紅磚：英式砌法磚列 + 灰縫 + 磚面明度差
                for (int row = 0; row < 16; row++)
                {
                    int y0 = row * 16;
                    int off = (row % 2) * 32;
                    for (int col = -1; col < 5; col++)
                    {
                        byte v = (byte)(205 + ((row * 5 + col * 11) % 4) * 11);
                        Rect(col * 64 + off + 2, y0 + 2,
                             col * 64 + off + 62, y0 + 14, v);
                    }
                    Rect(0, y0, W, y0 + 2, 165);
                }
                Noise(6000, 165, 250);
            }
            else if (variant == 4)
            {   // 洗石子：密佈小石粒明暗點（舊站牆面）
                Noise(26000, 150, 252);
                for (int i = 0; i < 1600; i++)
                {
                    int x = rng.Next(W), y = rng.Next(H);
                    Rect(x, y, x + 3, y + 3, (byte)(140 + rng.Next(60)));
                }
            }
            else if (variant == 5)
            {   // 雲朵鋁板：大板分割縫 + 霧面微雜訊
                for (int i = 0; i <= 2; i++)
                {
                    Rect(i * 128 - 1, 0, i * 128 + 1, H, 208);
                    Rect(0, i * 128 - 1, W, i * 128 + 1, 208);
                }
                Noise(5000, 215, 248);
            }
            else if (variant == 7)
            {   // v65 葉團：密葉斑點高對比（樹冠/灌木去氣球感）
                for (int i = 0; i < px.Length; i++)
                    px[i] = new Color32(150, 150, 150, 255);
                for (int i = 0; i < 900; i++)
                {
                    int x = rng.Next(W), y = rng.Next(H), r = 3 + rng.Next(9);
                    byte v = (byte)(45 + rng.Next(210));
                    Rect(x - r, y - r / 2, x + r, y + r / 2, v);
                }
                for (int i = 0; i < 7000; i++)
                {
                    int x = rng.Next(W), y = rng.Next(H);
                    byte v = (byte)(35 + rng.Next(220));
                    Rect(x, y, x + 2 + rng.Next(3), y + 2, v);
                }
            }
            else
            {   // 混凝土：模板縫 + 雨漬 + 雜訊
                for (int y = 0; y < H; y += 64) Rect(0, y, W, y + 3, 170);
                for (int x = 0; x < W; x += 128) Rect(x, 0, x + 3, H, 178);
                for (int i = 0; i < 36; i++)
                {
                    int x = rng.Next(W), len = 30 + rng.Next(90);
                    Rect(x, rng.Next(120), x + 4, rng.Next(120) + len, 185);
                }
                Noise(8000, 185, 248);
            }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true)
            {
                name = "ProcTex" + variant,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4
            };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            texVariants[variant] = tex;
            return tex;
        }

        /// <summary>紋理材質：顏色乘程序紋理（variant 見 ProceduralTexture）。</summary>
        public static Material GetTextured(Color color, int variant,
            float smoothness = 0.15f)
        {
            Resolve();
            string key = "tex" + variant + "_"
                         + ColorUtility.ToHtmlStringRGBA(color)
                         + "_" + smoothness.ToString("0.00");
            Material m;
            if (Cache.TryGetValue(key, out m) && m != null) return m;
            m = new Material(litShader);
            m.name = "Sim_" + key;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_BaseMap"))
                m.SetTexture("_BaseMap", ProceduralTexture(variant));
            if (m.HasProperty("_MainTex"))
                m.SetTexture("_MainTex", ProceduralTexture(variant));
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            m.enableInstancing = true;
            Cache[key] = m;
            return m;
        }

        static Material textMaterial;
        static bool textMaterialHooked;

        /// <summary>
        /// v29 深度測試文字材質：TextMesh 預設字型材質（GUI/Text Shader）
        /// 不做深度遮擋，站牌背面標籤穿透牌面與正面重疊（截圖實證）。
        /// 改用 Resources/SimText.shader（ZTest LEqual），_MainTex 綁動態
        /// 字型圖集、顏色走 vertex color；圖集重建時同步更新貼圖引用。
        /// shader 載入失敗時退回字型材質（文字仍可見、僅失去遮擋）。
        /// </summary>
        public static Material TextMaterial
        {
            get
            {
                Font font = UiFont;
                if (textMaterial == null)
                {
                    Shader shader = Resources.Load<Shader>("SimText");
                    if (shader == null)
                    {
                        Debug.LogError("[Materials] SimText shader 載入失敗，退回字型材質");
                        return font != null ? font.material : null;
                    }
                    textMaterial = new Material(shader) { name = "SimTextDepth" };
                    if (!textMaterialHooked)
                    {
                        textMaterialHooked = true;
                        Font.textureRebuilt += rebuilt =>
                        {
                            if (textMaterial != null && rebuilt != null
                                && rebuilt.material != null)
                                textMaterial.mainTexture = rebuilt.material.mainTexture;
                        };
                    }
                }
                if (font != null && font.material != null)
                    textMaterial.mainTexture = font.material.mainTexture;
                return textMaterial;
            }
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
        // v23 人行道細節：導盲磚黃帶與鋪面伸縮縫（近似色）
        public static readonly Color TactilePaving = new Color(0.82f, 0.62f, 0.14f);
        public static readonly Color SidewalkSeam = new Color(0.27f, 0.26f, 0.25f);
        // v69 道路斷面：分隔島緣石/植栽帶、輪跡磨耗、路緣黃線（臨停）
        public static readonly Color MedianCurb = new Color(0.42f, 0.41f, 0.38f);
        public static readonly Color MedianPlanting = new Color(0.16f, 0.30f, 0.14f);
        public static readonly Color AsphaltWear = new Color(0.11f, 0.11f, 0.12f);
        public static readonly Color CurbYellow = new Color(0.85f, 0.66f, 0.14f);
        public static readonly Color Green = new Color(0.14f, 0.32f, 0.13f);
        public static readonly Color GreenDark = new Color(0.09f, 0.24f, 0.11f);
        public static readonly Color Water = new Color(0.10f, 0.25f, 0.33f);
        public static readonly Color WaterBank = new Color(0.32f, 0.34f, 0.33f);
        public static readonly Color LandResidential = new Color(0.32f, 0.30f, 0.25f);
        public static readonly Color LandCommercial = new Color(0.34f, 0.28f, 0.24f);
        public static readonly Color LandIndustrial = new Color(0.30f, 0.30f, 0.32f);
        public static readonly Color LandFarm = new Color(0.30f, 0.44f, 0.18f);
        public static readonly Color RailBallast = new Color(0.45f, 0.43f, 0.40f);
        public static readonly Color RailSteel = new Color(0.75f, 0.77f, 0.80f);
        public static readonly Color Roof = new Color(0.34f, 0.32f, 0.30f);
        // v9 街道家具/屋頂細節（近似色，非逐處查證）
        public static readonly Color TreeTrunk = new Color(0.36f, 0.27f, 0.20f);
        public static readonly Color TreePit = new Color(0.55f, 0.50f, 0.42f);
        public static readonly Color LampPole = new Color(0.30f, 0.34f, 0.33f);
        public static readonly Color LampHead = new Color(0.92f, 0.88f, 0.70f);
        public static readonly Color RoofTrim = new Color(0.46f, 0.44f, 0.41f);
        public static readonly Color WaterTank = new Color(0.78f, 0.81f, 0.83f);

        static readonly Color[] TreeCanopies =
        {
            new Color(0.15f, 0.33f, 0.16f), new Color(0.18f, 0.37f, 0.17f),
            new Color(0.12f, 0.29f, 0.17f),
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
            new Color(0.68f, 0.60f, 0.50f), new Color(0.58f, 0.51f, 0.44f),
            new Color(0.65f, 0.57f, 0.49f), new Color(0.52f, 0.56f, 0.60f),
            new Color(0.70f, 0.59f, 0.47f), new Color(0.56f, 0.49f, 0.43f),
            new Color(0.63f, 0.66f, 0.63f), new Color(0.72f, 0.67f, 0.59f),
            new Color(0.72f, 0.55f, 0.44f), // 粉橘二丁掛
            new Color(0.78f, 0.74f, 0.66f), // 米白
            new Color(0.55f, 0.62f, 0.68f), // 藍灰
            new Color(0.66f, 0.60f, 0.52f), new Color(0.48f, 0.52f, 0.44f),
            new Color(0.74f, 0.68f, 0.58f),
        };

        /// <summary>v12 立面型式：高樓偏玻璃帷幕/現代，低樓透天/磁磚/老屋。</summary>
        public static int FacadeVariant(string osmId, float heightM)
        {
            int h = 0;
            if (osmId != null)
                for (int i = 0; i < osmId.Length; i++) h = h * 31 + osmId[i];
            h &= int.MaxValue;
            if (heightM >= 45f) return h % 3 == 0 ? 5 : 3;
            if (heightM >= 24f) return new[] { 0, 5, 3, 7, 0 }[h % 5];
            // v13 低樓加入騎樓店面(6)/磁磚公寓(7)/鐵皮加蓋(8)
            return new[] { 1, 2, 6, 0, 4, 7, 9, 8, 10, 6, 9, 1 }[h % 12]; // v17 含老公寓/新透天
        }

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
