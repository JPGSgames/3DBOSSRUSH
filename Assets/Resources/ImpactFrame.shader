// 애니메이션의 임팩트 프레임 (URP): 배경을 검은색 · 흰색 한 가지로 칠하고(_SceneAmount를 올리면 화면 명암을 흑백으로 끊음)(_Invert로 뒤집기), 한 점에서 퍼지는 집중선을 그림.
// 불투명 물체가 그려진 화면(_CameraOpaqueTexture)을 쓰므로, 이보다 늦게 그려지는 빔 · 파티클은 그 위에 그대로 밝게 보입니다.
Shader "C/ImpactFrame"
{
    Properties
    {
        _Dark ("Dark", Color) = (0.03, 0.02, 0.05, 1)
        _Light ("Light", Color) = (1, 1, 1, 1)
        _Threshold ("Threshold", Range(0, 1)) = 0.33
        _SceneAmount ("Keep Scene (0: 단색 배경, 1: 화면 명암)", Range(0, 1)) = 0
        _Invert ("Invert", Range(0, 1)) = 0
        _Center ("Center (viewport)", Vector) = (0.5, 0.5, 0, 0)
        _LineCount ("Line Count", Float) = 110
        _LineAmount ("Line Amount", Range(0, 1)) = 0.4
        _LineInner ("Line Inner Radius", Range(0, 1)) = 0.18
        _Seed ("Seed", Float) = 0
        _Opacity ("Opacity (잔상)", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+5" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ImpactFrame"
            Tags { "LightMode" = "UniversalForward" }
            ZTest Always
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Dark;
                half4 _Light;
                float _Threshold;
                float _SceneAmount;
                float _Invert;
                float4 _Center;
                float _LineCount;
                float _LineAmount;
                float _LineInner;
                float _Seed;
                float _Opacity;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            // 메시(-0.5~0.5 사각형)를 화면 전체에 깔음
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = float4(v.positionOS.xy * 2.0, UNITY_NEAR_CLIP_VALUE, 1.0);
                return o;
            }

            float Hash(float x)
            {
                return frac(sin(x * 12.9898 + _Seed * 78.233) * 43758.5453);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                half3 scene = SampleSceneColor(uv);
                float lum = dot(scene, half3(0.299, 0.587, 0.114));
                float v = step(_Threshold, lum) * step(0.5, _SceneAmount); // 기본은 단색 배경 (캐릭터는 실루엣으로 따로 그림)

                // 집중선: 중심에서 바깥으로 뻗는 가는 선 (중심 가까이는 비움)
                float2 d = uv - _Center.xy;
                d.x *= _ScreenParams.x / _ScreenParams.y;
                float around = atan2(d.y, d.x) * 0.15915494 + 0.5;
                float slot = floor(around * _LineCount);
                float width = Hash(slot + 0.37) * 0.6 + 0.2;
                float inSlot = frac(around * _LineCount);
                float lineOn = step(1.0 - _LineAmount, Hash(slot)) * step(abs(inSlot - 0.5), width * 0.5);
                float reach = smoothstep(_LineInner, _LineInner + 0.25 + Hash(slot + 9.1) * 0.3, length(d));
                v = max(v, lineOn * step(0.5, reach));

                v = lerp(v, 1.0 - v, _Invert);
                return half4(lerp(_Dark.rgb, _Light.rgb, v), _Opacity);
            }
            ENDHLSL
        }
    }
}
