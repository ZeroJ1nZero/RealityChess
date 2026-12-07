// 텍스처 없이 모양을 계산하는 가산(빛나는) 셰이더. 파티클·번쩍임·베기 선에 쓴다.
// _Shape: 0 = 둥근 점, 1 = 가로 줄기(베기 선), 2 = 네 갈래 별(눈빛)
Shader "RealityChess/FXGlow"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Shape ("Shape", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Color;
            float _Shape;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv * 2 - 1;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 p = i.uv;
                float r = length(p);
                float a;
                if (_Shape < 0.5)
                {
                    a = saturate(1 - r);
                    a *= a;
                }
                else if (_Shape < 1.5)
                {
                    float across = saturate(1 - abs(p.y));
                    float along = saturate(1 - p.x * p.x);
                    a = across * across * across * along;
                }
                else
                {
                    float h = saturate(1 - abs(p.y) * 14) * saturate(1 - abs(p.x));
                    float v = saturate(1 - abs(p.x) * 14) * saturate(1 - abs(p.y));
                    float core = saturate(1 - r * 2.5);
                    a = max(max(h, v), core * core) + saturate(1 - r) * 0.25;
                }
                return float4(i.color.rgb, saturate(i.color.a * a));
            }
            ENDCG
        }
    }
}
