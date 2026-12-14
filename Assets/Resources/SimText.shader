// v29 深度測試文字 shader：Unity 內建 GUI/Text Shader（TextMesh 預設字型材質）
// 不做深度遮擋，站牌背面標籤會穿透牌面與正面重疊成亂碼（v28/v29 首輪截圖
// 實證，加厚背板亦無效）。本 shader 明確 ZTest LEqual，讓不透光牌面正確
// 遮擋背面標籤，雙面站名各自可讀。放在 Resources 確保建置不被剝離，
// 由 SimMaterials.TextMaterial 以 Resources.Load<Shader>("SimText") 載入，
// _MainTex 綁動態字型圖集、顏色走 TextMesh vertex color。
Shader "KaohsiungSim/TextDepth"
{
    Properties
    {
        _MainTex ("Font Texture", 2D) = "white" {}
    }
    // URP（Android 正式管線）
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Lighting Off
        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionHCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a;
                return half4(i.color.rgb, i.color.a * a);
            }
            ENDHLSL
        }
    }
    // 內建管線（本機 Linux 自測 KSIM_BUILTIN=1）
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" }
        Lighting Off
        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            sampler2D _MainTex;
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                fixed a = tex2D(_MainTex, i.uv).a;
                return fixed4(i.color.rgb, i.color.a * a);
            }
            ENDCG
        }
    }
}
