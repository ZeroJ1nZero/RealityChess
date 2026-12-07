// 평면 한쪽을 잘라내는 Standard 계열 셰이더. 킹을 반으로 가를 때 쓴다.
// 잘린 단면(안쪽 면)은 _EdgeColor로 빛난다.
Shader "RealityChess/SliceClip"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.5
        _PlanePoint ("Plane Point (world)", Vector) = (0,0,0,0)
        _PlaneNormal ("Plane Normal (world)", Vector) = (0,1,0,0)
        _EdgeColor ("Edge Color", Color) = (1,0.6,0.2,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        fixed4 _Color;
        half _Glossiness;
        float4 _PlanePoint;
        float4 _PlaneNormal;
        fixed4 _EdgeColor;

        struct Input
        {
            float3 worldPos;
            fixed facing : VFACE;
        };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float d = dot(IN.worldPos - _PlanePoint.xyz, _PlaneNormal.xyz);
            clip(d);
            if (IN.facing < 0)
            {
                // 잘린 틈으로 보이는 안쪽 = 단면
                o.Albedo = 0;
                o.Emission = _EdgeColor.rgb;
                o.Smoothness = 0;
            }
            else
            {
                o.Albedo = _Color.rgb;
                o.Smoothness = _Glossiness;
                o.Emission = _EdgeColor.rgb * saturate(1 - d / 0.05) * 0.8;
            }
            o.Metallic = 0;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
