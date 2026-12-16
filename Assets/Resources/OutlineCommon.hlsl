// 뒤집힌 껍데기 외곽선의 정점 계산. Toon · AnimeSurface가 같이 씁니다.
#ifndef BOSSRUSH_OUTLINE_COMMON
#define BOSSRUSH_OUTLINE_COMMON

// 외곽선 픽셀 값의 기준 화면 높이. 더 큰 화면에서는 선도 같은 비율로 굵어집니다.
#define OUTLINE_REFERENCE_HEIGHT 1080.0

// OutlineNormalImport가 UV3에 구워 둔 평균 법선(탄젠트 공간)을 오브젝트 공간으로 되돌립니다.
// 뼈 변형은 법선 · 탄젠트를 따라갑니다. UV3가 없는 메시는 값이 0이라 원래 법선을 씁니다.
float3 OutlineNormalOS(float3 normalOS, float4 tangentOS, float3 smoothTS, float useSmooth)
{
    if (useSmooth < 0.5 || dot(smoothTS, smoothTS) < 0.25) return normalOS;
    float3 n = normalize(normalOS);
    float3 t = normalize(tangentOS.xyz);
    float3 b = cross(n, t) * tangentOS.w;
    return normalize(t * smoothTS.x + b * smoothTS.y + n * smoothTS.z);
}

// width(m)만큼 부풀리되, 화면에서는 minPx ~ maxPx 사이가 되게 합니다. fade는 마스크(0이면 외곽선 없음).
float4 OutlinePositionCS(float3 positionOS, float3 normalOS, float width, float fade, float minPx, float maxPx)
{
    float3 positionWS = TransformObjectToWorld(positionOS);
    if (width <= 0.0) return TransformWorldToHClip(positionWS);

    float depth = TransformWorldToHClip(positionWS).w;
    float metersPerPx = 2.0 * depth / (abs(UNITY_MATRIX_P[1][1]) * OUTLINE_REFERENCE_HEIGHT);
    float clamped = min(max(width, minPx * metersPerPx), maxPx * metersPerPx);

    float3 expanded = positionWS + TransformObjectToWorldNormal(normalOS) * (clamped * fade);
    // 원래 두께보다 굵게 부풀린 만큼은 시선 방향으로 뒤로 밀어, 얇은 천을 더 뚫고 나오지 않게 합니다.
    // (시선을 따라 밀어서 화면 위치는 그대로)
    float extra = max(0.0, clamped - width) * fade;
    expanded += normalize(expanded - GetCameraPositionWS()) * extra;
    return TransformWorldToHClip(expanded);
}

#endif
