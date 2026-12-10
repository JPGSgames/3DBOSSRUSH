// 벽 · 기둥에 가려진 캐릭터를 한 가지 색(흰색) 실루엣으로 그림 (OccludedSilhouette.cs). 같은 셰이더를 재질 2개로 나눠 차례로 씀:
// 1) 표시: 캐릭터가 실제로 보이는 픽셀을 스텐실에 표시만 함 (보이는 곳과 자기 몸에 가린 곳에는 실루엣을 안 그리려고)
// 2) 채우기: 표시가 없고 다른 물체 뒤에 있는 픽셀을 칠함 (한 픽셀에 한 번만)
Shader "C/OccludedSilhouette"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _MainTex ("Alpha Texture", 2D) = "white" {}
        _Cutoff ("Cutoff (<0: 안 자름)", Float) = -1
        _Expand ("부풀리기 (m)", Float) = 0
        _Bias ("이 거리보다 얕게 가린 것은 무시 (m)", Float) = 0.2
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 5
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Comp", Float) = 6
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "OccludedSilhouette"
            Tags { "LightMode" = "UniversalForward" }
            ZTest [_ZTest]
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask [_ColorMask]
            Stencil
            {
                Ref 8
                ReadMask 8
                WriteMask 8
                Comp [_StencilComp]
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float _OccludedSilhouetteAlpha; // 서서히 나타나고 사라짐 (전역 값)

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _MainTex_ST;
                float _Cutoff;
                float _Expand;
                float _Bias;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz) + TransformObjectToWorldNormal(v.normalOS) * _Expand;
                o.positionCS = TransformWorldToHClip(positionWS);
                // 깊이만 카메라 쪽으로 당김: 발이 바닥에 살짝 묻힌 정도는 가린 것으로 치지 않음
                float3 toCamera = GetCameraPositionWS() - positionWS;
                float dist = max(length(toCamera), 0.001);
                float4 nearCS = TransformWorldToHClip(positionWS + toCamera / dist * min(_Bias, dist * 0.5));
                o.positionCS.z = nearCS.z / max(nearCS.w, 0.0001) * o.positionCS.w;
                o.uv = v.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (_Cutoff >= 0.0) clip(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a - _Cutoff);
                return half4(_Color.rgb, _Color.a * _OccludedSilhouetteAlpha);
            }
            ENDHLSL
        }
    }
}
