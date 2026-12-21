// 저격총 시안 1의 임팩트 프레임 (SniperSkill.OnGUI에서 화면 전체에 그림). 화면의 색을 뒤집음: 결과 = 1 - 화면
// Resources에 두어 빌드에도 들어가게 함 (Shader.Find로 찾음)
Shader "Hidden/C/SniperImpactFrame"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Overlay" "IgnoreProjector" = "True" "RenderType" = "Overlay" }

        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off
            Blend OneMinusDstColor Zero

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return _Color;
            }
            ENDCG
        }
    }
}
