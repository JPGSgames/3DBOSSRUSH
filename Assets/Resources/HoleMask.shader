// 지렁이 구멍의 입구 (WormCrater). 색은 그리지 않고 바닥 높이의 깊이만 적습니다.
// 구멍 속(흙벽 · 땅속의 몸)을 먼저 그리고 이것을 덮으면, 뒤에 그리는 바닥이 여기서는 그려지지 않아 실제로 뚫린 것처럼 보입니다.
Shader "Hidden/HoleMask"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry-1" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            ColorMask 0
            ZWrite On
            Offset -1, -1
            // 뚫린 자리 표시: 바닥에 깔리는 것(흩어진 흙 · 경고 원)이 구멍 위에 떠서 그려지지 않게
            Stencil { Ref 16 WriteMask 16 Pass Replace }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 vert(float4 at : POSITION) : SV_POSITION { return TransformObjectToHClip(at.xyz); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
