Shader "Bf/Foliage"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Albedo (A = Cutout)", 2D) = "white" {}
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.45
        _Glossiness ("Smoothness", Range(0,1)) = 0.06
        _Translucency ("Translucency", Range(0,1)) = 0.12
        _WindStrength ("Wind Strength", Range(0,0.5)) = 0.10
        _WindSpeed ("Wind Speed", Float) = 1.3
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" "IgnoreProjector"="True" }
        LOD 200
        Cull Off

        CGPROGRAM
        #pragma surface surf Standard alphatest:_Cutoff addshadow vertex:vert
        #pragma target 3.0
        #pragma multi_compile_instancing

        sampler2D _MainTex;
        fixed4 _Color;
        half _Glossiness;
        half _Translucency;
        half _WindStrength;
        half _WindSpeed;

        struct Input
        {
            float2 uv_MainTex;
        };

        // 顶点色 R = 摆动权重（树干根部 0，叶尖 1），静态合批后仍按世界坐标摆动
        void vert(inout appdata_full v)
        {
            float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
            float w = v.color.r * _WindStrength;
            float t = _Time.y * _WindSpeed;
            float phase = dot(wp.xz, float2(0.11, 0.07));
            float3 sway;
            sway.x = sin(t + phase) + 0.35 * sin(t * 2.3 + phase * 3.1);
            sway.z = cos(t * 0.83 + phase * 1.3);
            sway.y = 0.3 * sin(t * 1.7 + phase * 2.1);
            v.vertex.xyz += mul((float3x3)unity_WorldToObject, sway * w);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = c.rgb;
            o.Emission = c.rgb * _Translucency;
            o.Metallic = 0;
            o.Smoothness = _Glossiness;
            o.Alpha = c.a;
        }
        ENDCG
    }
    FallBack "Legacy Shaders/Transparent/Cutout/VertexLit"
}
