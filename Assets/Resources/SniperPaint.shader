// 저격 한 발의 빛 · 불꽃 · 고리 · 먼지 · 불티와 조준경 렌즈를 신전 벽과 같은 마른 붓자국으로 그립니다 (docs/intent/sniper-climax.md, 시안 I "그림 위주").
// SniperPaintScreen(화면 패스)이 순서대로 부르고, 값은 SniperPaintFx가 넣습니다. 저격이 화면에 없을 때는 돌지 않습니다.
// 색 · 크기 · 단 수는 모두 눈으로 맞춘 임시 값입니다.
Shader "Hidden/C/SniperPaint"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma editor_sync_compilation   // 에디터에서 처음 겨눌 때 셰이더가 준비되기 전 빈 화면이 나오지 않게
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

    float4x4 _SpVP;
    float3 _SpCam, _SpFwd, _SpRt, _SpUp;
    float4 _SpSize;      // 화면 너비 · 높이, 그 역수
    float4 _SpTan;       // xy: 시야각 절반의 탄젠트, z: 화면 비율

    float Hash(float3 p) { p = frac(p * float3(.1031, .1030, .0973)); p += dot(p, p.yxz + 33.33); return frac((p.x + p.y) * p.z); }
    float Noise(float3 p)
    {
        float3 i = floor(p), f = frac(p);
        f = f * f * (3 - 2 * f);
        return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                    lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + 1), f.x), f.y), f.z);
    }
    float Fbm(float3 p, int octaves)
    {
        float a = 0.5, s = 0, w = 0;
        [loop] for (int i = 0; i < octaves; i++) { s += a * Noise(p); w += a; p = p * 2.13 + 17.1; a *= 0.5; }
        return s / w;
    }

    float SceneZ(float2 uv) { return min(LinearEyeDepth(SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_PointClamp, uv, 0).r, _ZBufferParams), 200); }
    float3 RayAt(float2 uv) { float2 n = uv * 2 - 1; return _SpFwd + _SpRt * n.x * _SpTan.x + _SpUp * n.y * _SpTan.y; }
    float3 WorldAt(float2 uv) { return _SpCam + RayAt(uv) * SceneZ(uv); }

    // 메시로 그리는 불티 · 고리
    struct MeshIn { float4 p : POSITION; float4 c : COLOR; float4 u : TEXCOORD0; float4 u1 : TEXCOORD1; };
    struct MeshOut { float4 p : SV_POSITION; float4 c : COLOR; float4 u : TEXCOORD0; float4 u1 : TEXCOORD1; float z : TEXCOORD2; };
    MeshOut MeshVert(MeshIn i)
    {
        MeshOut o;
        o.p = mul(_SpVP, float4(i.p.xyz, 1));
        o.z = dot(i.p.xyz - _SpCam, _SpFwd);
        o.c = i.c; o.u = i.u; o.u1 = i.u1;
        return o;
    }
    float Behind(MeshOut i, float soft, float bias) { return saturate((SceneZ(i.p.xy * _SpSize.zw) - i.z) * soft + bias); }

    // 배경 벽과 같은 비스듬한 마른 붓자국
    float Brush(float2 p)
    {
        float2 q = float2(p.x * 0.927 + p.y * 0.375, -p.x * 0.375 + p.y * 0.927) * 0.72;
        return Noise(float3(q.x * 62, q.y * 7.5, 1)) * 0.45 + Noise(float3(q.x * 150, q.y * 14, 5)) * 0.33 + Noise(float3(q * 9, 9)) * 0.22;
    }
    // 한 점에서 바깥으로 뻗는 붓자국
    float BrushOut(float2 q, float seed)
    {
        float r = length(q);
        float2 u = q / max(r, 1e-4);
        return Noise(float3(u * 9.75, r * 2.6 + seed)) * 0.48 + Noise(float3(u * 23.25, r * 5 + seed + 4)) * 0.30 + Noise(float3(q * 8, seed + 9)) * 0.22;
    }
    // 밝기를 몇 단의 물감으로: 단의 경계가 붓자국을 따라 거칠게 끊김
    float Tone(float v, float steps, float brush, float width)
    {
        float x = v * steps + (brush - 0.5) * 1.25, f = floor(x);
        return saturate((f + smoothstep(0.5 - width, 0.5 + width, x - f)) / steps);
    }
    float Lum(float3 c) { return dot(c, float3(0.35, 0.5, 0.15)); }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass // 0 빛나는 것: 불티의 번짐, 조준경 안의 먼지
        {
            Name "Glow"
            Blend One One
            HLSLPROGRAM
            #pragma vertex MeshVert
            #pragma fragment f
            float4 f(MeshOut i) : SV_Target
            {
                float a = exp(-i.u.x * i.u.x * 5) * smoothstep(0, 0.25, i.u.y) * smoothstep(1, 0.75, i.u.y);
                return float4(i.c.rgb * a * Behind(i, 4, 0.5), 0);
            }
            ENDHLSL
        }

        Pass // 1 소닉붐 고리: xy = 공기 일그러짐, z = 마른 붓선, w = 안쪽 그늘
        {
            Name "Rings"
            Blend One One
            HLSLPROGRAM
            #pragma vertex MeshVert
            #pragma fragment f
            float4 f(MeshOut i) : SV_Target
            {
                float x = i.u.x;
                float dry = Noise(float3(x * 8 + i.u.y * 0.4, i.u.y * 0.9, i.u.z * 0.9)) * 0.62 + Noise(float3(x * 19, i.u.y * 1.7, i.u.z * 1.7 + 7)) * 0.38;
                float dl = (x - 0.22) * 6.2, ds = (x + 0.25) * 3.5;
                float stroke = exp(-dl * dl) * smoothstep(0.50, 0.64, dry + 0.12 * i.u1.z);
                return float4(i.u1.xy * (x * 2.6) * exp(-x * x * 5.5), stroke * i.u1.z * 1.25, exp(-ds * ds) * i.u1.z * 0.6) * Behind(i, 3, 0);
            }
            ENDHLSL
        }

        Pass // 2 물감 불티: 짧고 굵은 붓자국을 덮어 바름
        {
            Name "Dabs"
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex MeshVert
            #pragma fragment f
            float4 f(MeshOut i) : SV_Target
            {
                float x = i.u.x, y = i.u.y;
                float w = sin(3.1416 * pow(saturate(y), 1.7));
                float dry = Noise(float3(x * 3 + i.u.z, y * 2.2, i.u.z));
                float a = smoothstep(0.14, 0, abs(x) - w * 0.85) * smoothstep(0.18, 0.34, dry + y * 0.45) * Behind(i, 4, 0.5) * i.c.a;
                return float4(i.c.rgb * a, a);
            }
            ENDHLSL
        }

        Pass // 3 먼지와 연기의 양 (작은 해상도). 물감 단은 합성에서 원래 해상도로 나눔
        {
            Name "Dust"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment f
            float3 _SpMuzzle, _SpEnd, _SpFeet, _SpShotDir, _SpL1, _SpL2;
            float4 _SpDust, _SpPuffA, _SpPuffB; // x: 반지름, y: 높이 · 흐름, z: 짙기, w: 씨앗
            float _SpFloor, _SpNow;

            float3 Smoke(float3 p, float3 base)
            {
                float3 a = p - _SpMuzzle, b = p - _SpEnd;
                return base * (0.75 + 0.5 * saturate((p.y - _SpFloor) / 3)) + (_SpL1 / (dot(a, a) + 1.5) + _SpL2 / (dot(b, b) + 1.5)) * 0.16;
            }
            // 돌려주는 값: x = 가린 정도, y = 밝기
            float2 Floor(float3 rd, float t0, float t1, float j)
            {
                if (t1 <= t0) return 0;
                const int N = 18;
                float dt = (t1 - t0) / N, T = 1, front = _SpDust.x;
                float3 acc = 0;
                [loop] for (int i = 0; i < N; i++)
                {
                    float3 p = _SpCam + rd * (t0 + (i + j) * dt);
                    float2 o = p.xz - _SpFeet.xz;
                    float r = length(o), y = p.y - _SpFloor;
                    float prof = smoothstep(front + 0.3, front - 0.9, r) * smoothstep(front - 7.5 - front * 0.25, front - 0.4, r);
                    if (prof < 0.004) continue;
                    float2 u = o / max(r, 1e-3);
                    float high = _SpDust.y * (0.20 + 0.80 * smoothstep(front - 5, front, r)) * (0.25 + 1.5 * pow(Noise(float3(p.xz * 0.42 - u * front * 0.25, _SpDust.w)), 1.4));
                    float body = saturate(1 - y / high);
                    if (body <= 0) continue;
                    float n = Fbm(float3(p.xz * 0.75 - u * front * 0.42, y * 0.9 - _SpNow * 0.9) + _SpDust.w, 3);
                    float d = prof * body * smoothstep(0.44, 0.72, n + 0.14 * body) * _SpDust.z;
                    if (d < 0.002) continue;
                    float up = Fbm(float3((p.xz + float2(0.5, 0.35)) * 0.75 - u * front * 0.42, (y + 0.6) * 0.9 - _SpNow * 0.9) + _SpDust.w, 2);
                    float a = 1 - exp(-d * dt);
                    acc += T * a * clamp(0.80 + 3.4 * (n - up), 0.28, 1.65) * Smoke(p, float3(0.40, 0.33, 0.33));
                    T *= 1 - a;
                    if (T < 0.03) break;
                }
                return float2(1 - T, Lum(acc));
            }
            float2 Puff(float3 rd, float dist, float3 c, float4 P, float j)
            {
                float3 q = _SpCam - c;
                float b = dot(q, rd), h = b * b - dot(q, q) + P.x * P.x * 1.7;
                if (P.z <= 0.001 || h <= 0) return 0;
                h = sqrt(h);
                float t0 = max(0.3, -b - h), t1 = min(dist, -b + h);
                if (t1 <= t0) return 0;
                const int N = 12;
                float dt = (t1 - t0) / N, T = 1;
                float3 acc = 0;
                [loop] for (int i = 0; i < N; i++)
                {
                    float3 p = _SpCam + rd * (t0 + (i + j) * dt), o = p - c;
                    float n = Fbm(o * (2.85 / P.x) - normalize(o + 1e-4) * P.y + P.w, 3);
                    float d = smoothstep(1.0, 0.25, length(o) / P.x + (0.5 - n) * 1.5) * P.z;
                    if (d < 0.002) continue;
                    float a = 1 - exp(-d * dt);
                    acc += T * a * Smoke(p, float3(0.26, 0.20, 0.215));
                    T *= 1 - a;
                    if (T < 0.03) break;
                }
                return float2(1 - T, Lum(acc));
            }

            struct Out { float4 puffs : SV_Target0; float4 floorDust : SV_Target1; };
            Out f(Varyings i)
            {
                float2 uv = i.texcoord;
                float3 ray = RayAt(uv);
                float len = length(ray), dist = SceneZ(uv) * len;
                float3 rd = ray / len;
                float j = frac(52.9829189 * frac(dot(i.positionCS.xy, float2(0.06711056, 0.00583715))));
                Out o = (Out)0;
                o.puffs = float4(Puff(rd, dist, _SpEnd, _SpPuffB, j), Puff(rd, dist, _SpMuzzle + _SpShotDir * _SpPuffA.x * 0.8, _SpPuffA, j));
                if (_SpDust.z > 0.001)
                {
                    float y = abs(rd.y) < 1e-4 ? 1e-4 : rd.y;
                    float ta = (_SpFloor - _SpCam.y) / y, tb = (_SpFloor + _SpDust.y * 1.75 - _SpCam.y) / y;
                    // 먼지가 있는 둥근 띠 안만 걸음 (카메라에서 띠 끝까지)
                    float far = min(min(dist, 60), length(_SpCam.xz - _SpFeet.xz) + _SpDust.x + 1);
                    o.floorDust.xy = Floor(rd, max(0.5, min(ta, tb)), min(far, max(ta, tb)), j);
                }
                return o;
            }
            ENDHLSL
        }

        Pass // 4 번짐 (가로)
        {
            Name "BlurX"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment f
            float4 f(Varyings i) : SV_Target
            {
                float3 s = 0; float w = 0;
                [unroll] for (int k = -4; k <= 4; k++) { float g = exp(-k * k / 7.0); s += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, i.texcoord + float2(_BlitTexture_TexelSize.x * k * 1.6, 0), 0).rgb * g; w += g; }
                return float4(s / w, 1);
            }
            ENDHLSL
        }

        Pass // 5 번짐 (세로)
        {
            Name "BlurY"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment f
            float4 f(Varyings i) : SV_Target
            {
                float3 s = 0; float w = 0;
                [unroll] for (int k = -4; k <= 4; k++) { float g = exp(-k * k / 7.0); s += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, i.texcoord + float2(0, _BlitTexture_TexelSize.y * k * 1.6), 0).rgb * g; w += g; }
                return float4(s / w, 1);
            }
            ENDHLSL
        }

        Pass // 6 먼지 고르기: 1/4 크기 계산의 낟알을 뭉갬
        {
            Name "DustSoft"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment f
            TEXTURE2D_X(_SpPuffRaw); TEXTURE2D_X(_SpFloorRaw);
            struct Out { float4 puffs : SV_Target0; float4 floorDust : SV_Target1; };
            Out f(Varyings i)
            {
                float2 e = 4.0 * _SpSize.zw;
                Out o = (Out)0;
                [unroll] for (int y = -1; y <= 1; y++)
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        float w = (2 - abs(x)) * (2 - abs(y)) / 16.0;
                        float2 uv = i.texcoord + float2(x, y) * e * 1.5;
                        o.puffs += SAMPLE_TEXTURE2D_X_LOD(_SpPuffRaw, sampler_LinearClamp, uv, 0) * w;
                        o.floorDust += SAMPLE_TEXTURE2D_X_LOD(_SpFloorRaw, sampler_LinearClamp, uv, 0) * w;
                    }
                return o;
            }
            ENDHLSL
        }

        Pass // 7 합성
        {
            Name "Compose"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            #pragma multi_compile_local_fragment _ _SP_SHOT

            TEXTURE2D_X(_SpGlowTex); TEXTURE2D_X(_SpRingTex); TEXTURE2D_X(_SpDabTex);
            TEXTURE2D_X(_SpPuffTex); TEXTURE2D_X(_SpFloorTex); TEXTURE2D_X(_SpBlur1); TEXTURE2D_X(_SpBlur2);
            float3 _SpMuzzle, _SpEnd, _SpShotDir, _SpHitN, _SpL1, _SpL2;
            float4 _SpScope;      // x: 반지름(화면 높이 비율), y: 바깥 어두움, z: 눈 대는 순간의 어두움, w: 렌즈가 열린 정도
            float4 _SpSight;      // x: 준비됨, y: 준비된 뒤 지난 시간, z: 남은 조준 시간
            float4 _SpDraw;       // x: 조여 오는 정도, y: 켜진 칸 (0~6), z: 방금 켜진 칸의 번쩍임, w: 칸의 진하기
            float4 _SpHitPos, _SpMuzzlePos; // xy: 화면 자리, z: 깊이
            float4 _SpGas;        // xy: 총구가 향하는 화면 방향, z: 크기, w: 세기
            float4 _SpHitFire;    // x: 세기, y: 크기, z: 흐름
            float _SpGasSeed, _SpExpo;
            float _SpInk;         // 1: 색 대신 고리 · 불꽃 · 불티가 덮은 정도만 냄 (처치 실루엣이 먹으로 칠하는 데 씀)

            #define TEX(t, uv) SAMPLE_TEXTURE2D_X_LOD(t, sampler_LinearClamp, uv, 0)

            // 1/4 크기로 계산한 먼지를 부드럽게 키움 (계단이 보이지 않게 네 곳을 섞음)
            float4 Soft(TEXTURE2D_X(t), float2 uv)
            {
                float2 e = 4.0 * _SpSize.zw;
                return (TEX(t, uv + e) + TEX(t, uv - e) + TEX(t, uv + float2(e.x, -e.y)) + TEX(t, uv + float2(-e.x, e.y))) * 0.25;
            }

            float Aa(float d) { return saturate(0.5 - d * _SpSize.y); }
            float Box(float2 p, float2 c, float2 h) { float2 d = abs(p - c) - h; return max(d.x, d.y); }
            float3 Fire(float v)   // 진홍 → 주황 → 크림
            {
                float3 a = float3(0.27, 0.012, 0.045), b = float3(0.70, 0.060, 0.040), c = float3(1.0, 0.36, 0.085), d = float3(1.0, 0.86, 0.58);
                return v < 0.34 ? lerp(a, b, v / 0.34) : v < 0.68 ? lerp(b, c, (v - 0.34) / 0.34) : lerp(c, d, (v - 0.68) / 0.32);
            }
            float3 Normal(float2 uv, float3 p)
            {
                float2 e = 1.5 * _SpSize.zw;
                float3 a = WorldAt(uv + float2(e.x, 0)) - p, a2 = p - WorldAt(uv - float2(e.x, 0));
                float3 b = WorldAt(uv + float2(0, e.y)) - p, b2 = p - WorldAt(uv - float2(0, e.y));
                a = dot(a, a) < dot(a2, a2) ? a : a2;
                b = dot(b, b) < dot(b2, b2) ? b : b2;
                return normalize(cross(b, a));
            }
            // 화면 깊이로 따라가는 그림자
            float Shadow(float3 p, float3 n, float3 L, float j)
            {
                float3 d = L - p;
                [loop] for (int i = 0; i < 8; i++)
                {
                    float3 v = p + n * 0.06 + d * ((i + j) / 8.0 * 0.92 + 0.03) - _SpCam;
                    float z = dot(v, _SpFwd);
                    if (z < 0.3) break;
                    float2 uv = float2(dot(v, _SpRt) / (z * _SpTan.x), dot(v, _SpUp) / (z * _SpTan.y)) * 0.5 + 0.5;
                    if (any(uv < 0) || any(uv > 1)) break;
                    float s = SceneZ(uv);
                    if (s < z - 0.12 && s > z - 1.6) return 0.25;
                }
                return 1;
            }
            float3 Lit(float3 p, float3 n, float3 L, float3 c, float j)
            {
                float3 d = L - p;
                float r2 = dot(d, d);
                c *= saturate(dot(n, d / sqrt(r2)) * 0.85 + 0.15) / (r2 + 1.2);
                return Lum(c) > 0.02 ? c * Shadow(p, n, L, j) : c;
            }
            // 점광원이 공기 중 먼지를 밝히는 양 (시선을 따라 적분)
            float Scatter(float3 rd, float d, float3 L)
            {
                float3 q = _SpCam - L;
                float b = dot(rd, q), s = 1 / sqrt(max(dot(q, q) - b * b, 0.012));
                return s * (atan((d + b) * s) - atan(b * s));
            }
            // 총구 불꽃: 앞으로 뿜는 가스 + 양옆으로 새는 가스
            float Gas(float2 q, float seed)
            {
                float r = length(q);
                float3 s = float3(q * 7.5, seed);
                float2 w = q + (float2(Fbm(s, 3), Fbm(s + 31.7, 3)) - 0.5) * r * 0.95;
                float e = w.y / (0.018 + 0.20 * max(w.x, 0));
                float I = 0.0016 / (r * r + 0.0007) + 5 * exp(-e * e) * smoothstep(-0.01, 0.03, w.x) * exp(-max(w.x, 0) / 0.105);
                [unroll] for (int k = -1; k <= 1; k += 2)
                {
                    float c = cos(k * 1.22), n = sin(k * 1.22);
                    float2 z = float2(c * w.x + n * w.y, -n * w.x + c * w.y);
                    e = z.y / (0.010 + 0.16 * max(z.x, 0));
                    I += 2.2 * exp(-e * e) * smoothstep(-0.01, 0.02, z.x) * exp(-max(z.x, 0) / 0.062);
                }
                return I * (0.15 + 1.5 * pow(Fbm(float3(q * 14, seed + 5), 3), 1.5));
            }
            float3 Heat(float I) { return float3(1.0, 0.46, 0.15) * I + float3(0.7, 0.72, 0.75) * I * I * 0.35; }
            // 먼지: 배경과 같은 모브 · 황토 두 톤의 붓자국
            void Paint(inout float3 col, float2 dust, float brush)
            {
                if (dust.x < 0.02) return;
                float l = dust.y / max(dust.x, 1e-3);
                float cover = Tone(dust.x * 1.12, 3, brush, 0.13) * 0.94 * smoothstep(0.12, 0.34, dust.x + (brush - 0.5) * 0.3);
                float3 c = lerp(float3(0.150, 0.070, 0.150), float3(0.585, 0.430, 0.360), Tone(saturate(l * 1.75), 3, 1 - brush, 0.13));
                col = lerp(col, lerp(c, float3(1.0, 0.80, 0.56), saturate(l - 0.75)) * _SpExpo, cover);
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord, p2 = float2((uv.x - 0.5) * _SpTan.z, uv.y - 0.5), suv = uv;
                float j = frac(52.9829189 * frac(dot(i.positionCS.xy, float2(0.06711056, 0.00583715))));
                float brush = Brush(p2);
                float4 ring = 0;
                #if _SP_SHOT
                    ring = TEX(_SpRingTex, uv);
                    float2 rim = min(uv, 1 - uv);   // 화면 끝에서는 일그러뜨리지 않음 (끝 픽셀이 늘어나 보임)
                    suv += ring.xy * smoothstep(0, 0.14, min(rim.x, rim.y));
                #endif

                float3 col;
                bool scope = _SpScope.x > 0;
                float k = length(p2) / max(_SpScope.x, 1e-3);
                float soft = scope ? smoothstep(0.35, 1.0, k) * _SpScope.w * 0.25 : 0;
                if (soft > 0.004)
                {   // 렌즈: 가장자리로 갈수록 흐리고 색이 살짝 갈라짐
                    float2 dir = float2(p2.x / _SpTan.z, p2.y) * soft;
                    col = 0;
                    [unroll] for (int a = 0; a < 6; a++)
                    {
                        float an = a * 2.4 + j * 6.28;
                        float2 b = suv - dir * 0.055 * soft + float2(cos(an) / _SpTan.z, sin(an)) * sqrt((a + 0.5) / 6) * 0.0085 * soft;
                        col += float3(TEX(_BlitTexture, b - dir * 0.016).r, TEX(_BlitTexture, b).g, TEX(_BlitTexture, b + dir * 0.016).b);
                    }
                    col /= 6;
                }
                else col = TEX(_BlitTexture, suv).rgb;
                float3 albedo = col;
                col *= _SpExpo;

                float3 hdr = 0;
                #if _SP_SHOT
                {
                    float z = SceneZ(suv);
                    float3 ray = RayAt(suv);
                    float len = length(ray), dist = z * len;
                    float3 P = _SpCam + ray * z, rd = ray / len;
                    float3 L1 = _SpMuzzle + _SpShotDir * 0.5, L2 = _SpEnd + _SpHitN * 0.9;
                    if (_SpL1.r + _SpL2.r > 0.5)
                    {
                        // 섬광이 비춘 벽 · 바닥 · 몸: 밝기를 세 단으로 나눠 칠함
                        // 빛이 거의 닿지 않는 곳은 건너뛰고, 꺼질 때 붓자국이 한꺼번에 사라지지 않게 서서히 줄임
                        float reach = Lum(_SpL1 / (dot(L1 - P, L1 - P) + 1.2) + _SpL2 / (dot(L2 - P, L2 - P) + 1.2));
                        [branch] if (reach > 0.03)
                        {
                            float3 n = Normal(suv, P), add = 0;
                            [branch] if (_SpL1.r > 0.1) add += Lit(P, n, L1, _SpL1, brush);
                            [branch] if (_SpL2.r > 0.1) add += Lit(P, n, L2, _SpL2, brush);
                            float q = Tone(1 - exp(-Lum(add) * 0.85), 3, brush, 0.16);
                            col += albedo * 0.95 * lerp(float3(0.95, 0.42, 0.40), float3(1.0, 0.80, 0.56), q) * (-log(1 - min(q, 0.93)) * 1.35) * smoothstep(0.03, 0.18, reach);
                        }
                        hdr += 0.2 * (_SpL1 * 0.0011 * Scatter(rd, dist, L1) + _SpL2 * 0.00042 * Scatter(rd, dist, L2));
                    }

                    float stroke = smoothstep(0.10, 0.24, ring.z - 0.22 * (1 - brush));
                    float4 puffs = Soft(_SpPuffTex, uv);
                    Paint(col, puffs.xy, brush);
                    Paint(col, Soft(_SpFloorTex, uv).xy, brush);
                    Paint(col, puffs.zw, brush);

                    float3 fire = 0;
                    float2 qm = float2((uv.x - _SpMuzzlePos.x) * _SpTan.z, uv.y - _SpMuzzlePos.y);
                    float2 qh = float2((uv.x - _SpHitPos.x) * _SpTan.z, uv.y - _SpHitPos.y);
                    [branch] if (_SpGas.w > 0.004)
                    {
                        float2 g = float2(dot(qm, _SpGas.xy), dot(qm, float2(-_SpGas.y, _SpGas.x))) / _SpGas.z;
                        [branch] if (dot(g, g) < 1.2) fire += Heat(Gas(g, _SpGasSeed) * _SpGas.w) * smoothstep(-0.25, 0.1, SceneZ(uv) - _SpMuzzlePos.z);
                    }
                    [branch] if (_SpHitFire.x > 0.004)
                    {
                        float2 q = qh / _SpHitFire.y;
                        float r = length(q);
                        // 가장 밝을 때의 값으로도 안 보일 만큼 먼 곳은 건너뜀
                        [branch] if ((0.0045 / (r * r + 0.0016) + 5.2 * exp(-r / 0.375)) * _SpHitFire.x > 0.012)
                        {
                            float2 cs = q / max(r, 1e-4);
                            float spoke = pow(Noise(float3(cs.x * 2.7 + cs.y * 1.1 + 5.37, cs.y * 2.7 - cs.x * 1.1 + 8.71, _SpHitFire.z)), 2.6) * 2.3 + 0.18;
                            float I = 0.0045 / (r * r + 0.0016) + 3.2 * exp(-r / (0.05 + 0.13 * spoke)) * (0.3 + 1.3 * Fbm(float3(q * 9, _SpHitFire.z + 3), 3));
                            fire += Heat(I * _SpHitFire.x) * smoothstep(-1.5, 0.0, SceneZ(uv) - _SpHitPos.z + 1.0);
                        }
                    }

                    // 고리: 안쪽은 보랏빛 그늘, 선은 마른 붓
                    col = lerp(col, col * float3(0.60, 0.45, 0.70), saturate(ring.w * 1.6) * step(0.5, brush + ring.w * 0.4) * 0.8);
                    col = lerp(col, float3(0.66, 0.46, 0.42), stroke * 0.62);

                    hdr += fire * 0.05 + (TEX(_SpBlur1, uv).rgb * 0.55 + TEX(_SpBlur2, uv).rgb * 0.95) * 0.28;
                    col = 1 - (1 - saturate(col)) * exp(-hdr);

                    // 불꽃: 진홍 · 주황 · 크림을 겹쳐 바르고 바깥은 마른 붓처럼 끊김
                    float v = 1 - exp(-Lum(fire) * 0.62), burn = 0;
                    [branch] if (v > 0.01)
                    {
                        float near = _SpHitFire.x > 0.001 ? smoothstep(0.75, 1.5, length(qm) / max(length(qh), 1e-3) * 1.2) : 0;
                        float b = lerp(near < 1 ? BrushOut(qm, 17) : 0, near > 0 ? BrushOut(qh, 3) : 0, near);
                        float q = Tone(v * 0.97, 3, b * 1.25 - 0.12, 0.09);
                        burn = smoothstep(0.03, 0.30, q);
                        col = lerp(col, Fire(q), burn * lerp(0.72, 1.0, q));
                    }
                    float4 dab = TEX(_SpDabTex, uv);
                    if (_SpInk > 0.5) return max(max(stroke, burn), max(saturate(dab.a), smoothstep(0.10, 0.35, Lum(TEX(_SpGlowTex, uv).rgb))));
                    col = col * (1 - saturate(dab.a)) + dab.rgb;
                }
                #else
                    col = 1 - (1 - saturate(col)) * exp(-(TEX(_SpGlowTex, uv).rgb + TEX(_SpBlur1, uv).rgb * 0.3) * 0.5);
                #endif

                if (scope)
                {
                    float R = _SpScope.x, open = _SpScope.w;
                    float dark = smoothstep(0.50, 1.0, k);
                    col *= 1 - 0.88 * dark * dark * open;
                    // 유리에 맺힌 빛: 왼쪽 위의 마른 붓선 하나
                    float2 g = p2 / R;
                    float e = (length(g - float2(0.16, -0.10)) - 1.02) / 0.035;
                    float shine = exp(-e * e) * saturate(dot(normalize(g + 1e-4), normalize(float2(-0.7, 0.72)))) * step(k, 0.985);
                    col += float3(0.34, 0.22, 0.24) * smoothstep(0.42, 0.60, shine * 0.8 + brush * 0.35) * 0.30 * open;
                    // 바깥의 검은 판과 진홍 테
                    float rimD = (k - 1) / 0.011;
                    col = lerp(col, float3(0.0015, 0.0012, 0.0018) + float3(0.30, 0.012, 0.045) * exp(-rimD * rimD) * open * (lerp(0.4, 1, _SpSight.x) + 1.6 * _SpSight.x * exp(-_SpSight.y * 7)), smoothstep(0.965, 0.995, k) * _SpScope.y);
                    col *= 1 - _SpScope.z * step(k, 1);
                    // 준비될 때까지의 고조: 가장자리에서 붓자국이 조여 오고, 테두리가 여섯 칸으로 하나씩 켜짐 (가운데는 가리지 않음)
                    [branch] if (k > 0.66 && k < 1.02 && _SpDraw.y > 0)
                    {
                        float edge = saturate((k - lerp(1.0, 0.70, _SpDraw.x)) / 0.30);
                        float stroke = smoothstep(0.50, 0.60, Noise(float3(normalize(g + 1e-4) * 34, k * 1.7 + 23)) * 0.42 + brush * 0.34 + edge * 0.42) * smoothstep(0, 0.25, edge);
                        col = lerp(col, float3(0.23, 0.010, 0.036), stroke * 0.8 * _SpDraw.x * step(k, 0.99));
                        float turn = frac(atan2(p2.x, p2.y) / 6.2831853) * 6, cell = floor(turn), f = turn - cell;
                        float lit = step(cell + 0.5, _SpDraw.y), fresh = step(_SpDraw.y - 1.5, cell) * _SpDraw.z;
                        float band = (k - 0.972) / (0.014 + 0.012 * fresh);
                        float ink = smoothstep(0.36, 0.56, exp(-band * band) + (brush - 0.5) * 0.55) * smoothstep(0.02, 0.05, min(f, 1 - f));
                        col = lerp(col, lerp(float3(0.62, 0.030, 0.075), float3(1.0, 0.66, 0.44), saturate(fresh * 1.3)), lit * ink * _SpDraw.w * 0.95);
                    }
                    if (open > 0)
                    {
                        // 조준선: 가장자리의 굵은 기둥(좌 · 우 · 아래) + 가운데의 가는 선과 눈금. 준비되면 더 진해짐
                        float thin = 0.00085, thick = 0.0030, inner = R * 0.46, gap = 0.0097;
                        float2 a = float2(abs(p2.x), p2.y);
                        float o = min(Box(a, float2((R + inner) * 0.5, 0), float2((R - inner) * 0.5, thick)), Box(p2, float2(0, -(R + inner) * 0.5), float2(thick, (R - inner) * 0.5)));
                        o = min(o, Box(a, float2((inner + gap) * 0.5, 0), float2((inner - gap) * 0.5, thin)));
                        o = min(o, Box(p2, float2(0, (R + gap) * 0.5), float2(thin, (R - gap) * 0.5)));
                        o = min(o, Box(p2, float2(0, -(inner + gap) * 0.5), float2(thin, (inner - gap) * 0.5)));
                        [unroll] for (int m = 1; m < 5; m++)
                        {
                            float tick = m % 2 == 0 ? 0.0045 : 0.0026;
                            o = min(o, min(Box(a, float2(m * R * 0.085, 0), float2(thin, tick)), Box(float2(p2.x, abs(p2.y)), float2(0, m * R * 0.085), float2(tick, thin))));
                        }
                        col = lerp(col, 0.002, Aa(o) * open * lerp(0.55, 0.92, _SpSight.x) * step(k, 0.985));
                        // 가운데 점: 준비되는 순간 크게 번쩍였다가 진홍으로
                        float pop = _SpSight.x * exp(-_SpSight.y * 8), d = length(p2);
                        col = 1 - (1 - saturate(col)) * exp(-float3(1.0, 0.05, 0.10) * lerp(0.25, 1, _SpSight.x) * open * (3.5 * exp(-d * d / 1.6e-5) + (0.35 + 2.2 * pop) * exp(-d / 0.011)));
                        // 남은 조준 시간
                        col = lerp(col, float3(0.75, 0.05, 0.10), Aa(Box(p2, float2(0, -R * 0.8), float2(R * 0.5 * _SpSight.z, 0.0011))) * 0.7 * open);
                    }
                }
                return float4(saturate(col) + (j - 0.5) / 255.0, 1);
            }
            ENDHLSL
        }
    }
}
