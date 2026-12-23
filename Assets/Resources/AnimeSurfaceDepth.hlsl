// AnimeSurface의 깊이 · 법선 패스가 함께 쓰는 정점 셰이더
#ifndef ANIME_SURFACE_DEPTH_INCLUDED
#define ANIME_SURFACE_DEPTH_INCLUDED

struct DepthAttributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
struct DepthVaryings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };

DepthVaryings DepthVert(DepthAttributes input)
{
    DepthVaryings o;
    o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.normalWS = TransformObjectToWorldNormal(input.normalOS);
    return o;
}
#endif
