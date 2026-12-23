// 벽 · 기둥이 캐릭터를 가릴 때, 앞을 막는 것을 그리지 않아 주변 배경이 보이게 함 (SeeThroughView.cs가 켬).
// 기둥은 막는 것만 하나씩 통째로, 벽은 카메라와 캐릭터 사이의 부분만 비웁니다.
// 그리는 것만 건너뛰므로 그림자 · 충돌은 그대로입니다. 머티리얼 값이 아닌 전역 값이라 쓰지 않을 때는 0
#ifndef SEE_THROUGH_CUT_INCLUDED
#define SEE_THROUGH_CUT_INCLUDED

#define SEE_THROUGH_PILLARS 8   // SeeThroughView.MaxPillars와 같은 값

float4 _SeeThroughCut;     // xyz: 카메라가 보는 수평 방향, w: 그 방향으로 여기까지 비움 (월드)
float4 _SeeThroughCutAt;   // x: 벽을 비운 정도 (0~1), y: 이 높이 아래는 남김 (바닥 · 밑동), z: 비우는 기둥의 수
float4 _SeeThroughPillar[SEE_THROUGH_PILLARS];   // xy: 기둥의 가운데 (월드 xz), z: 반지름의 제곱, w: 비운 정도

// kind: AnimeSurface의 _SceneryKind (0 바닥, 1 벽, 2 기둥, 3 그 밖)
void SeeThroughCut(float3 positionWS, float2 pixel, float kind)
{
    if (kind < 0.5 || positionWS.y < _SeeThroughCutAt.y) return;
    float amount = 0;
    if (abs(kind - 2) < 0.5)
    {
        for (int i = 0; i < (int)_SeeThroughCutAt.z; i++)
        {
            float2 to = positionWS.xz - _SeeThroughPillar[i].xy;
            if (dot(to, to) < _SeeThroughPillar[i].z) amount = max(amount, _SeeThroughPillar[i].w);
        }
    }
    else if (dot(positionWS, _SeeThroughCut.xyz) < _SeeThroughCut.w) amount = _SeeThroughCutAt.x;
    // 서서히: 촘촘한 점무늬로 조금씩 비움
    if (amount > 0) clip(frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715)))) - amount);
}
#endif
