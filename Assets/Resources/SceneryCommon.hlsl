// 신전 풍경 전용(AnimeSurface의 _SCENERY): 손그림 돌 텍스처 · 노말 · 붓 자국 · 구석 어두움 · 모서리 선.
// 맵 모델에는 손대지 않고 월드 위치로 투영해 입힙니다. 면마다 투영을 하나 고르므로 겹쳐 뭉개지지 않습니다.
//   위를 보는 면: 위에서 / 둥근 벽: 방 가운데를 감는 원통 / 기둥 몸통: 그 기둥의 축을 감는 원통 / 나머지: 면을 마주 보고
// 수치는 모두 눈으로 맞춘 임시 값입니다. 켜고 끄기는 SceneryLook 에셋 (전역 값 _SceneryMain).
#ifndef SCENERY_COMMON_INCLUDED
#define SCENERY_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/AmbientOcclusion.hlsl"

TEXTURE2D(_SceneryTex);
SAMPLER(sampler_SceneryTex);
TEXTURE2D(_SceneryNormal);
TEXTURE2D(_BandTex);
SAMPLER(sampler_BandTex);
TEXTURE2D(_BandNormal);
TEXTURE2D(_BrushTex);
SAMPLER(sampler_BrushTex);
TEXTURE2D(_CrayonTex);
SAMPLER(sampler_CrayonTex);

// x: 텍스처 끔(1), y: 구석 어두움 세기, z: 모서리 선 세기, w: 닳은 모서리 세기
float4 _SceneryMain;
// x: 선 두께(1080p px), y: 옅어지기 시작(m), z: 사라짐(m)
float4 _SceneryLine;
// 크레파스 룩 (CrayonLook 설정). 전부 0이면 꺼짐
// x: 색 흔들림 세기, y: 중간 명암 결 세기, z: 크레파스 결 세기, w: 종이 틈(칠이 빈 곳) 양
float4 _CrayonMain;
// x: 겹쳐 칠한 획 가장자리 세기, y: 틈에 비치는 종이색 밝기, z: 중간 결이 걸리는 폭, w: 획 굵기 배율
float4 _CrayonLook;

#define SCENERY_FLOOR 0
#define SCENERY_WALL 1
#define SCENERY_PILLAR 2

// temple_inside.fbx의 기둥 15개 축 (x, z). 맵 모델이 바뀌면 여기도 바꿔야 합니다
#define PILLARS 15
static const float2 PillarAxis[PILLARS] =
{
    float2(35.3, 26.6), float2(-35.3, -26.6), float2(-35.8, 26.0), float2(35.8, -26.0),
    float2(51.8, 38.6), float2(-51.8, -38.6), float2(-52.7, 37.3), float2(52.7, -37.3),
    float2(-20.7, 61.2), float2(20.7, -61.2), float2(19.2, 61.7), float2(-19.2, -61.7),
    float2(64.6, 0.8), float2(0.8, -44.2), float2(-0.8, 44.2)
};

struct Projection
{
    float2 uv, dx, dy;  // 텍스처 좌표와 화면 미분
    float2 meters;      // 같은 평면의 좌표 (m)
    float2 mdx, mdy;    // meters의 화면 미분
    float2 mscale;      // 크레파스 결을 둥근 면에 이음매 없이 감기 위한 가로 배율
    float3 t, b;        // uv가 늘어나는 월드 방향 (노말맵용)
};

Projection TopProjection(float3 p, float3 dpx, float3 dpy, float tile)
{
    Projection o;
    o.uv = p.xz / tile;
    o.dx = dpx.xz / tile;
    o.dy = dpy.xz / tile;
    o.meters = p.xz;
    o.mdx = dpx.xz;
    o.mdy = dpy.xz;
    o.mscale = 1;
    o.t = float3(1, 0, 0);
    o.b = float3(0, 0, 1);
    return o;
}

