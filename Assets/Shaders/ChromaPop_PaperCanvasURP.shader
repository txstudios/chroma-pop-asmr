Shader "ChromaPop/PaperCanvasURP"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _PaperTex ("Paper Grain (sRGB)", 2D) = "white" {}
        _PaintTex ("Paint Buffer RT", 2D) = "black" {}
        _RegionMapTex ("Region Map (Linear)", 2D) = "black" {}
        _OutlineTex ("Ink Outline (sRGB)", 2D) = "black" {}
        _GlitterMaskRT ("Glitter Mask RT", 2D) = "black" {}
        _GlitterTex ("Glitter Sparkle", 2D) = "black" {}
        _PaperTint ("Paper Tint", Color) = (0.99, 0.97, 0.94, 1)
        _ActiveRegionId ("Active Region Id", Float) = 0
        _HighlightColor ("Active Region Pulse Color", Color) = (0.98, 0.88, 0.92, 1)
        _PulseSpeed ("Pulse Speed", Float) = 3.2
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
            "RenderPipeline" = "UniversalPipeline"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "PaperCanvas"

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
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 worldPos : TEXCOORD1;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_PaperTex);
            SAMPLER(sampler_PaperTex);
            TEXTURE2D(_PaintTex);
            SAMPLER(sampler_PaintTex);
            TEXTURE2D(_RegionMapTex);
            SAMPLER(sampler_RegionMapTex);
            TEXTURE2D(_OutlineTex);
            SAMPLER(sampler_OutlineTex);
            TEXTURE2D(_GlitterMaskRT);
            SAMPLER(sampler_GlitterMaskRT);
            TEXTURE2D(_GlitterTex);
            SAMPLER(sampler_GlitterTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _PaperTint;
                half4 _HighlightColor;
                half4 _Color;
                float _ActiveRegionId;
                float _PulseSpeed;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.worldPos = IN.positionOS.xy;
                OUT.color = IN.color * _Color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half3 paper = SAMPLE_TEXTURE2D(_PaperTex, sampler_PaperTex, IN.uv * 2.0).rgb * _PaperTint.rgb;
                half4 paint = SAMPLE_TEXTURE2D(_PaintTex, sampler_PaintTex, IN.uv);
                half regionSample = SAMPLE_TEXTURE2D(_RegionMapTex, sampler_RegionMapTex, IN.uv).r;
                float regionId = round(regionSample * 255.0);
                half4 outline = SAMPLE_TEXTURE2D(_OutlineTex, sampler_OutlineTex, IN.uv);

                half3 surface = paper;

                // Subtle warm breathing pulse inside active unpainted region
                if (_ActiveRegionId > 0.5 && abs(regionId - _ActiveRegionId) < 0.4 && paint.a < 0.85)
                {
                    float pulse = (sin(_Time.y * _PulseSpeed) * 0.5 + 0.5) * 0.28 + 0.08;
                    surface = lerp(surface, _HighlightColor.rgb, pulse * (1.0 - paint.a));
                }

                // Blend painted pigment with paper tooth showing softly through
                half3 tintedPaint = paint.rgb * lerp(half3(1.0, 1.0, 1.0), paper, 0.18);
                surface = lerp(surface, tintedPaint, paint.a);

                // Animated shimmer glitter for pixels stamped in Glitter mode
                half glitterAmt = SAMPLE_TEXTURE2D(_GlitterMaskRT, sampler_GlitterMaskRT, IN.uv).r;
                if (glitterAmt > 0.05 && paint.a > 0.1)
                {
                    float2 gUv1 = IN.uv * 5.0 + float2(_Time.y * 0.03, -_Time.y * 0.02);
                    float2 gUv2 = IN.uv * 6.5 - float2(_Time.y * 0.025, _Time.y * 0.015);
                    half g1 = SAMPLE_TEXTURE2D(_GlitterTex, sampler_GlitterTex, gUv1).r;
                    half g2 = SAMPLE_TEXTURE2D(_GlitterTex, sampler_GlitterTex, gUv2).r;
                    half twinkle = saturate(g1 * g2 * 3.5) * glitterAmt * paint.a;
                    surface = saturate(surface + twinkle * half3(0.95, 0.92, 1.0));
                }

                // Composite crisp dark ink outline cleanly on top
                surface = lerp(surface, outline.rgb, outline.a);

                return half4(surface, 1.0) * IN.color;
            }
            ENDHLSL
        }
    }
}
