// 카메라가 보스 몸속에 있거나 바로 앞까지 붙었을 때, 화면을 가로지르는 그 몸을 그리지 않음 (BossCut.cs가 켬).
// 시선마다 몸을 다 빠져나오는 거리까지만 비우고 그 너머의 몸은 남깁니다. 그리는 것만 건너뛰므로 그림자 · 충돌은 그대로입니다. 쓰지 않을 때는 _BossCut.w가 0
#ifndef BOSS_CUT_INCLUDED
#define BOSS_CUT_INCLUDED

TEXTURE2D(_BossCutMask);   // 시선마다 몸을 빠져나오는 거리 (m, 붙은 몸이 없으면 0). BossCutMask.shader가 그림
SAMPLER(sampler_BossCutMask);
float4x4 _BossCutVP;       // 월드 → 화면 (_BossCutMask를 그린 카메라)
float4 _BossCut;           // xyz: 카메라, w: 비운 정도 (0~1)

// kind: AnimeSurface의 _SceneryKind. 보스의 몸만 BossCut.cs가 음수로 표시해 둠 (구멍 둘레의 흙 · 돌은 자르지 않음)
void BossCut(float3 positionWS, float2 pixel, float kind)
{
    if (_BossCut.w <= 0 || kind >= 0) return;
    float4 p = mul(_BossCutVP, float4(positionWS, 1));
    float leave = SAMPLE_TEXTURE2D_LOD(_BossCutMask, sampler_BossCutMask, p.xy / p.w * 0.5 + 0.5, 0).r;
    // 서서히: SeeThroughCut.hlsl과 같은 점무늬로 조금씩 비움
    if (distance(positionWS, _BossCut.xyz) < leave) clip(frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715)))) - _BossCut.w);
}
#endif
