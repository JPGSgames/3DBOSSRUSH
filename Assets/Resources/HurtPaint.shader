// C가 맞았을 때 화면 가장자리를 쓸고 가는 붓질 (시안 C 화면 붓질). HurtStrokes가 메시와 값을 넣습니다.
// 화면 전체를 덮는 사각형이라 꼭짓점은 화면 좌표(-1~1)입니다.
// 크기 · 시간 · 색은 모두 눈으로 맞춘 임시 값입니다. 피가 떠오르지 않게 붉은색은 쓰지 않습니다.
Shader "Hidden/C/HurtPaint"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Overlay" "RenderType" = "Transparent" }
        Pass
        {
            Name "HurtPaint"
            Blend One OneMinusSrcAlpha, Zero One
            Cull Off ZWrite Off ZTest Always

            HLSLPROGRAM
            #pragma target 3.5
            #pragma editor_sync_compilation
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _Hit;   // xy 맞은 쪽(화면, 길이 1), z 지난 시간(초), w 씨앗
            float4 _Look;  // x 1 = 맞은 쪽에만 · 0 = 둘레 전체에 고르게, y 세기, z 화면 가로세로비

            struct V { float4 p : SV_POSITION; float2 at : TEXCOORD0; };

            V vert(float3 p : POSITION)
            {
                V o;
                o.p = float4(p.xy, 0.5, 1.0);
                if (_ProjectionParams.x < 0) o.p.y = -o.p.y;
                o.at = p.xy;
                return o;
            }

            float Hash(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float Noise(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                float4 n = lerp(float4(Hash(i), Hash(i + float3(0,1,0)), Hash(i + float3(0,0,1)), Hash(i + float3(0,1,1))),
                                float4(Hash(i + float3(1,0,0)), Hash(i + float3(1,1,0)), Hash(i + float3(1,0,1)), Hash(i + 1)), f.x);
                n.xy = lerp(n.xz, n.yw, f.y);
                return lerp(n.x, n.y, f.z);
            }

            float3 Linear(float3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }

            float4 frag(V i) : SV_Target
            {
                float time = _Hit.z, seed = _Hit.w;
                float2 from = _Hit.xy, q = i.at * float2(_Look.z, 1);
                float side = _Look.x > 0.5 ? smoothstep(-0.05, 0.95, dot(q / max(length(q), 1e-4), from)) : 0.5;
                float2 margin = 1 - abs(i.at);
                float edge = min(margin.x * _Look.z * 0.75, margin.y); // 0 = 가장자리
                float grow = 1 - exp(-time * 26);

                // 붓이 닿을 수 없는 안쪽(화면 대부분)은 여기서 끝냄
                [branch] if (edge > _Look.y * (0.02 + 0.567 * side) * grow + 0.12) return 0;

                // 맞은 쪽을 가로질러 비스듬히 쓸고 가는 결
                float2 along = normalize(float2(-from.y, from.x) + from * 0.28);
                float2 b = float2(dot(q, along), dot(q, float2(-along.y, along.x)));
                float hair = Noise(float3(b.x * 1.1, b.y * 26, seed)) * 0.42
                           + Noise(float3(b.x * 2.2, b.y * 64, seed + 4)) * 0.30
                           + Noise(float3(b.x * 3, b.y * 7, seed + 8)) * 0.28;
                float clump = Noise(float3(b.x * 1.6, b.y * 3, seed + 12));
                float dry = smoothstep(0.08, 0.55, time);
                float reach = _Look.y * (0.02 + 0.42 * side * (0.35 + clump)) * grow;
                float v = (reach - edge) / 0.20 + (hair - 0.5) * 1.7 - 0.25 - dry * 1.6;

                // 두꺼운 곳은 어두운 자주, 막 닿은 붓끝은 식은 살구색
                float heat = saturate(1.05 - v * 0.75 + (hair - 0.5) * 0.9) * exp(-time * 3.2);
                float3 c = lerp(Linear(float3(0.16, 0.11, 0.20)), Linear(float3(0.40, 0.29, 0.46)), smoothstep(0.05, 0.55, heat + hair * 0.25));
                c = lerp(c, Linear(float3(0.95, 0.78, 0.60)), smoothstep(0.62, 0.95, heat));
                float a = smoothstep(0, 0.45, v) * 0.8 * (1 - smoothstep(0.45, 0.75, time));
                return float4(c * a, a);
            }
            ENDHLSL
        }
    }
}
