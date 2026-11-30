Shader "Hidden/ChromaPop/RegionBrushStamp"
{
    Properties
    {
        _MainTex ("Brush Mask", 2D) = "white" {}
        _RegionMapTex ("Region Map (Linear)", 2D) = "black" {}
        _CrayonTex ("Crayon Grain", 2D) = "white" {}
        _GlitterTex ("Glitter Sparkle", 2D) = "black" {}
        _BrushColor ("Brush Color", Color) = (1, 0.5, 0.7, 1)
        _BrushParams ("Brush Params (uvX, uvY, radius, softness)", Vector) = (0.5, 0.5, 0.08, 0.25)
        _TargetRegionId ("Target Region Id", Float) = 1
        _BrushMode ("Brush Mode (0=Marker, 1=Crayon, 2=Glitter)", Float) = 0
        _GrainStrength ("Grain Strength", Float) = 0.08
        _FillMode ("Fill Mode (0=BrushDab, 1=RippleFill, 2=ClearRegion)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" }
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "RegionStamp"
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_RegionMapTex);
            SAMPLER(sampler_RegionMapTex);
            TEXTURE2D(_CrayonTex);
            SAMPLER(sampler_CrayonTex);
            TEXTURE2D(_GlitterTex);
            SAMPLER(sampler_GlitterTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _BrushColor;
                float4 _BrushParams;
                float _TargetRegionId;
                float _BrushMode;
                float _GrainStrength;
                float _FillMode;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half regionSample = SAMPLE_TEXTURE2D(_RegionMapTex, sampler_RegionMapTex, IN.uv).r;
                float regionId = round(regionSample * 255.0);

                // Clip strictly outside the active region so strokes never bleed over lines.
                if (_TargetRegionId > 0.5 && abs(regionId - _TargetRegionId) > 0.4)
                {
                    discard;
                }
                if (regionId < 0.5)
                {
                    discard;
                }

                float2 delta = IN.uv - _BrushParams.xy;
                float dist = length(delta);
                float radius = max(_BrushParams.z, 0.0001);

                float maskAlpha = 1.0;
                if (_FillMode < 0.5)
                {
                    // Soft felt-marker brush dab
                    float normDist = saturate(dist / radius);
                    float edge = 1.0 - smoothstep(1.0 - _BrushParams.w, 1.0, normDist);
                    float2 brushUv = saturate((delta / (radius * 2.0)) + 0.5);
                    half brushTexAlpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, brushUv).a;
                    maskAlpha = edge * brushTexAlpha;
                }
                else if (_FillMode < 1.5)
                {
                    // Expanding radial ripple fill
                    maskAlpha = 1.0 - smoothstep(radius * 0.92, radius, dist);
                }

                if (maskAlpha <= 0.002)
                {
                    discard;
                }

                half3 col = _BrushColor.rgb;

                // Mode 1: Wax Crayon tactile paper tooth
                if (_BrushMode > 0.5 && _BrushMode < 1.5)
                {
                    half grain = SAMPLE_TEXTURE2D(_CrayonTex, sampler_CrayonTex, IN.uv * 4.0).r;
                    col *= lerp(1.0, grain, _GrainStrength);
                    maskAlpha *= lerp(1.0, smoothstep(0.32, 0.88, grain), _GrainStrength * 0.65);
                }
                // Mode 2: Shimmer Glitter base specks
                else if (_BrushMode >= 1.5)
                {
                    half sparkle = SAMPLE_TEXTURE2D(_GlitterTex, sampler_GlitterTex, IN.uv * 5.0).r;
                    col = saturate(col + sparkle * half3(0.45, 0.45, 0.45));
                }

                return half4(col, saturate(maskAlpha * _BrushColor.a));
            }
            ENDHLSL
        }
    }
}
