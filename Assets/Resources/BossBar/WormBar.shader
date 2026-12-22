// 지렁이 몸통 체력바 (WormBar.cs가 OnGUI에서 씀).
// 살아 있는 몸은 결(_MaskTex의 G)을 따라 들쭉날쭉하게 뜯기고, 뜯긴 끝에 살 속이 얇게 드러남. 잃은 자리는 어두운 껍질.
// 색은 PaperInk처럼 sRGB 값 그대로 다루므로 그림 파일은 sRGB 끄기(sRGBTexture 0)로 들여옴.
Shader "Hidden/WormBar"
{
    Properties { _MainTex ("Body", 2D) = "white" {} }

    CGINCLUDE
    #include "UnityCG.cginc"
    struct v2f
    {
        float4 pos : SV_POSITION;
        float4 color : COLOR;
        float2 uv : TEXCOORD0;
    };

    v2f vert(appdata_full v)
    {
        v2f o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.color = v.color;
        o.uv = v.texcoord.xy;
        return o;
    }
    ENDCG

    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Transparent" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        // 0: 몸통
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            sampler2D _MainTex, _MaskTex;   // 몸통 그림 / R = 색을 뺀 같은 그림, G = 뜯기는 결
            float4 _State;                  // 남은 비율, 잔상 비율, 번쩍임, 박동
            float4 _Shape;                  // 막대 길이(1080p 픽셀), 그 1픽셀이 화면에서 몇 픽셀인지, 전체 알파

            static const float3 Ink = float3(27, 13, 18) / 255, Wine = float3(122, 29, 58) / 255, Rose = float3(231, 179, 182) / 255;
            static const float3 Husk = float3(82, 56, 66) / 255, White = float3(250, 246, 248) / 255, Hot = float3(255, 105, 110) / 255;

            // v가 e보다 작은 쪽이 1. 경계는 화면 1픽셀 폭
            float before(float v, float e) { return saturate((e - v) * _Shape.y + 0.5); }

            // 비율 → 막대 위의 자리. 가득 찼을 때는 결이 끝을 뜯지 않게 마지막 3%에서 바깥으로 밀어냄
            float place(float share) { return share * _Shape.x + 32.0 * saturate((share - 0.97) / 0.03); }

            float4 frag(v2f i) : SV_Target
            {
                float4 body = tex2D(_MainTex, i.uv);
                float4 mask = tex2D(_MaskTex, i.uv);
                float pale = mask.r, grain = (mask.g * 2.0 - 1.0) * 20.0;
                float x = i.uv.x * _Shape.x, torn = x + grain;
                float edge = _State.x > 0.0 ? place(_State.x) : -100.0, trail = place(_State.y);

                float3 c = pale * Husk;
                c = lerp(c, pale * White, before(x + grain * 0.5, trail) * step(_State.x, _State.y));
                // 바깥에서 안으로: 먹선 · 자줏빛 살 · 밝은 속살 · 먹선 · 살갗
                c = lerp(c, Ink, before(torn, edge));
                c = lerp(c, Wine, before(torn, edge - 1.5));
                c = lerp(c, Rose, before(torn, edge - 7.0) * step(0.235, pale));
                c = lerp(c, Ink, before(torn, edge - 11.0));
                float3 skin = lerp(body.rgb, pale * Hot, _State.w * 0.6);
                c = lerp(c, skin, before(torn, edge - 12.5));
                c = lerp(c, pale * White, before(torn, edge) * _State.z);
                return float4(c, body.a * _Shape.z);
            }
            ENDCG
        }

        // 1: 떨어지는 살점 (단색)
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target { return i.color; }
            ENDCG
        }
    }
}