// center를 감는 원통: 한 바퀴에 around장. 각도의 미분을 직접 구해 이음매의 밉 튐이 없음
Projection RoundProjection(float3 p, float3 dpx, float3 dpy, float2 center, float around, float radius, float tileV, float offsetV)
{
    Projection o;
    float2 d = p.xz - center;
    float r2 = max(dot(d, d), 0.01);
    float angle = atan2(d.y, d.x);
    o.uv = float2(angle / TWO_PI * around, p.y / tileV + offsetV);
    o.dx = float2((d.x * dpx.z - d.y * dpx.x) / r2 / TWO_PI * around, dpx.y / tileV);
    o.dy = float2((d.x * dpy.z - d.y * dpy.x) / r2 / TWO_PI * around, dpy.y / tileV);
    o.meters = float2(angle * radius, p.y);
    o.mdx = float2((d.x * dpx.z - d.y * dpx.x) / r2 * radius, dpx.y);
    o.mdy = float2((d.x * dpy.z - d.y * dpy.x) / r2 * radius, dpy.y);
    // 한 바퀴가 크레파스 타일의 정수 배가 되게 맞춤: atan2의 이음매에서 결이 끊기지 않음
    float tileC = max(_CrayonTile * _CrayonLook.w, 0.1);
    float turns = max(1, round(TWO_PI * radius / tileC));
    o.mscale = float2(turns / (TWO_PI * radius / tileC), 1);
    float2 dir = d / sqrt(r2);
    o.t = float3(-dir.y, 0, dir.x);
    o.b = float3(0, 1, 0);
    return o;
}

Projection FaceProjection(float3 p, float3 dpx, float3 dpy, float3 n, float tile)
{
    Projection o;
    float3 t = normalize(cross(n, float3(0, 1, 0)) + float3(1e-5, 0, 0));
    // 면을 따라 올라가는 방향: 비스듬한 면(아치 천장)에서도 눌리지 않음. 수직 벽에서는 위쪽
    float3 b = normalize(cross(t, n));
    if (b.y < 0) b = -b;
    o.uv = float2(dot(p, t), dot(p, b)) / tile;
    o.dx = float2(dot(dpx, t), dot(dpx, b)) / tile;
    o.dy = float2(dot(dpy, t), dot(dpy, b)) / tile;
    o.meters = float2(dot(p, t), dot(p, b));
    o.mdx = float2(dot(dpx, t), dot(dpx, b));
    o.mdy = float2(dot(dpy, t), dot(dpy, b));
    o.mscale = 1;
    o.t = t;
    o.b = b;
    return o;
}

// 방 가운데를 중심으로 둥근 벽이면 반지름(고리마다 하나), 아니면 0
float RoomRadius(float3 p, float3 n)
{
    float r = length(p.xz);
    float2 side = n.xz / max(length(n.xz), 1e-4);
    if (r < 30 || abs(dot(side, p.xz / max(r, 0.01))) < 0.93) return 0;
    return r > 56 ? 65 : r > 43.5 ? 49 : 39;
}

struct Scenery
{
    half3 tone;     // 지도 색에 곱할 밝기 · 색 무늬
    float3 normal;  // 노말맵까지 반영한 법선 (밝기 보정에만 사용)
    half brush;     // 0.5를 중심으로 한 붓 자국
    // 크레파스 룩 (CrayonLook). 꺼져 있으면 tint = 1, 나머지 0
    half3 tint;     // 색 흔들림: 따뜻한 곳 · 차가운 곳을 획 모양으로 겹쳐 칠한 색 (albedo에 곱)
    half faded;     // 바랜 정도 0..1
    half tooth;     // 종이 요철 0..1 (균일 분포: 문턱값 = 틈의 비율)
    half stroke;    // 획의 눌림 0..1
    half ridge;     // 획 가장자리 0..1
    half hatch;     // 중간 명암에 쓰는 짧은 획 0..1
    half broad;     // 넓은 획 (여러 획에 걸친 밝기 차이) 0..1
    half nearT, nearS;  // 멀어지면 0: 종이 요철 · 획 결을 평균으로 돌림 (자글거림 방지)
};

// ---------------- 크레파스 결 ----------------

