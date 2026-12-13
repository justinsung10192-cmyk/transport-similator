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
            if (urp)
            {
                litShader = Shader.Find("Universal Render Pipeline/Lit");
                unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            if (litShader == null) litShader = Shader.Find("Standard");
            if (unlitShader == null) unlitShader = Shader.Find("Unlit/Color");
            if (litShader == null) litShader = unlitShader;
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
        public static readonly Color Ground = new Color(0.62f, 0.64f, 0.58f);
        public static readonly Color RoadMajor = new Color(0.23f, 0.23f, 0.25f);
        public static readonly Color RoadMinor = new Color(0.32f, 0.32f, 0.34f);
        public static readonly Color RoadPath = new Color(0.72f, 0.70f, 0.66f);
        public static readonly Color RoadMarking = new Color(0.95f, 0.93f, 0.85f);
        public static readonly Color Sidewalk = new Color(0.78f, 0.77f, 0.74f);
        public static readonly Color Green = new Color(0.35f, 0.58f, 0.32f);
        public static readonly Color GreenDark = new Color(0.25f, 0.47f, 0.27f);
        public static readonly Color Water = new Color(0.20f, 0.45f, 0.65f);
        public static readonly Color LandResidential = new Color(0.80f, 0.76f, 0.68f);
        public static readonly Color LandCommercial = new Color(0.82f, 0.70f, 0.66f);
        public static readonly Color LandIndustrial = new Color(0.66f, 0.66f, 0.68f);
        public static readonly Color LandFarm = new Color(0.62f, 0.72f, 0.45f);
        public static readonly Color RailBallast = new Color(0.45f, 0.43f, 0.40f);
        public static readonly Color RailSteel = new Color(0.75f, 0.77f, 0.80f);
        public static readonly Color Roof = new Color(0.45f, 0.42f, 0.40f);

        static readonly Color[] BuildingWalls =
        {
            new Color(0.85f, 0.80f, 0.72f), new Color(0.78f, 0.72f, 0.66f),
            new Color(0.82f, 0.76f, 0.70f), new Color(0.70f, 0.72f, 0.74f),
            new Color(0.86f, 0.78f, 0.68f), new Color(0.74f, 0.68f, 0.62f),
            new Color(0.80f, 0.82f, 0.80f), new Color(0.88f, 0.84f, 0.78f),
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
