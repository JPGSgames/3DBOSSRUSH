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

#endif