float Hash13(float3 p3)
{
    p3 = frac(p3 * 0.1031);
    p3 += dot(p3, p3.zyx + 31.32);
    return frac((p3.x + p3.y) * p3.z);
}

float VNoise3(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3 - 2 * f);
    float a = lerp(lerp(Hash13(i), Hash13(i + float3(1, 0, 0)), f.x), lerp(Hash13(i + float3(0, 1, 0)), Hash13(i + float3(1, 1, 0)), f.x), f.y);
    float b = lerp(lerp(Hash13(i + float3(0, 0, 1)), Hash13(i + float3(1, 0, 1)), f.x), lerp(Hash13(i + float3(0, 1, 1)), Hash13(i + float3(1, 1, 1)), f.x), f.y);
    return lerp(a, b, f.z);
}

float2 Rot(float2 v, float2 cs) { return float2(cs.x * v.x - cs.y * v.y, cs.y * v.x + cs.x * v.y); }

// pr: 이 면에서 고른 투영. 월드 표면에 붙으므로 카메라가 움직여도 결이 미끄러지지 않음
void SampleCrayon(Projection pr, float3 p, inout Scenery o)
{
    o.tint = 1; o.faded = 0; o.tooth = 0.5; o.stroke = 0.5; o.ridge = 0; o.hatch = 0.5; o.broad = 0.5; o.nearT = 0; o.nearS = 0;
    if (_CrayonMain.x + _CrayonMain.y + _CrayonMain.z <= 0) return;

    float tile = max(_CrayonTile, 0.1) * max(_CrayonLook.w, 0.2);
    float2 uv = pr.meters * pr.mscale / tile;
    float2 dx = pr.mdx * pr.mscale / tile, dy = pr.mdy * pr.mscale / tile;
    // 획 방향이 서로 다른 두 겹: 위에 덧칠한 획이 아래 획과 엇갈림
    static const float2 A1 = float2(0.9394, 0.3429);   // 약 20도
    static const float2 A2 = float2(0.6216, -0.7833);  // 약 -52도
    half4 c1 = SAMPLE_TEXTURE2D_GRAD(_CrayonTex, sampler_CrayonTex, Rot(uv, A1), Rot(dx, A1), Rot(dy, A1));
    // 종이 요철은 획보다 훨씬 잘아서 따로(3 m 한 장) 읽음: 가까이서만 보이고 멀리서는 평균으로
    float2 tu = pr.meters * pr.mscale / 3.0, tdx = pr.mdx * pr.mscale / 3.0, tdy = pr.mdy * pr.mscale / 3.0;
    half tooth = SAMPLE_TEXTURE2D_GRAD(_CrayonTex, sampler_CrayonTex, tu + 0.173, tdx, tdy).r;
    float2 uv2 = uv * 0.71 + 0.37;
    half4 c2 = SAMPLE_TEXTURE2D_GRAD(_CrayonTex, sampler_CrayonTex, Rot(uv2, A2), Rot(dx * 0.71, A2), Rot(dy * 0.71, A2));

    // 화면 한 픽셀이 텍스처 몇 칸인가: 크면 평균으로
    float fp = max(length(dx), length(dy)) * 1024.0;
    float fpT = max(length(tdx), length(tdy)) * 1024.0;
    o.nearT = 1 - smoothstep(0.7, 2.6, fpT);
    o.nearS = 1 - smoothstep(3.0, 9.0, fp);
    o.tooth = tooth;
    o.stroke = c1.g;
    o.hatch = c2.b;
    o.broad = c1.a;
    o.ridge = exp(-pow((c1.g - 0.5) / 0.06, 2)) * o.nearS;

    // 색 흔들림: 3 m쯤의 덩어리가 따뜻한 곳 · 차가운 곳 · 바랜 곳으로, 칠은 획 모양으로
    float n1 = VNoise3(p * float3(0.32, 0.5, 0.32) + 3.1) * 0.7 + VNoise3(p * float3(0.9, 1.4, 0.9) + 9.7) * 0.3;
    float n2 = VNoise3(p * float3(0.55, 0.8, 0.55) + 41.0);
    half warm = smoothstep(0.52, 0.66, n1), cool = smoothstep(0.48, 0.34, n1);
    half fade = smoothstep(0.55, 0.70, n2);
    half cover = lerp(0.3, 1.0, smoothstep(0.38, 0.62, c1.g));
    half cover2 = lerp(0.2, 1.0, smoothstep(0.38, 0.62, c2.g));
    half3 t = lerp(half3(1, 1, 1), half3(1.16, 0.96, 0.72), warm * cover);
    t *= lerp(half3(1, 1, 1), half3(0.84, 0.89, 1.07), cool * cover);
    // 겹쳐 칠한 가장자리: 칠이 시작하는 선이 살짝 진하게
    t *= 1 - o.ridge * (warm + cool) * 0.14 * _CrayonLook.x;
    o.tint = lerp(half3(1, 1, 1), t, _CrayonMain.x);
    o.faded = saturate(fade * cover2 * _CrayonMain.x);
}

