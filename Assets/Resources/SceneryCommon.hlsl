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

// x: 텍스처 끔(1), y: 구석 어두움 세기, z: 모서리 선 세기, w: 닳은 모서리 세기
float4 _SceneryMain;
// x: 선 두께(1080p px), y: 옅어지기 시작(m), z: 사라짐(m)
float4 _SceneryLine;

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
    float3 t, b;        // uv가 늘어나는 월드 방향 (노말맵용)
};

Projection TopProjection(float3 p, float3 dpx, float3 dpy, float tile)
{
    Projection o;
    o.uv = p.xz / tile;
    o.dx = dpx.xz / tile;
    o.dy = dpy.xz / tile;
    o.meters = p.xz;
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
};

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

    Scenery o;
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
    return o;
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
