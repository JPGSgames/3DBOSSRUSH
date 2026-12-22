// 지진 충격파 · 돌진 · 기어가기의 흙먼지, 고함 자국을 붓결로 그림 (ShockwaveFx · ChargeFx · CrawlFx가 부름). 테두리 없이, 아래는 어둡고 윗선은 밝은 먼지 벽.
// 한 메시에 담긴 면마다 종류가 다름: 0 먼지 벽 · 1 바닥에 깔린 먼지 · 2 먼지 덩이 · 3 자갈 · 4 고함 · 5 돌진 · 기어가기가 가른 먼지 · 6 쓸고 간 바닥.
// 노이즈는 ShockwaveFx가 만든 작은 난수표에서 읽음 (수식으로 계산하면 컴파일이 몇 분씩 걸림).
Shader "Hidden/DustPaint"
{
    // 여기 적어 두어야 플레이 중에 셰이더가 다시 읽혀도 재질이 난수표를 잃지 않음 (잃으면 무늬 없는 납작한 띠가 됨)
    Properties { [HideInInspector] _Noise ("Noise", 2D) = "gray" {} }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+40" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            Texture2D<float> _Noise;
            SamplerState sampler_linear_repeat;

            struct Attributes
            {
                float3 at : POSITION;
                float4 shape : TEXCOORD0;   // xy 벽 · 바닥은 중심에서 본 방향, 돌진은 길을 따라 몇 m와 높이 · 옆자리, 나머지는 사각형 안 자리. z 종류, w 씨앗
                float4 state : TEXCOORD1;   // x 벽은 높이(1 = 벽 높이) · 바닥은 앞머리 뒤로 몇 m, y 진하기, z 반지름(m) 또는 진행(0~1), w 나이(초)
            };
            struct Varyings
            {
                float4 at : SV_POSITION;
                float4 shape : TEXCOORD0;
                float4 state : TEXCOORD1;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.at = TransformObjectToHClip(i.at);
                o.shape = i.shape;
                o.state = i.state;
                return o;
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = p - i;
                f = f * f * (3 - 2 * f);
                return _Noise.SampleLevel(sampler_linear_repeat, (i + f + 0.5) / 256, 0);
            }
            float Fbm(float2 p) { return Noise(p) * 0.55 + Noise(p * 2.1 + 7.3) * 0.3 + Noise(p * 4.3 + 3.1) * 0.15; }

            // 원둘레를 곧게 편 띠의 무늬 (가로 turn은 각도 0~2π, 세로 up). up에는 계속 늘어나는 시간이 들어가므로
            // 가로 촘촘함과 섞이면 안 됨: 오래 싸운 뒤의 충격파가 가는 줄무늬로 뭉개짐
            float Band(float turn, float count, float up, float s)
            {
                float2 p = float2(turn * count, up) + s * 7.7;
                float n = Fbm(p), seam = smoothstep(TWO_PI - 0.3, TWO_PI, turn);
                [branch] if (seam > 0) n = lerp(n, Fbm(p - float2(TWO_PI * count, 0)), seam); // 한 바퀴 돌아 만나는 곳을 이음
                return n;
            }
            // 원이 커져도 무늬 크기(cell, m)는 비슷하게 유지됨
            float Around(float2 dir, float radius, float cell, float up, float s)
            {
                float level = log2(max(radius, 1) / cell), i = floor(level), count = exp2(i), turn = atan2(dir.y, dir.x) + PI;
                return lerp(Band(turn, count, up, s), Band(turn, count * 2, up, s), smoothstep(0.2, 0.8, level - i));
            }

            float3 Lin(float3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }

            static const float3 Dark = float3(0.42, 0.34, 0.39), Mid = float3(0.66, 0.56, 0.50), Pale = float3(0.88, 0.79, 0.67), Cream = float3(1.0, 0.96, 0.86);
            float3 Tone(float v)
            {
                float3 c = lerp(Dark, Mid, smoothstep(0.16, 0.42, v));
                c = lerp(c, Pale, smoothstep(0.48, 0.64, v));
                return lerp(c, Cream, smoothstep(0.76, 0.88, v));
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 p = i.shape.xy;
                float kind = i.shape.z, seed = i.shape.w, x = i.state.x, k = i.state.z, age = i.state.w, alpha, v;

                if (kind < 0.5) // 먼지 벽: 구르며 피어오름
                {
                    float2 d = normalize(p);
                    float boil = Around(d, k, 1.5, x * 1.3 - age * 2.6, seed), lump = Around(d, k, 3.6, x * 0.5 - age * 1.1, seed + 5), bristle = Around(d, k, 0.55, x * 3 - age * 3, seed + 9);
                    float below = 0.80 + (lump - 0.5) * 1.35 + (boil - 0.5) * 0.6 - x;   // 윗선에서 얼마나 아래인지
                    alpha = smoothstep(-0.05, 0.28, below + (bristle - 0.5) * 0.2) * 0.95;
                    v = 0.24 + 0.5 * smoothstep(-0.1, 0.8, x + (lump - 0.5) * 0.9 + (boil - 0.5) * 0.9) + 0.14 * smoothstep(0.4, 0.05, below) + (boil - 0.5) * 0.45 + (bristle - 0.5) * 0.24;
                }
                else if (kind < 1.5) // 바닥: 바깥으로 쓸린 먼지 + 벽 밑의 그늘
                {
                    float2 d = normalize(p);
                    float r = k - x, t = saturate(x / 8);
                    float streak = Noise(d * max(6, exp2(round(log2(max(r, 1) * 1.6)))) + seed) * 0.5 + Noise(d * max(12, exp2(round(log2(max(r, 1) * 4)))) + 3) * 0.5;
                    float cloud = Fbm(d * r * 0.55 + seed);
                    float dust = smoothstep(0.12 + t * 0.62, 0.34 + t * 0.62, cloud * 0.55 + streak * 0.45) * (1 - t) * smoothstep(-0.6, 0.1, x) * 0.8;
                    float shade = smoothstep(-1.5, -0.3, x + (streak - 0.5) * 0.7) * smoothstep(1.8, 0.4, x) * 0.42;
                    v = 0.36 + cloud * 0.35 + (streak - 0.5) * 0.5 - shade * 0.7;
                    alpha = max(dust, shade);
                }
                else if (kind < 2.5) // 먼지 덩이: 바닥에서 부풀어 오름 (y는 0~1)
                {
                    float r = length(float2(p.x, p.y * 1.15 - 0.12));
                    float lump = Fbm(p * float2(1.15, 1.05) + seed * 3.1 - float2(0, age * 0.4)), boil = Fbm(p * 2.6 + seed * 5.3 - float2(0, age * 0.6));
                    float bristle = Noise(float2(p.x * 3 + p.y * 5, p.y * 9 - p.x * 4) + seed);
                    float d = 0.74 - r + (lump - 0.5) * 0.6 + (boil - 0.5) * 0.22 - k * k * 0.7;
                    alpha = smoothstep(-0.04, 0.42, d + (bristle - 0.5) * 0.12) * (0.85 - 0.4 * k) * smoothstep(0, 0.22, p.y + 0.02);
                    v = 0.48 + (p.y - 0.35) * 0.4 + (lump - 0.5) * 0.45 + (bristle - 0.5) * 0.14;
                }
                else if (kind < 3.5) // 자갈: 각진 조각, 두 면
                {
                    float a = seed * 2.4;
                    float d = max(max(dot(p, float2(cos(a), sin(a))), dot(p, float2(cos(a + 1.9), sin(a + 1.9)))), max(dot(p, float2(cos(a + 3.4), sin(a + 3.4))), dot(p, float2(cos(a + 4.9), sin(a + 4.9)))));
                    float soft = fwidth(d) + 0.01;
                    alpha = smoothstep(0.62 + soft, 0.62 - soft, d);
                    v = lerp(0.24, 0.52, smoothstep(-0.08, 0.08, dot(p, float2(cos(a + 1), sin(a + 1))))) + (Noise(p * 3 + seed) - 0.5) * 0.15;
                }
                else if (kind < 4.5) // 고함: 끊긴 붓 고리
                {
                    float r = length(p);
                    float2 d = p / max(r, 1e-3);
                    float y = (r - 0.84 + (Noise(d * 2.2 + seed) - 0.5) * 0.12) / 0.12;
                    float bristle = Noise(d * 3 + y * 0.9 + seed * 3) * 0.5 + Noise(d * 7 + y * 2.6 + seed) * 0.5;
                    alpha = smoothstep(1, 0.3, abs(y)) * smoothstep(0.46 + k * 0.25, 0.64 + k * 0.25, bristle + 0.12 * Noise(d * 1.3 + seed * 9));
                    v = 0.66 + (bristle - 0.5) * 0.6;
                }
                else if (kind < 5.5) // 돌진이 가른 먼지: p.x 길을 따라 m, p.y 높이, k 가라앉은 정도
                {
                    float2 q = float2(p.x, p.y * 3.2 - age * 2.6);
                    float lump = Fbm(q / 3.6 + seed * 3.7), boil = Fbm(q / 1.5 + seed * 5.1), bristle = Noise(float2(p.x * 1.3 + p.y * 2, p.y * 7 - age * 4) + seed);
                    float below = 0.82 + (lump - 0.5) * 1.5 + (boil - 0.5) * 0.6 - p.y - k * 0.9;
                    alpha = smoothstep(-0.05, 0.3, below + (bristle - 0.5) * 0.22) * 0.93;
                    v = 0.26 + 0.5 * smoothstep(-0.1, 0.8, p.y + (lump - 0.5) * 0.9 + (boil - 0.5) * 0.9) + 0.14 * smoothstep(0.4, 0.05, below) + (boil - 0.5) * 0.45 + (bristle - 0.5) * 0.24;
                }
                else // 돌진이 쓸고 간 바닥: p.y 길 옆으로 -1~1, k 사라진 정도
                {
                    float streak = Noise(float2(p.x * 0.35, p.y * 9) + seed) * 0.5 + Noise(float2(p.x * 0.8, p.y * 23) + seed * 3) * 0.5;
                    float cloud = Fbm(float2(p.x * 0.5, p.y * 2.5) + seed);
                    alpha = smoothstep(0.02, 0.35, 1 - abs(p.y) + (cloud - 0.5) * 0.7) * smoothstep(0.2 + k * 0.6, 0.42 + k * 0.6, streak * 0.6 + cloud * 0.4) * 0.85;
                    v = 0.42 + (streak - 0.5) * 0.8 + (cloud - 0.5) * 0.4;
                }

                alpha *= i.state.y;
                clip(alpha - 0.004);
                return float4(Lin(Tone(saturate(v))) * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