void SampleStone(Projection pr, float3 n, float weight, inout half3 tone, inout float3 bump)
{
    half3 c = SAMPLE_TEXTURE2D_GRAD(_SceneryTex, sampler_SceneryTex, pr.uv, pr.dx, pr.dy).rgb;
    half mean = max(0.05h, dot(SAMPLE_TEXTURE2D_LOD(_SceneryTex, sampler_SceneryTex, pr.uv, 12).rgb, half3(0.299, 0.587, 0.114)));
    tone += c / mean * weight;
    half3 nt = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_SceneryNormal, sampler_SceneryTex, pr.uv, pr.dx, pr.dy));
    bump += (pr.t * nt.x + pr.b * nt.y) * weight;
}

Scenery SampleScenery(float3 p, float3 n)
{
    int kind = (int)_SceneryKind;
    float3 dpx = ddx(p), dpy = ddy(p);
    float tile = _SceneryTile;
    float top = smoothstep(0.6, 0.8, abs(n.y));

    // 옆면 투영 고르기
    Projection side;
    bool stone = kind == SCENERY_FLOOR || kind == SCENERY_WALL;
    float radius = kind == SCENERY_WALL ? RoomRadius(p, n) : 0;
    if (radius > 0)
        // 기운 고리(둥근 천장)는 기운 만큼 세로를 늘려 벽돌이 눌리지 않게
        side = RoundProjection(p, dpx, dpy, 0, max(1, round(TWO_PI * radius / tile)), radius,
                               tile * clamp(length(n.xz), 0.45, 1), 0);
    else
        side = FaceProjection(p, dpx, dpy, n, tile);
    if (kind == SCENERY_PILLAR)
    {
        float2 axis = PillarAxis[0];
        float best = 1e9;
        for (int i = 0; i < PILLARS; i++)
        {
            float2 d = p.xz - PillarAxis[i];
            float d2 = dot(d, d);
            if (d2 < best) { best = d2; axis = PillarAxis[i]; }
        }
        // 기둥 몸통에만 세로 홈 (받침 · 머리 장식은 붓 자국만)
        if (best < 3.2 * 3.2 && p.y > 4.2 && p.y < 26.0)
        {
            side = RoundProjection(p, dpx, dpy, axis, 2, 2.4, tile, 0);
            stone = true;
        }
    }
    Projection above = TopProjection(p, dpx, dpy, tile);

    Scenery o = (Scenery)0;
    half3 tone = 0;
    float3 bump = 0;
    float used = 0;
    if (stone)
    {
        float wTop = kind == SCENERY_PILLAR ? 0 : top;
        if (wTop > 0.001) SampleStone(above, n, wTop, tone, bump);
        if (wTop < 0.999) SampleStone(side, n, 1 - wTop, tone, bump);
        used = 1;
    }
    tone = used > 0 ? lerp(half3(1, 1, 1), tone, _SceneryContrast) : half3(1, 1, 1);

    // 둥근 벽을 한 바퀴 두르는 조각 띠
    if (radius > 0 && _SceneryBandHeight > 0 && top < 0.5)
    {
        float v = (p.y - _SceneryBandY) / _SceneryBandHeight + 0.5;
        float fv = max(fwidth(v), 1e-4);
        float inside = saturate(v / fv + 0.5) * saturate((1 - v) / fv + 0.5);
        if (inside > 0)
        {
            float around = max(1, round(TWO_PI * radius / (_SceneryBandHeight * 4)));
            Projection band = RoundProjection(p, dpx, dpy, 0, around, radius, _SceneryBandHeight,
                                              0.5 - _SceneryBandY / _SceneryBandHeight);
            half3 c = SAMPLE_TEXTURE2D_GRAD(_BandTex, sampler_BandTex, band.uv, band.dx, band.dy).rgb;
            half mean = max(0.05h, dot(SAMPLE_TEXTURE2D_LOD(_BandTex, sampler_BandTex, band.uv, 12).rgb, half3(0.299, 0.587, 0.114)));
            tone = lerp(tone, c / mean, inside);
            half3 nt = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_BandNormal, sampler_BandTex, band.uv, band.dx, band.dy));
            bump = lerp(bump, band.t * nt.x + band.b * nt.y, inside);
        }
    }

    // 넓은 얼룩: 같은 타일이 되풀이되는 것을 흐트러뜨림
    half macro = SAMPLE_TEXTURE2D(_BrushTex, sampler_BrushTex, (p.xz + p.y * float2(0.63, 0.37)) / 43.0).r;
    tone *= 1 + (macro - 0.5) * 0.22;

    float2 m = above.meters / 7.0;
    if (top <= 0.5) m = side.meters / 7.0;
    o.brush = SAMPLE_TEXTURE2D(_BrushTex, sampler_BrushTex, m).r;
    // 돌 무늬가 없는 곳(깃발 · 기둥 받침 · 천장)은 붓 자국으로만 면을 나눔
    if (used == 0) tone *= 1 + (o.brush - 0.5) * 0.45 * _SceneryBrush;

    o.tone = tone;
    o.normal = normalize(n + bump * _SceneryRelief);
    if (top > 0.5) SampleCrayon(above, p, o);
    else SampleCrayon(side, p, o);
    return o;
}

