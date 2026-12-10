Shader "Saltline/PaintedMetal"
{
    Properties
    {
        _Color ("Color", Color) = (0.62, 0.14, 0.11, 1)
        _Rust ("Rust", Range(0,1)) = 0.55
        _Gloss ("Gloss", Range(0,1)) = 0.12
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        fixed4 _Color;
        half _Rust;
        half _Gloss;

        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
            INTERNAL_DATA
        };

        float Hash(float2 p)
        {
            return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
        }

        float Noise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            float a = Hash(i);
            float b = Hash(i + float2(1, 0));
            float c = Hash(i + float2(0, 1));
            float d = Hash(i + float2(1, 1));
            float2 u = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 n = abs(WorldNormalVector(IN, float3(0, 0, 1)));
            float2 uv = n.y > 0.55 ? IN.worldPos.xz : (n.x > n.z ? IN.worldPos.zy : IN.worldPos.xy);
            float corrug = sin(uv.y * 26.0);
            float rustN = Noise(uv * 0.7) * Noise(uv * 2.1);
            float peel = smoothstep(0.52, 0.84, rustN) * _Rust;
            float streak = smoothstep(0.78, 0.96, Noise(float2(uv.x * 2.4, uv.y * 0.12)));
            float3 steel = float3(0.38, 0.36, 0.34);
            float3 rust = float3(0.46, 0.22, 0.09);
            float3 alb = lerp(_Color.rgb, lerp(steel, rust, saturate(rustN * 1.3)), peel);
            alb = lerp(alb, alb * 1.18, streak * 0.4);
            alb *= 0.86 + corrug * 0.06;
            o.Albedo = alb;
            o.Metallic = lerp(0.05, 0.62, peel);
            o.Smoothness = lerp(_Gloss, 0.2, peel);
            o.Normal = normalize(float3(corrug * 0.28, 0.0, 1));
        }
        ENDCG
    }
    FallBack "Diffuse"
}
