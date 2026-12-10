// 에너지 소용돌이 · 고리 (URP, 더하기 합성). 띠 모양 메시(u: 띠를 따라, v: 띠를 가로질러)에
// 가운데가 밝은 띠 + 흐르는 노이즈로 끊기는 모양을 그리고, 밝기를 흰색 / 바깥색 두 단계로 딱 끊음 (애니메이션 느낌) + 옅은 번짐
Shader "C/EnergyWisp"
{
    Properties
    {
        [HDR] _Color ("Outer Color", Color) = (2, 0.36, 0.9, 1)
        [HDR] _CoreColor ("Core Color", Color) = (2.5, 2.4, 2.45, 1)
        _Intensity ("Intensity", Float) = 1
        _Fade ("Fade", Range(0, 1)) = 1
        _Center ("Band Center (v)", Range(0, 1)) = 0.5
        _HalfWidth ("Band Half Width (v)", Range(0.01, 1)) = 0.5
        _TailSoft ("Tail Softness (u=0)", Range(0, 1)) = 0.6
        _HeadSoft ("Head Softness (u=1)", Range(0, 1)) = 0.1
        _NoiseScale ("Noise Scale (u, v)", Vector) = (8, 2, 0, 0)
        _Scroll ("Scroll (u, v per sec)", Vector) = (-2, 0, 0, 0)
        _Breakup ("Noise Breakup", Range(0, 1)) = 0.5
        _EdgeCut ("Edge Cut", Range(0, 1)) = 0.18
        _CoreCut ("Core Cut", Range(0, 1)) = 0.55
        _Glow ("Soft Glow", Range(0, 2)) = 0.35
        _Seed ("Seed", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+11" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "EnergyWisp"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _CoreColor;
                float _Intensity;
                float _Fade;
                float _Center;
                float _HalfWidth;
                float _TailSoft;
                float _HeadSoft;
                float4 _NoiseScale;
                float4 _Scroll;
                float _Breakup;
                float _EdgeCut;
                float _CoreCut;
                float _Glow;
                float _Seed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21) + _Seed * 0.618);
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float u = i.uv.x;
                float v = i.uv.y;
                float band = saturate(1.0 - abs(v - _Center) / _HalfWidth);
                float taper = (_TailSoft > 0.0 ? smoothstep(0.0, _TailSoft, u) : 1.0) * (_HeadSoft > 0.0 ? smoothstep(1.0, 1.0 - _HeadSoft, u) : 1.0);

                float2 p = float2(u, v) * _NoiseScale.xy + _Scroll.xy * _Time.y;
                float n = Noise(p) * 0.65 + Noise(p * 2.3 + 7.1) * 0.35;
                float value = band * taper * lerp(1.0, n * 1.6, _Breakup) * _Fade;

                // 두 단계로 딱 끊는 색 + 옅은 번짐
                half3 col = _Color.rgb * step(_EdgeCut, value);
                col = lerp(col, _CoreColor.rgb, step(_CoreCut, value));
                col += _Color.rgb * value * _Glow;
                return half4(col * _Intensity, 0);
            }
            ENDHLSL
        }
    }
}
