Shader "Bf/Life"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _Rough ("Roughness", 2D) = "white" {}
        _Occlusion ("Occlusion", 2D) = "white" {}
        _UseAo ("UseAo", Float) = 0
        _Glossiness ("Smoothness", Range(0,1)) = 0.2
        _Metallic ("Metallic", Range(0,1)) = 0
        _UseMaps ("UseMaps", Float) = 0
        _ArmPack ("ArmPack", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex;
        sampler2D _BumpMap;
        sampler2D _Rough;
        sampler2D _Occlusion;
        fixed4 _Color;
        half _Glossiness;
        half _Metallic;
        half _UseMaps;
        half _UseAo;
        half _ArmPack;
        struct Input { float2 uv_MainTex; };
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            if (_UseAo > 0.5) c.rgb *= tex2D(_Occlusion, IN.uv_MainTex).r;
            o.Albedo = c.rgb;
            o.Metallic = _Metallic;
            if (_UseMaps > 0.5)
            {
                float3 n = tex2D(_BumpMap, IN.uv_MainTex).xyz * 2.0 - 1.0;
                n.y = -n.y;
                o.Normal = normalize(n);
                float4 arm = tex2D(_Rough, IN.uv_MainTex);
                if (_ArmPack > 0.5)
                {
                    o.Albedo *= arm.r;
                    o.Smoothness = saturate(1.0 - arm.g);
                    o.Metallic = arm.b;
                }
                else
                {
                    o.Smoothness = saturate(1.0 - arm.r);
                }
            }
            else
            {
                o.Smoothness = _Glossiness;
            }
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
