// Shows C's painted textures at their original colours.  The textures carry their own painted shading, so full
// PBR lighting washes them out (grey skin).  The side toward the main light outputs the texel as painted; the side
// away from it gets one soft, slightly warm shade step so the body keeps its form.  Back faces flip their normal
// (hair cards and thin parts are single planes drawn from both sides).  Port of the Godot character_tex.gdshader.
Shader "C/TextureColor"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _ShadeColor ("Shade multiplier", Color) = (0.86, 0.80, 0.84, 1)
        _ShadeSoftness ("Shade edge width (N.L)", Range(0.01, 1)) = 0.18
        _ShadeOn ("Shade amount (0 = flat texture)", Range(0, 1)) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _ShadeColor;
                half _ShadeSoftness;
                half _ShadeOn;
                half _Cull;
            CBUFFER_END

            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; };

            V vert(A i)
            {
                V o;
                o.pos = TransformObjectToHClip(i.pos.xyz);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.n = TransformObjectToWorldNormal(i.n);
                return o;
            }

            half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                float3 n = normalize(front ? i.n : -i.n);
                Light l = GetMainLight();
                half lit = smoothstep(-_ShadeSoftness, _ShadeSoftness, dot(n, l.direction));
                half3 k = lerp(1.0h, lerp(_ShadeColor.rgb, 1.0h, lit), _ShadeOn);
                return half4(c.rgb * k, 1);
            }
            ENDHLSL
        }
        // shadows and depth from URP's own passes
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
