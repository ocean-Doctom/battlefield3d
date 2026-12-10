Shader "Saltline/WetApron"
{
    Properties
    {
        _Wet ("Wet", Range(0,1)) = 1
        _Tint ("Tint", Color) = (0.30, 0.31, 0.32, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        half _Wet;
        fixed4 _Tint;

        struct Input
        {
            float3 worldPos;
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
            float2 p = IN.worldPos.xz;
            float broad = Noise(p * 0.11);
            float grain = Noise(p * 1.6);
            float puddle = smoothstep(0.40, 0.66, broad) * _Wet;
            float3 concrete = _Tint.rgb * (0.78 + grain * 0.28);
            float3 wet = concrete * 0.42;
            float ripple = sin(p.x * 4.4 + _Time.y * 2.3) * sin(p.y * 3.7 - _Time.y * 1.6);
            o.Albedo = lerp(concrete, wet, puddle);
            o.Metallic = lerp(0.02, 0.06, puddle);
            o.Smoothness = lerp(0.14, 0.94, puddle);
            o.Normal = normalize(float3(ripple * puddle * 0.22, ripple * puddle * 0.18, 1));
            o.Occlusion = lerp(1.0, 0.72, puddle);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
