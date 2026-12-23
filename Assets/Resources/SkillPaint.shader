// 플레이어 스킬 이펙트의 붓자국 (SkillPaint.cs). 붓 불꽃 · 먼지와 같은 마른 붓결이고, 만화처럼 보이지 않게 색을 끊지 않고 이어 칠하며 가장자리를 붓결로 흩뜨림.
// 한 메시에 담긴 면마다 종류가 다름: 0 붓줄 · 1 빔 가닥 · 2 안개 덩이 · 3 불길 · 4 돌 조각 · 5 얼음 결정 · 6 바닥에 쓸린 먼지 · 7 빛
Shader "Hidden/C/SkillPaint"
{
    Properties { [HideInInspector] _Noise ("Noise", 2D) = "gray" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+60" "RenderType"="Transparent" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            Cull Off ZWrite Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            Texture2D<float> _Noise;
            SamplerState sampler_linear_repeat;
            float4 _SkPalette[64];   // 색 묶음마다 4색: 어두운 끝 → 본색 → 밝은 색 → 가운데

            // a = 면 위 자리 x · y, 종류, 씨앗 / b = 진행 0~1 (빔 가닥은 결이 흐른 길이), 짙기, 길이/폭 또는 고리의 안쪽 반지름, 색 묶음 / c = 나이(초), 밝기, 마른 정도, 물체와 만나는 곳의 부드러움
            struct Attributes { float4 positionOS : POSITION; float4 a : TEXCOORD0; float4 b : TEXCOORD1; float4 c : TEXCOORD2; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 a : TEXCOORD0; float4 b : TEXCOORD1; float4 c : TEXCOORD2; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.a = i.a; o.b = i.b; o.c = i.c;
                return o;
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = p - i;
                f = f * f * (3 - 2 * f);
                return _Noise.SampleLevel(sampler_linear_repeat, (i + f + 0.5) / 256, 0);
            }
            float Fbm(float2 p) { return Noise(p) * 0.5 + Noise(p * 2.1 + 7.3) * 0.28 + Noise(p * 4.3 + 3.1) * 0.14 + Noise(p * 9.1 + 5.7) * 0.08; }
            // 비스듬한 마른 붓결
            float Brush(float2 p)
            {
                float2 q = float2(p.x * 0.927 + p.y * 0.375, -p.x * 0.375 + p.y * 0.927);
                return Noise(float2(q.x * 3, q.y * 26)) * 0.45 + Noise(float2(q.x * 6 + 31, q.y * 60)) * 0.33 + Noise(q * 5 + 9) * 0.22;
            }
            // 둘레를 도는 무늬가 이어지게 방향으로 읽음
            float Round(float2 u, float f, float y, float seed) { return Noise(float2(u.x * f + seed * 7.1, u.y * f + y)); }
            float3 Ramp(float set, float v)
            {
                int s = (int)(set + 0.5) * 4;
                v = saturate(v);
                float3 a = _SkPalette[s].rgb, b = _SkPalette[s + 1].rgb, c = _SkPalette[s + 2].rgb, d = _SkPalette[s + 3].rgb;
                return v < 0.34 ? lerp(a, b, v / 0.34) : v < 0.68 ? lerp(b, c, (v - 0.34) / 0.34) : lerp(c, d, (v - 0.68) / 0.32);
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 q = i.a.xy;
                float kind = i.a.z, seed = i.a.w, k = i.b.x, extra = i.b.z, set = i.b.w, age = i.c.x, heat = i.c.y, dry = i.c.z;
                float alpha = 0, v = 0;

                if (kind < 1.5) // 붓줄: x 폭 -1~1, y 꼬리 0 → 머리 1
                {
                    bool strand = kind > 0.5;   // 빔 가닥: 굵기가 고르고 결이 앞으로 흐름
                    float y = saturate(q.y), along = y * extra - (strand ? k : 0);
                    float hair = Noise(float2(q.x * 4.5 + seed, along * 0.10 + seed)) * 0.40 + Noise(float2(q.x * 11 + seed, along * 0.20 + 7)) * 0.32 + Noise(float2(q.x * 25 + seed, along * 0.42 + 3)) * 0.28;
                    float skip = Noise(float2(along * 0.16 + seed * 3, q.x * 1.3 + seed));   // 붓이 뜬 자리
                    float body = strand ? smoothstep(0, 0.03, y) * smoothstep(1.0, 0.93, y) : smoothstep(0, 0.55, y) * sqrt(saturate((1 - y) * 3.2));
                    float d = (body - abs(q.x)) * 1.3 + 0.08 + (hair - 0.5) * (1.0 + dry * 1.3) - (strand ? 0 : (1 - y) * 0.2) - dry * (0.25 + 0.75 * smoothstep(0.42, 0.75, skip));
                    alpha = smoothstep(0, 0.36, d);
                    v = (strand ? 0.30 : 0.10 + y * 0.32) + heat - q.x * q.x * 0.28 + (hair - 0.5) * (strand ? 0.85 : 0.6) + (skip - 0.5) * 0.18;
                }
                else if (kind < 2.5) // 안개 덩이. heat = 안에서 비치는 빛, dry = 살에 낀 서리처럼 얼룩짐
                {
                    float r = length(q);
                    float2 w = q * 1.15 + seed * 3.1 - float2(0, min(age, 20) * 0.35 * (1 - dry));
                    float lump = Fbm(w), boil = Fbm(q * 2.9 + seed * 5.3 - float2(0, min(age, 20) * 0.5 * (1 - dry))), bristle = Noise(float2(q.x * 3 + q.y * 5, q.y * 9 - q.x * 4) * 1.6 + seed);
                    float d = 0.80 - r + (lump - 0.5) * 0.85 + (boil - 0.5) * 0.40 - k * k * 0.9;
                    alpha = smoothstep(-0.04, 0.55, d + (bristle - 0.5) * 0.2) * (0.95 - 0.45 * k);
                    alpha *= lerp(1, smoothstep(0.40, 0.66, boil * 0.7 + bristle * 0.3) * 1.5, dry);
                    v = 0.40 + q.y * 0.22 + (lump - 0.5) * 0.55 + (boil - 0.5) * 0.40 + (bristle - 0.5) * 0.18 + heat * exp(-r * r * 3);
                }
                else if (kind < 3.5) // 불길: x -1~1, y 0 뿌리 → 1 끝
                {
                    float y = saturate(q.y);
                    float sway = (Noise(float2(seed * 9, y * 1.6 - age * 3.2)) - 0.5) * 1.5 * y, x = q.x + sway;
                    float lick = Fbm(float2(x * 1.6 + seed * 4, y * 2.1 - age * 4.2));
                    float hair = Noise(float2(x * 9 + seed, y * 2.6 - age * 6)) * 0.45 + Noise(float2(x * 19 + seed, y * 4 - age * 8)) * 0.33 + Noise(float2(x * 37 + seed, y * 7 - age * 9)) * 0.22;
                    float body = pow(1 - y, 0.6) * smoothstep(0, 0.2, y) * 1.12;
                    float d = body - abs(x) + (lick - 0.5) * 1.35 * (0.35 + y) + (hair - 0.5) * 0.58 - y * 0.16 - k * k * 0.9;
                    alpha = smoothstep(0, 0.36, d) * (0.96 - 0.28 * y);
                    v = 0.16 + d * 0.66 + (1 - y) * 0.20 + (hair - 0.5) * 0.55 + (lick - 0.5) * 0.35 + heat - k * 0.32;
                }
                else if (kind < 4.5) // 돌 조각: 결이 다른 면 셋이 부드럽게 이어진 깨진 판
                {
                    float grain = Brush(q * 0.6 + seed), pit = Fbm(q * 4.5 + seed * 2), chip = Noise(q * 5 + seed) - 0.5, fine = Noise(q * 13 + seed) - 0.5;
                    float a = seed * 2.4, d = -9;
                    [unroll] for (int j = 0; j < 5; j++) { float w = a + j * 1.2566 + 0.55 * sin(seed * (j + 2.3)); d = max(d, dot(q, float2(cos(w), sin(w))) + 0.12 * sin(seed * (j + 5.1))); }
                    d += chip * 0.07 + fine * 0.025;
                    float soft = fwidth(d) + 0.02;
                    alpha = smoothstep(0.60 + soft, 0.60 - soft, d);
                    float f1 = dot(q, float2(cos(a + 1), sin(a + 1))) + 0.10 * sin(seed * 3) + chip * 0.08, f2 = dot(q, float2(cos(a + 3.2), sin(a + 3.2))) - 0.12 + chip * 0.08;
                    v = lerp(lerp(0.66, 0.44, smoothstep(-0.05, 0.05, f1)), 0.20, smoothstep(-0.05, 0.05, f2)) + (grain - 0.5) * 0.24 + (pit - 0.5) * 0.42 + fine * 0.10 + heat - smoothstep(0.42, 0.60, d) * 0.08;
                }
                else if (kind < 5.5) // 얼음 결정: 속이 뿌옇고 뿌리로 갈수록 짙은 두 면
                {
                    float chip = Noise(q * float2(4, 6) + seed) - 0.5, frost = Fbm(q * float2(2.2, 3.4) + seed * 3), vein = Noise(float2(q.x * 9 + q.y * 3 + seed, q.y * 2 + seed));
                    float d = abs(q.x + chip * 0.10) * 2.2 + abs(q.y) * 0.62 + chip * 0.10, soft = fwidth(d) + 0.03;
                    alpha = smoothstep(0.62 + soft, 0.62 - soft, d) * (0.48 + 0.34 * saturate(-q.y * 0.6 + 0.5) + (frost - 0.5) * 0.6);
                    v = lerp(0.60, 0.36, smoothstep(-0.16, 0.16, q.x - 0.16 * sin(seed) + chip * 0.2)) + (frost - 0.5) * 0.75 + (vein - 0.5) * 0.35 + heat + q.y * 0.10;
                }
                else if (kind < 6.5) // 바닥에 쓸린 먼지 고리
                {
                    float r = length(q);
                    float2 u = q / max(r, 1e-4);
                    float s1 = Round(u, 5, r * 0.8, seed), s2 = Round(u, 13, r * 1.6, seed + 3), cloud = Fbm(q * 3 + seed);
                    float ring = smoothstep(extra - 0.32, extra + 0.05, r + (s1 - 0.5) * 0.3) * smoothstep(1.0, 0.66, r + (s1 - 0.5) * 0.45 + (s2 - 0.5) * 0.25);
                    alpha = ring * smoothstep(0.24 + k * 0.6, 0.54 + k * 0.6, cloud * 0.6 + s2 * 0.4);
                    v = 0.4 + heat + (s2 - 0.5) * 0.5 + (cloud - 0.5) * 0.5;
                }
                else // 빛 (더하기만 함)
                {
                    float r = length(q);
                    float glow = exp(-r * r * 4.5) * smoothstep(1, 0.45, r) * (0.8 + 0.4 * Fbm(q * 2.4 + seed));
                    return float4(Ramp(set, 0.55 + 0.25 * exp(-r * r * 9)) * glow * i.b.y, 0);
                }

                alpha = saturate(alpha) * i.b.y;
                clip(alpha - 0.004);
                float soft = i.c.w;
                if (soft > 0) alpha *= saturate((LinearEyeDepth(SampleSceneDepth(i.positionCS.xy / _ScaledScreenParams.xy), _ZBufferParams) - i.positionCS.w) * soft);
                return float4(Ramp(set, v) * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
