// 간단한 카툰 셰이더 (URP): 2단 명암 + 외곽선
Shader "Test/Toon"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _ShadeColor ("Shade Color", Color) = (0.55, 0.52, 0.68, 1)
        _ShadeThreshold ("Shade Threshold", Range(0, 1)) = 0.68
        _ShadeSoftness ("Shade Softness", Range(0.001, 0.3)) = 0.02
        _OutlineColor ("Outline Color", Color) = (0.08, 0.06, 0.1, 1)
        _OutlineWidth ("Outline Width (m)", Range(0, 0.1)) = 0.02
        // 흰 부분은 외곽선 없음, 검은 부분은 외곽선 그대로 (_BaseMap과 같은 UV)
        _OutlineMask ("Outline Mask (white = no outline)", 2D) = "black" {}
        // 화면에서의 외곽선 두께 범위 (1080p 기준 픽셀, 임시 값). 두께가 0이면 적용하지 않음
        _OutlineMinPx ("Outline Min (px at 1080p)", Range(0, 4)) = 1
        _OutlineMaxPx ("Outline Max (px at 1080p)", Range(0, 12)) = 3
        [Toggle] _OutlineSmooth ("Outline uses smoothed normals", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "GateDark.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_OutlineMask);
        SAMPLER(sampler_OutlineMask);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ShadeColor;
            half4 _OutlineColor;
            float _ShadeThreshold;
            float _ShadeSoftness;
            float _OutlineWidth;
            float _OutlineMinPx, _OutlineMaxPx, _OutlineSmooth;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ToonForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;

                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float ndl = dot(normalize(input.normalWS), light.direction) * 0.5 + 0.5;
                // 받는 그림자도 같은 2단 명암으로 표현
                float lit = smoothstep(_ShadeThreshold - _ShadeSoftness, _ShadeThreshold + _ShadeSoftness,
                    ndl * light.shadowAttenuation);

                half3 tone = lerp(_ShadeColor.rgb, half3(1, 1, 1), lit);
                // 조명이 너무 밝아 색이 날아가지 않도록 상한을 둠
                half3 lightColor = min(light.color, half3(1.1, 1.1, 1.1));
                return half4(GateReveal(albedo.rgb * tone * lightColor, input.positionWS), 1);
            }
            ENDHLSL
        }

        // 뒤집힌 껍데기 방식의 외곽선: 법선 방향으로 부풀린 뒷면만 그림
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "OutlineCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                float3 smoothNormalTS : TEXCOORD3;
            };

            float4 vert(Attributes input, out half shade : TEXCOORD0) : SV_POSITION
            {
                shade = GateReveal(1, TransformObjectToWorld(input.positionOS.xyz)).g;
                // 마스크가 흰 곳(얼굴)은 외곽선 두께 0
                float2 uv = TRANSFORM_TEX(input.uv, _BaseMap);
                float mask = SAMPLE_TEXTURE2D_LOD(_OutlineMask, sampler_OutlineMask, uv, 0).r;
                float3 normalOS = OutlineNormalOS(input.normalOS, input.tangentOS, input.smoothNormalTS, _OutlineSmooth);
                return OutlinePositionCS(input.positionOS.xyz, normalOS, _OutlineWidth, 1.0 - mask, _OutlineMinPx, _OutlineMaxPx);
            }

            half4 frag(float4 positionCS : SV_POSITION, half shade : TEXCOORD0) : SV_Target
            {
                return half4(_OutlineColor.rgb * shade, _OutlineColor.a);
            }
            ENDHLSL
        }

        // 그림자와 깊이는 URP Lit의 것을 사용
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