// 칠한 크레파스의 결: 획마다 밝기가 줄무늬로 다르고(좁은 획 위에 넓은 획), 획 가장자리에 칠이 쌓인 선이 보이며,
// 눌림이 약한 곳과 종이 요철의 오목한 곳은 칠이 비어 종이가 비침. 아주 어두운 선(줄눈)은 지킴
half3 CrayonWax(half3 color, half lit, Scenery s)
{
    float wax = _CrayonMain.z;
    if (wax <= 0) return color;
    half v = (s.stroke - 0.5) * 0.30 * s.nearS + (s.broad - 0.5) * 0.20;
    color *= 1 + v * wax;
    color *= 1 - s.ridge * 0.10 * wax * _CrayonLook.x;
    half luma = dot(color, half3(0.299, 0.587, 0.114));
    // 밝게 칠한 곳(가볍게 칠함)은 틈이 많고, 눌림이 약한 획일수록 틈이 많음
    half gapFrac = _CrayonMain.w * lerp(0.7, 1.0, lit) * lerp(1.4, 0.6, s.stroke);
    half gap = 1 - smoothstep(gapFrac - 0.05, gapFrac + 0.05, s.tooth);
    gap = lerp(gapFrac, gap, s.nearT);
    half3 paper = half3(1.0, 0.91, 0.76) * _CrayonLook.y * lerp(0.7, 1.0, saturate(luma * 2));
    color *= 1 - gapFrac * 0.10 * wax;   // 틈이 밝게 비치는 만큼 평균은 덜어 안개처럼 뿌예지지 않게
    color = lerp(color, paper, saturate(gap * wax * 0.38 * smoothstep(0.06, 0.2, luma)));
    return color;
}

