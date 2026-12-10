// 캐릭터를 가리는 벽 · 기둥 위에 검정을 덧칠함 (OccludedSilhouette.cs).
// 맵은 기둥 여러 개나 벽 전체가 메시 하나라서, 실제로 가리고 있는 자리(_OccluderSpots) 둘레만 칠함.
// _FullScreen = 1이면 메시 대신 화면 전체를 덮음 (카메라가 벽 밖에 있을 때)
Shader "C/OccluderBlack"
{
    Properties
    {
        _Color ("Color", Color) = (0, 0, 0, 1)
        _Radius ("완전히 칠하는 반지름 (m, 수평)", Float) = 4.5
        _Feather ("서서히 옅어지는 폭 (m)", Float) = 3
        _FullScreen ("화면 전체를 덮음", Float) = 0
        _Amount ("화면 전체를 덮는 세기", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "OccluderBlack"
            Tags { "LightMode" = "UniversalForward" }
            ZTest [_ZTest]
            ZWrite Off
            Cull Off
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _OccluderSpots[8]; // xyz 자리, w 세기 (전역 값)

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Radius;
                float _Feather;
                float _FullScreen;
                float _Amount;
            CBUFFER_END

            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            Varyings vert(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(positionOS.xyz);
                o.positionCS = _FullScreen > 0.5
                    ? float4(positionOS.xy * 2.0, UNITY_NEAR_CLIP_VALUE, 1.0)
                    : TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (_FullScreen > 0.5) return half4(_Color.rgb, _Color.a * _Amount);
                float amount = 0;
                for (int s = 0; s < 8; s++)
                {
                    float d = distance(i.positionWS.xz, _OccluderSpots[s].xz);
                    amount = max(amount, _OccluderSpots[s].w * (1.0 - smoothstep(_Radius, _Radius + max(_Feather, 0.001), d)));
                }
                clip(amount - 0.002);
                return half4(_Color.rgb, _Color.a * amount);
            }
            ENDHLSL
        }
    }
}
