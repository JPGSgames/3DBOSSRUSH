// 시간 정지 화면 (TimeStopScreen): C가 선 자리에서부터 세상의 색이 빠지고 C만 색이 남음
Shader "Hidden/C/TimeStopPaint"
{
    Properties { [HideInInspector] _Noise ("Noise", 2D) = "gray" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            Texture2D<float> _Noise;
            SamplerState sampler_linear_repeat;
            float4 _TimeStop;       // xy: C의 화면 자리 (0~1), z: 색이 빠진 정도 (0~1), w: 화면 가로세로비
            float4 _TimeStopSelf;   // C의 월드 자리

            float Noise(float2 p)
            {
                float2 i = floor(p), f = p - i;
                f = f * f * (3 - 2 * f);
                return _Noise.SampleLevel(sampler_linear_repeat, (i + f + 0.5) / 256, 0);
            }
            float3 Lin(float3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }

            float4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                float3 source = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb;
                float raw = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
                #endif
                float3 from = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP) - _TimeStopSelf.xyz;
                float self = smoothstep(1.25, 1.0, max(length(from.xz), abs(from.y) * 0.85));

                float2 q = (uv - 0.5) * float2(_TimeStop.w, 1), center = (_TimeStop.xy - 0.5) * float2(_TimeStop.w, 1);
                float clump = Noise(q * 3.2 + 4) * 0.6 + Noise(q * 9 + 2) * 0.4, grain = Noise(q * float2(60, 95));
                float drained = smoothstep(0, 0.34, _TimeStop.z * 2.3 - length(q - center) + (clump - 0.5) * 0.5);

                float v = saturate(pow(dot(source, float3(0.25, 0.62, 0.13)), 0.5) * 1.08 + (grain - 0.5) * 0.05);
                float3 cold = Lin(lerp(lerp(float3(0.09, 0.10, 0.19), float3(0.38, 0.42, 0.56), smoothstep(0, 0.45, v)), float3(0.92, 0.94, 0.98), smoothstep(0.42, 0.98, v)));
                return float4(lerp(source, cold, drained * (1 - self) * 0.9), 1);
            }
            ENDHLSL
        }
    }
}
