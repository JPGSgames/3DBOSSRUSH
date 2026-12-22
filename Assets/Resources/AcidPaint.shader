// 보스의 염산을 신전 벽과 같은 붓결로 그림 (AcidFx가 부름). 테두리 없이 가라앉은 황록색, 가장자리는 마른 붓처럼 갈라짐.
// 한 메시에 담긴 사각형마다 종류가 다름: 0 방울 · 1 날아가는 덩어리 · 2 물보라 · 3 웅덩이 · 4 김 · 5 거품.
// 노이즈는 AcidFx가 만든 작은 난수표에서 읽음 (수식으로 계산하면 컴파일이 몇 분씩 걸림).
Shader "Hidden/AcidPaint"
{
    // 여기 적어 두어야 플레이 중에 셰이더가 다시 읽혀도 재질이 난수표를 잃지 않음 (잃으면 붓결이 사라짐)
    Properties { [HideInInspector] _Noise ("Noise", 2D) = "gray" {} }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+60" "RenderPipeline"="UniversalPipeline" }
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
                float4 shape : TEXCOORD0;   // xy 사각형 안 자리(-1~1), z 종류, w 씨앗
                float4 state : TEXCOORD1;   // x 진행(0~1, 웅덩이는 퍼진 정도), y 종류별 값, z 나이(초), w 길이/폭
                float meters : TEXCOORD2;   // 반폭(m)
            };
            struct Varyings
            {
                float4 at : SV_POSITION;
                float4 shape : TEXCOORD0;
                float4 state : TEXCOORD1;
                float meters : TEXCOORD2;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.at = TransformObjectToHClip(i.at);
                o.shape = i.shape;
                o.state = i.state;
                o.meters = i.meters;
                return o;
            }

            static float Kind, Seed, Life, Arg, Age, Aspect, Meters;

            float Hash(float n) { return frac(sin(n * 127.1 + 11.7) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = p - i;
                f = f * f * (3 - 2 * f);
                return _Noise.SampleLevel(sampler_linear_repeat, (i + f + 0.5) / 256, 0);
            }
            float Fbm(float2 p) { return Noise(p) * 0.55 + Noise(p * 2.1 + 7.3) * 0.3 + Noise(p * 4.3 + 3.1) * 0.15; }
            float Ring(float angle, float count, float s) { return Noise(float2(cos(angle), sin(angle)) * count + s * 7.7); } // 한 바퀴 돌아 이어짐
            float SmoothMin(float a, float b, float k) { float h = saturate(0.5 + 0.5 * (b - a) / k); return lerp(b, a, h) - k * h * (1 - h); }

            // ─── 모양: 0보다 작으면 안쪽 ───
            float Drop(float2 p)
            {
                return length(float2(p.x, p.y * (1.2 - 0.42 * p.x))) - 0.84 + (Noise(p * 1.6 + Seed) - 0.5) * 0.16;
            }

            // 출렁이는 몸 + 뒤로 처지는 꼬리 넷 + 떨어져 나온 덩이
            float Ball(float2 p)
            {
                float2 q = float2(p.x * Aspect, p.y);
                float head = Aspect - 1.02, tail = Aspect - 1, on = saturate((tail - 0.06) * 6);
                float2 c = q - float2(head, 0);
                float d = length(c) - 0.74 - 0.2 * (Ring(atan2(c.y, c.x), 1.6, Seed + Age * 0.9) - 0.5) * smoothstep(0.15, 0.7, length(c));
                for (int i = 0; i < 4; i++)
                {
                    float len = tail * (1 + 0.9 * Hash(Seed + i * 1.7)), b = saturate((head - q.x) / max(len, 0.01));
                    float y = ((i - 1.5) * 0.27 + 0.1 * sin(Age * 13 + i * 2.1)) * (1 - 0.45 * b) + 0.07 * sin(q.x * 5 + Age * 17 + i);
                    float r = 0.27 * (1 - pow(b, 0.8)) * smoothstep(-0.05, 0.18, b);
                    d = SmoothMin(d, length(q - float2(head - b * len, y)) - r * on + (1 - on) * 0.8, 0.2);
                }
                d = min(d, length(q - float2(head - tail * 1.45, 0.16 * sin(Age * 11 + Seed))) - 0.13 * saturate(tail));
                float back = saturate((Aspect - 0.9 - q.x) / max(Aspect, 0.1));
                return d + (Fbm(q * 2.6 + float2(Age * 5, Seed)) - 0.5) * 0.16 + back * (Noise(float2(q.x * 1.3 + Age * 7, q.y * 5 + Seed)) - 0.4) * 0.22;
            }

            // 퍼지면서 찢어지는 물막. Arg는 퍼지는 각도의 절반 (3.1 이상이면 사방)
            float Burst(float2 p)
            {
                float r = length(p), a = atan2(p.y, p.x), side = Arg >= 3.1 ? 1 : saturate((Arg - abs(a)) / 0.5);
                float grow = 1 - pow(saturate(1 - Life / 0.45), 2.6), rr = r / max(grow, 0.05);
                float s = Ring(a, 2.3, Seed) * 0.5 + Ring(a, 6.5, Seed + 2) * 0.33 + Ring(a, 15, Seed + 5) * 0.17;
                float reach = (0.22 + 1.05 * pow(saturate(s * 1.25 - 0.12), 1.9)) * (0.2 + 0.8 * side);
                float lace = Noise(p / max(r, 1e-3) * 6 + rr * 1.3 + Seed * 3) * 0.3 + Fbm(p / max(grow, 0.3) * 4.5 + Seed * 5) * 0.7;
                float tear = lerp(-0.05, 0.82, pow(saturate(Life), 0.8)) + rr * 0.28 - 0.1;
                return side <= 0 ? 1 : max((rr - reach) * 0.8, (tear - lace) * 0.5);
            }

            // 가장자리가 실제로 닿는 반지름에서 크게 벗어나지 않게 조금만 흔듦
            float Puddle(float2 p)
            {
                float a = atan2(p.y, p.x);
                float edge = 0.88 + 0.15 * (Ring(a, 1.5, Seed) - 0.5) + 0.06 * (Ring(a, 4.5, Seed + 3 + Age * 0.12) - 0.5);
                return length(p) - edge * Life + (Fbm(p * Meters * 0.8 + Seed) - 0.5) * 0.08;
            }

            float Bubble(float2 p) { return length(p) - 0.74 + saturate(Life - 0.9) * 7; } // 터지며 사라짐

            float3 Lin(float3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }

            static const float3 Deep = float3(0.20, 0.22, 0.05), Main = float3(0.45, 0.56, 0.07), Light = float3(0.66, 0.77, 0.15), Cream = float3(0.95, 0.92, 0.60);

            float4 frag(Varyings i) : SV_Target
            {
                Kind = i.shape.z; Seed = i.shape.w; Life = i.state.x; Arg = i.state.y; Age = i.state.z;
                Aspect = max(i.state.w, 0.001); Meters = max(i.meters, 0.01);
                float2 p = i.shape.xy * 1.12, q = p * Meters;   // AcidFx.Quad가 같은 만큼 키워 둠 (가장자리가 잘리지 않을 여유)
                float r = length(p);

                if (Kind > 3.5 && Kind < 4.5) // 김
                {
                    float n = Fbm(float2(p.x * 1.5, p.y * 1.3 - Age * 0.7) + Seed * 5);
                    float haze = smoothstep(1, 0.05, r) * smoothstep(0.35, 0.85, n) * sin(3.14159 * sqrt(saturate(Life))) * 0.26;
                    return float4(Lin(float3(0.72, 0.76, 0.52)) * haze, haze);
                }

                // 모양 d · 안쪽 깊이 inner · 붓결 bristle · 밝기 lit
                float d, thick, rag = 0.13, bristle, lit;
                bool puddle = Kind > 2.5 && Kind < 3.5;
                if (Kind < 0.5)      { d = Drop(p);   thick = 0.62; bristle = 0.3 + 0.4 * Noise(p * 1.5 + Seed); }
                else if (Kind < 1.5) // 나는 쪽으로 난 붓결
                {
                    float2 s = float2(p.x * Aspect * 1.1 + Age * 3, p.y * 9);
                    d = Ball(p); thick = 0.62; bristle = Noise(s + Seed * 9) * 0.6 + Noise(s * float2(2, 2.8) + 3) * 0.4;
                }
                else if (Kind < 2.5) // 가운데에서 바깥으로
                {
                    float2 u = p / max(r, 1e-3);
                    d = Burst(p); thick = 0.2; bristle = Noise(u * 5 + r * 5 + Seed * 9) * 0.6 + Noise(u * 13 + r * 11 + 4) * 0.4;
                }
                else if (puddle) // 한쪽으로 길게 쓸어 바른 붓결이 천천히 흐름
                {
                    float2 e = float2(q.x * 0.927 + q.y * 0.375, -q.x * 0.375 + q.y * 0.927) + (Fbm(q * 0.35 + Seed) - 0.5) * 1.2;
                    d = Puddle(p); thick = 0.3; rag = 0.05;
                    bristle = Noise(float2(e.x * 0.55 + Age * 0.1, e.y * 3.4) + Seed) * 0.55 + Noise(float2(e.x * 1.1, e.y * 9) + 5) * 0.45;
                }
                else { d = Bubble(p); thick = 0.62; bristle = 0.5; }

                float inner = saturate(-d / thick), soft = fwidth(d) + 0.008;
                if (Kind < 1.5) lit = saturate(0.25 + inner * 0.45 + dot(float2(-Arg, 1) * 0.35, p));   // 위쪽이 밝음 (Arg = 나는 방향이 위를 보는 정도)
                else lit = 0.25 + inner * 0.5;

                float v = saturate(lit * 0.75 + (bristle - 0.5) * 0.75 + 0.1);
                float3 color = lerp(Deep, Main, smoothstep(0.16, 0.40, v));
                color = lerp(color, Light, smoothstep(0.50, 0.62, v));
                color = lerp(color, Cream, smoothstep(0.76, 0.82, v));
                if (puddle)
                {
                    // 넓은 면이라 얼룩져 보이지 않게: 고르게 깔고 가장자리만 짙게, 붓 자국은 옅게, 젖은 빛은 가는 획 몇 가닥만
                    float sweep = Fbm(q * 0.3 + float2(Age * 0.06, Seed));
                    color = lerp(Deep, lerp(Main, Light, 0.35), smoothstep(0, 0.45, inner + (bristle - 0.5) * 0.3));
                    color = lerp(color, Light, smoothstep(0.45, 0.8, bristle) * 0.45);
                    color = lerp(color, Cream, smoothstep(0.62, 0.72, bristle) * smoothstep(0.52, 0.66, sweep) * smoothstep(0.2, 0.5, inner) * 0.75);
                }

                float alpha = smoothstep(soft, -soft, d + (bristle - 0.5) * rag) * lerp(0.85, 0.96, inner);
                alpha *= lerp(1, smoothstep(0.16, 0.28, bristle), (1 - inner) * 0.7);   // 가장자리는 마른 붓처럼 갈라짐
                clip(alpha - 0.003);
                return float4(Lin(color) * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
