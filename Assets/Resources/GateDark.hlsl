// 신전 입구의 창살 문 뒤: 안쪽(-X)으로 갈수록 어두워져 완전히 검어짐. 값은 SceneryDriver가 넣는 전역 값.
#ifndef GATE_DARK_INCLUDED
#define GATE_DARK_INCLUDED

// x: 어두워지기 시작하는 월드 x, y: 완전히 검어지는 거리 (m), z: 켬(1)
float4 _GateDark;

// 1 = 그대로, 0 = 검정. 신전에서 문보다 -X인 곳은 복도(길이 약 114 m)뿐이고, 그보다 먼 곳은 다른 맵이라 건드리지 않음
half GateLight(float x)
{
    if (_GateDark.z <= 0) return 1;
    float inside = _GateDark.x - x;
    if (inside > 130) return 1;
    // 제곱: 눈에는 고르게 어두워지는 것으로 보임
    half t = 1 - saturate(inside / max(_GateDark.y, 0.1));
    return t * t;
}

// 문으로 들어오는 컷신(GateEntrance)에서만: C가 어둠 속에서는 검게, 햇빛이 드는 자리로 나오면 발부터 밝아짐
// _GateReveal   x: 빛이 시작되는 월드 x, y: 1 m 높을 때마다 더 나와야 하는 거리, z: 경계의 부드러움 (m), w: 켬(1)
// _GateRevealB  x: 바닥 높이, y: 어둠 속의 밝기, z: 그 밝기까지 가는 거리 (m)
float4 _GateReveal, _GateRevealB;

// 빛의 경계에서 나온 거리 (m). 음수면 아직 어둠 속
float GateOut(float3 positionWS)
{
    return positionWS.x - _GateReveal.x - _GateReveal.y * (positionWS.y - _GateRevealB.x);
}

half3 GateReveal(half3 color, float3 positionWS)
{
    if (_GateReveal.w <= 0) return color;
    float d = GateOut(positionWS);
    half dim = _GateRevealB.y * saturate(1 + d / max(_GateRevealB.z, 0.1));
    half lit = smoothstep(-_GateReveal.z, _GateReveal.z, d);
    // 어둠 속에서는 색이 빠지고 푸르스름함 (그냥 어둡게만 하면 화면 색 보정에서 주황으로 뜸)
    half3 night = dot(color, half3(0.3, 0.59, 0.11)) * half3(0.62, 0.68, 1);
    return lerp(night, color, smoothstep(0.1, 0.75, lit)) * lerp(dim, 1, lit);
}

#endif
