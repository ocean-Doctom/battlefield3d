Shader "Bf/BoxMap"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _Meters ("Meters Per Tile", Float) = 2
        _TileAspect ("Width Over Height", Float) = 1
        _Glossiness ("Smoothness", Range(0,1)) = 0.08
        _Metallic ("Metallic", Range(0,1)) = 0
        _BumpScale ("Normal Scale", Range(0,1)) = 0.45
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _BumpMap;
        fixed4 _Color;
        half _Meters;
        half _TileAspect;
        half _Glossiness;
        half _Metallic;
        half _BumpScale;

        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
            INTERNAL_DATA
        };

        float2 BoxUv(float3 worldPos, float3 worldNormal)
        {
            float3 n = abs(normalize(worldNormal));
            float2 uv = worldPos.xz;
            if (n.x >= n.y && n.x >= n.z) uv = worldPos.zy;
            else if (n.z >= n.y && n.z >= n.x) uv = worldPos.xy;
            half meters = max(_Meters, 0.05);
            uv /= meters;
            uv.y *= max(_TileAspect, 0.05);
            return uv;
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 geoWorldNormal = WorldNormalVector(IN, float3(0, 0, 1));
            float2 uv = BoxUv(IN.worldPos, geoWorldNormal);
            fixed4 c = tex2D(_MainTex, uv) * _Color;
            o.Albedo = c.rgb;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, uv), _BumpScale);
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
