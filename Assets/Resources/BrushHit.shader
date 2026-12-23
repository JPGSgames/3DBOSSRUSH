// 총알이 맞은 자리의 붓 불꽃 (시안 A). 저격 명중(SniperPaint)과 같은 마른 붓질 · 물감 단입니다.
// BrushHitFx가 메시와 값을 넣습니다. 재질 두 벌이 이 셰이더를 씁니다:
//  _Light 1 = 맞은 곳 둘레를 밝히고 그을리는 빛 (화면 색에 곱함), 0 = 불꽃과 물감 불티
// 크기 · 시간 · 색은 모두 눈으로 맞춘 임시 값입니다.
Shader "Hidden/C/BrushHit"
{
    Properties
    {
        _Light ("Light", Float) = 0
        _Src ("Src", Float) = 1
        _Dst ("Dst", Float) = 10
        _SrcA ("Src Alpha", Float) = 0
        _DstA ("Dst Alpha", Float) = 1
        _ZTest ("ZTest", Float) = 4
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Name "BrushHit"
            Blend [_Src] [_Dst], [_SrcA] [_DstA]
            Cull Off ZWrite Off ZTest [_ZTest]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma editor_sync_compilation
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float _Light, _Src, _Dst, _SrcA, _DstA, _ZTest;
            float4 _BhPalette[36];   // 색 묶음마다 4색: 어두운 끝 → 본색 → 밝은 색 → 가운데

            // 불꽃: a = 종이 위 자리(반지름 1) · 지난 시간 · 씨앗, b = 튀는 방향 · 한쪽으로 쏠린 정도 · 색 묶음
            // 불티: a = 폭(-1~1) · 길이(0~1) · 씨앗, b.w = -1, 색은 꼭짓점 색
            // 빛:   a = 맞은 곳(월드) · 크기, b = 지난 시간 · 씨앗 · 그을음 · 색 묶음, c.r = 밝기
            struct In { float4 p : POSITION; float4 c : COLOR; float4 a : TEXCOORD0; float4 b : TEXCOORD1; };
            struct V { float4 p : SV_POSITION; float4 c : COLOR; float4 a : TEXCOORD0; float4 b : TEXCOORD1; };
            V vert(In i)
            {
                V o;
                o.p = TransformObjectToHClip(i.p.xyz);
                o.c = i.c; o.a = i.a; o.b = i.b;
                return o;
            }

            float Hash(float3 p) { p = frac(p * float3(.1031, .1030, .0973)); p += dot(p, p.yxz + 33.33); return frac((p.x + p.y) * p.z); }
            float Noise(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + 1), f.x), f.y), f.z);
            }
            // 한 점에서 바깥으로 뻗는 붓자국
            float BrushOut(float2 q, float seed)
            {
                float r = length(q);
                float2 u = q / max(r, 1e-4);
                return Noise(float3(u * 9.75, r * 2.6 + seed)) * 0.48 + Noise(float3(u * 23.25, r * 5 + seed + 4)) * 0.30 + Noise(float3(q * 8, seed + 9)) * 0.22;
            }
            // 비스듬한 마른 붓자국
            float Brush(float2 p)
            {
                float2 q = float2(p.x * 0.927 + p.y * 0.375, -p.x * 0.375 + p.y * 0.927);
                return Noise(float3(q.x * 3, q.y * 26, 1)) * 0.45 + Noise(float3(q.x * 6, q.y * 60, 5)) * 0.33 + Noise(float3(q * 5, 9)) * 0.22;
            }
            // 밝기를 몇 단의 물감으로: 단의 경계가 붓자국을 따라 거칠게 끊김
            float Tone(float v, float steps, float brush, float width)
            {
                float x = v * steps + (brush - 0.5) * 1.25, f = floor(x);
                return saturate((f + smoothstep(0.5 - width, 0.5 + width, x - f)) / steps);
            }
            float3 Ramp(int set, float v)
            {
                float3 a = _BhPalette[set * 4].rgb, b = _BhPalette[set * 4 + 1].rgb, c = _BhPalette[set * 4 + 2].rgb, d = _BhPalette[set * 4 + 3].rgb;
                return v < 0.34 ? lerp(a, b, v / 0.34) : v < 0.68 ? lerp(b, c, (v - 0.34) / 0.34) : lerp(c, d, min(1, (v - 0.68) / 0.32));
            }

            float4 Burst(V i)
            {
                float2 q = i.a.xy, axis = i.b.xy;
                float t = i.a.z, seed = i.a.w, fan = i.b.z, r = length(q);
                if (r > 2.2) return 0;
                int set = (int)(i.b.w + 0.5);
                float2 u = q / max(r, 1e-4);
                float s1 = Noise(float3(u * 2.1, seed)), s2 = Noise(float3(u * 7, seed + 3)), s3 = Noise(float3(u * 17, seed + 6));
                // 끝이 제각각인 붓질: 둥근 공으로 보이지 않게
                float reach = 0.24 + 0.86 * s1 * s1 * (0.4 + s2) + 0.26 * s2 + 0.42 * s2 * s3;
                reach *= lerp(1, 0.22 + 1.15 * smoothstep(-0.3, 0.95, dot(u, axis)), fan) * lerp(1.18, 1.05, fan) * (0.62 + 0.5 * (1 - exp(-t * 34)));
                float b = BrushOut(q * 1.25, seed), x = r / reach;
                // 붓이 뿌리부터 떨어져 나가며 사라짐
                float tail = smoothstep(0.02, 0.23, t) * (0.72 + 0.5 * s2);
                float a = smoothstep(0, 0.10, (1 - x) * 1.1 + (b - 0.52) * 1.15 - 0.10 - smoothstep(0.08, 0.30, t) * 0.45)
                        * smoothstep(-0.02, 0.10, x - tail + (b - 0.5) * 0.5 + 0.12 * step(t, 0.02));
                float heat = (1 - x) * 1.05 + 0.34 * exp(-t * 20) - 0.30 * smoothstep(0.02, 0.16, t);
                float3 c = Ramp(set, saturate(lerp(heat, Tone(heat, 4, b, 0.22), 0.6))) * (0.80 + 0.42 * b);
                float core = exp(-r * r * 70) * exp(-t * 45);
                c = lerp(c, _BhPalette[set * 4 + 3].rgb * 1.25, core);
                a = max(a, core);
                return float4(c * a, a);
            }

            float4 Dab(V i)
            {
                float x = i.a.x, y = saturate(i.a.y), seed = i.a.z;
                float w = sin(3.1416 * pow(y, 1.7)), dry = Noise(float3(x * 3 + seed, y * 2.2, seed));
                float a = smoothstep(0.16, 0, abs(x) - w * 0.85) * smoothstep(0.16, 0.38, dry + y * 0.45) * i.c.a;
                return float4(i.c.rgb * a, a);
            }

            float RawDepth(float2 uv)
            {
                float depth = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                #endif
                return depth;
            }
            // 바닥 턱이나 몸에 걸리는 곳이 칼로 자른 듯 끊기지 않게
            float Soft(V i) { return saturate((LinearEyeDepth(SampleSceneDepth(i.p.xy / _ScaledScreenParams.xy), _ZBufferParams) - i.p.w) * 2.5); }

            // 화면 색에 곱하는 값의 절반 (블렌드가 두 배로 곱함: HDR이 아닌 화면은 1을 넘는 값을 자르므로). 맞은 곳에서 실제로 가까운 면만 물들임 (뒤쪽 풍경이나 앞의 C는 그대로)
            float4 Spill(V i)
            {
                float2 uv = i.p.xy / _ScaledScreenParams.xy;
                float3 d = (ComputeWorldSpacePosition(uv, RawDepth(uv), UNITY_MATRIX_I_VP) - i.a.xyz) / i.a.w;
                float r = length(d), t = i.b.x, seed = i.b.y;
                if (r > 2.6) return 0.5;
                int set = (int)(i.b.w + 0.5);
                float2 q = float2(dot(d, UNITY_MATRIX_V[0].xyz), dot(d, UNITY_MATRIX_V[1].xyz));
                float b = Noise(float3(q * 3.2, seed)) * 0.6 + Brush(q * 0.8) * 0.4;
                float light = 4.2 * i.c.r * exp(-t * 17) * (0.62 + 0.76 * b) / (1 + r * r * 1.3) * smoothstep(2.6, 1.4, r);
                float3 m = 1 + _BhPalette[set * 4 + 2].rgb * light;
                float burn = smoothstep(1.05, 0.1, r + (b - 0.5) * 1.3) * i.b.z * smoothstep(0.02, 0.07, t) * (1 - smoothstep(0.22, 0.62, t + (b - 0.5) * 0.35));
                return float4(0.5 * m * lerp(1, lerp(float3(0.42, 0.36, 0.42), _BhPalette[set * 4 + 1].rgb * 1.1 + 0.12, 0.35), burn * 0.85), 1);
            }

            float4 frag(V i) : SV_Target
            {
                UNITY_BRANCH if (_Light > 0.5) return Spill(i);
                UNITY_BRANCH if (i.b.w < -0.5) return Dab(i) * Soft(i);
                return Burst(i) * Soft(i);
            }
            ENDHLSL
        }
    }
}
