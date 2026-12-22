// 포효의 울림: 한 점(보스의 입)에서 바깥으로 밀려나듯 번지는 블러 (RoarBlurScreen이 두 번 그림).
// 가운데는 또렷하게 두고 멀수록 길게 번짐. 첫 번째는 굵은 간격, 두 번째는 그 사이를 메워 적은 횟수로 매끈하게 만듦.
Shader "Hidden/Stylized/RoarBlur"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "RoarBlur"
            ZTest Always ZWrite Off Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            #define TAPS 8

            // xy: 번짐의 중심 (화면 비율), z: 가장 멀리 번지는 길이 (중심까지 거리의 비율)
            float4 _RoarBlur;
            // x: 이 안쪽은 또렷함, y: 이 바깥은 끝까지 번짐 (화면 높이 = 1)
            float4 _RoarBlurRange;

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 to = _RoarBlur.xy - uv;
                float far = length(to * float2(_ScreenParams.x / _ScreenParams.y, 1));
                float2 reach = to * (_RoarBlur.z * smoothstep(_RoarBlurRange.x, _RoarBlurRange.y, far));
                half3 sum = 0;
                for (int i = 0; i < TAPS; i++)
                    sum += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + reach * ((i + 0.5) / TAPS - 0.5), 0).rgb;
                return half4(sum / TAPS, 1);
            }
            ENDHLSL
        }
    }
}
