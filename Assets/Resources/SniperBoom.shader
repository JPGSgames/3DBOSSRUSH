// 저격총 한 발의 효과 (SniperShotFx, URP, 텍스처 없음). 모양 하나에 머티리얼 둘: 알파 섞기(링 · 연기) · 더하기(섬광 · 궤적 심)
//  _Shape 0 = 소닉붐 링 (uv.y 안쪽 0 → 바깥 1의 띠: 안쪽에 진한 테, 바깥으로 흐려짐, 둘레를 따라 결이 끊김)
//         1 = 둥근 빛 (가운데 단단한 심 + 퍼지는 빛)
//         2 = 연기 덩어리 (가장자리가 노이즈로 뜯긴 원)
//         3 = 궤적 (uv.y 가로질러 가운데가 진하고, uv.x 양 끝이 흐려짐)
// 색 · 투명도 · 시드는 MaterialPropertyBlock으로 하나씩 줌
Shader "C/SniperBoom"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Edge ("Edge Color", Color) = (0.25, 0.22, 0.25, 1)
        _Shape ("Shape", Float) = 0
        _Seed ("Seed", Float) = 0
        _Thin ("Thin", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "SniperBoom"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _Edge;
                float _Shape;
                float _Seed;
                float _Thin;
                float _SrcBlend;
                float _DstBlend;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            float Hash(float n) { return frac(sin(n * 12.9898 + _Seed * 78.233) * 43758.5453); }

            float Noise(float x)
            {
                float i = floor(x), f = frac(x);
                return lerp(Hash(i), Hash(i + 1.0), f * f * (3.0 - 2.0 * f));
            }

            float Noise2(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float n = i.x + i.y * 57.0;
                return lerp(lerp(Hash(n), Hash(n + 1.0), f.x), lerp(Hash(n + 57.0), Hash(n + 58.0), f.x), f.y);
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 rgb = _Color.rgb;
                float a = 0.0;

                if (_Shape < 0.5)
                {
                    // 링: 안쪽 테두리는 단단하고 진하게, 바깥으로 갈수록 공기처럼 흐려짐. 얇아질수록(_Thin) 띠가 안쪽 테로 좁아짐
                    float y = i.uv.y;
                    float outer = lerp(1.0, 0.45, _Thin);
                    float band = smoothstep(0.0, 0.06, y) * (1.0 - smoothstep(outer * 0.45, outer, y));
                    float rim = exp(-pow((y - 0.12) / 0.075, 2.0));
                    // 둘레를 따라 결이 생기고 몇 군데만 끊김
                    float grain = 0.6 + 0.4 * Noise(i.uv.x * 46.0);
                    float gap = smoothstep(0.05, 0.25, Noise(i.uv.x * 7.0 + 3.0));
                    a = saturate(band * 0.8 * grain + rim) * gap;
                    rgb = lerp(_Edge.rgb, _Color.rgb, saturate(y * 3.5 - 0.35));
                }
                else if (_Shape < 1.5)
                {
                    float d = length(i.uv * 2.0 - 1.0);
                    float core = 1.0 - smoothstep(0.18, 0.3, d);
                    float glow = pow(saturate(1.0 - d), 2.5);
                    a = saturate(core + glow * 0.8);
                    rgb = lerp(_Color.rgb, half3(1, 1, 1), core);
                }
                else if (_Shape < 2.5)
                {
                    float2 p = i.uv * 2.0 - 1.0;
                    float d = length(p);
                    float n = Noise2(p * 3.2 + _Seed * 7.0) * 0.6 + Noise2(p * 7.0 - _Seed * 3.0) * 0.4;
                    a = saturate((1.0 - smoothstep(0.35, 1.0, d + (n - 0.5) * 0.7)) * (0.55 + 0.45 * n));
                    rgb = lerp(_Edge.rgb, _Color.rgb, n);
                }
                else
                {
                    float x = abs(i.uv.y * 2.0 - 1.0);
                    float core = 1.0 - smoothstep(0.08, 0.3, x);
                    float glow = pow(saturate(1.0 - x), 3.0);
                    float ends = smoothstep(0.0, 0.04, i.uv.x) * (1.0 - smoothstep(0.75, 1.0, i.uv.x));
                    a = saturate(core + glow * 0.7) * ends;
                    rgb = lerp(_Color.rgb, half3(1, 1, 1), core);
                }

                a *= _Color.a;
                // 더하기 합성(One One)이면 색에 투명도를 곱해 내보냄
                return _DstBlend < 1.5 ? half4(rgb * a, 0) : half4(rgb, a);
            }
            ENDHLSL
        }
    }
}
