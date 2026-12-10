Shader "Bf/Rock"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _Meters ("Meters Per Tile", Float) = 3
        _MossColor ("Moss Color", Color) = (0.30,0.34,0.20,1)
        _Moss ("Moss Amount", Range(0,1)) = 0.35
        _Glossiness ("Smoothness", Range(0,1)) = 0.06
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Color;
        fixed4 _MossColor;
        half _Meters;
        half _Moss;
        half _Glossiness;

        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
        };

        // 三平面按法线权重平滑混合，圆润岩体上没有投影接缝
        fixed3 Tri(float3 p, float3 w, float s)
        {
            return tex2D(_MainTex, p.zy * s).rgb * w.x
                 + tex2D(_MainTex, p.xz * s).rgb * w.y
                 + tex2D(_MainTex, p.xy * s).rgb * w.z;
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 n = normalize(IN.worldNormal);
            float3 w = pow(abs(n), 4.0);
            w /= (w.x + w.y + w.z);
            float s = 1.0 / max(_Meters, 0.05);
            fixed3 c = Tri(IN.worldPos, w, s);
            // 低频二次采样打破重复纹理
            fixed macro = dot(Tri(IN.worldPos + 17.3, w, s * 0.21), fixed3(0.333, 0.333, 0.334));
            c *= lerp(0.72, 1.22, macro) * _Color.rgb;
            // 朝上的岩面附着少量苔藓
            half moss = saturate((n.y - 0.5) * 2.5) * saturate(macro * 1.8 - 0.3) * _Moss;
            fixed lum = dot(c, fixed3(0.3, 0.59, 0.11));
            o.Albedo = lerp(c, _MossColor.rgb * (0.6 + lum), moss);
            o.Metallic = 0;
            o.Smoothness = _Glossiness;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