// 방 구조를 아는 만큼의 구석: 벽 · 기둥 밑의 바닥, 벽 아래와 천장 밑, 기둥 양끝. 부드러운 그라데이션이라 얼룩이 없음
half RoomCorners(float3 p, float3 n)
{
    int kind = (int)_SceneryKind;
    float r = length(p.xz);
    if (kind == SCENERY_FLOOR && n.y > 0.6)
    {
        half dark = 0;
        if (r < 66) dark = exp(-max(65 - r, 0) / 3.5);                    // 바깥 벽 밑
        if (r < 45.5 && p.y < 0.35) dark = max(dark, 0.6 * exp(-max(45 - r, 0) / 1.6));  // 가운데 바닥의 턱 밑
        float nearest = 1e9;
        for (int i = 0; i < PILLARS; i++)
        {
            float2 d = abs(p.xz - PillarAxis[i]);
            nearest = min(nearest, max(d.x, d.y));
        }
        return max(dark, exp(-max(nearest - 3.6, 0) / 1.4));              // 기둥 받침 둘레
    }
    if (kind == SCENERY_WALL && abs(n.y) < 0.5 && r > 30)
        return max(0.8 * exp(-max(p.y - 0.7, 0) / 2.2), 0.8 * exp(-max(29.7 - p.y, 0) / 3.5));
    if (kind == SCENERY_PILLAR)
        return max(0.7 * exp(-max(p.y - 0.7, 0) / 1.8), 0.7 * exp(-abs(p.y - 26.5) / 2.5));
    return 0;
}

// 구석 어두움: 위의 그라데이션 + SSAO(옅은 잡음은 버리고 짙은 곳만), 그림자색으로
half3 SceneryCorners(half3 color, float4 positionCS, float3 p, float3 n, half3 shade)
{
    if (_SceneryMain.y <= 0) return color;
    half dark = RoomCorners(p, n) * 0.85h;
#if defined(_SCREEN_SPACE_OCCLUSION)
    half ao = SampleAmbientOcclusion(positionCS.xy / _ScaledScreenParams.xy);
    dark = max(dark, smoothstep(0.1h, 0.7h, 1 - ao));
#endif
    return color * lerp(half3(1, 1, 1), shade * 0.75h, saturate(dark * _SceneryMain.y));
}

// 화면에서 이웃 픽셀의 깊이 · 법선을 보고: 뒤에 빈 곳이 있는 가장자리와 안으로 꺾인 곳은 선, 튀어나온 모서리는 밝게.
// 이웃이 앞에 있는 경우(캐릭터 · 보스)는 긋지 않으므로 그쪽 외곽선과 겹치지 않음
half3 SceneryEdges(half3 color, float4 positionCS, float3 p, float3 n)
{
    if (_SceneryMain.z + _SceneryMain.w <= 0.001) return color;
    float depth = -TransformWorldToView(p).z;
    float fade = 1 - smoothstep(_SceneryLine.y, _SceneryLine.z, depth);
    if (fade <= 0) return color;

    float width = _SceneryLine.x * _ScaledScreenParams.y / 1080.0;
    static const float2 Dirs[4] = { float2(1, 0), float2(-1, 0), float2(0, 1), float2(0, -1) };
    float behind = 0, inward = 0, outward = 0;
    for (int i = 0; i < 4; i++)
    {
        float2 uv = (positionCS.xy + Dirs[i] * width) / _ScaledScreenParams.xy;
        float raw = SampleSceneDepth(uv);
        float other = LinearEyeDepth(raw, _ZBufferParams);
        float plane = dot(ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP) - p, n);
        if (other - depth > 0.02 * depth + 0.25)
        {
            behind += saturate((abs(plane) - 0.3) * 3);
        }
        else if (abs(other - depth) < 0.03 * depth + 0.25)
        {
            float turn = saturate((0.8 - dot(n, SampleSceneNormals(uv))) * 3);
            float tilt = plane / (0.001 * depth + 0.004);
            inward += turn * saturate(tilt);
            outward += turn * saturate(-tilt);
        }
    }
    float ink = max(saturate(behind), saturate(inward * 0.6) * 0.75);
    color = lerp(color, color * half3(0.2, 0.14, 0.28), ink * _SceneryMain.z * fade);
    color *= 1 + saturate(outward * 0.6) * _SceneryMain.w * fade;
    return color;
}

#endif
