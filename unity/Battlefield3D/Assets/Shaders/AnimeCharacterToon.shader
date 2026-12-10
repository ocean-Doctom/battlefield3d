Shader "Battlefield3D/AnimeCharacterToon"
{
    Properties
    {
        [MainTexture] _MainTex ("Albedo", 2D) = "white" {}
        _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _Color ("Color", Color) = (1, 1, 1, 1)
        _ShadowColor ("Shadow Color", Color) = (0.78, 0.66, 0.70, 1)
        _ShadowSmoothness ("Shadow Smoothness", Range(0.001, 0.5)) = 0.12
        _RimColor ("Rim Color", Color) = (1, 0.94, 0.82, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 3.2
        _RimIntensity ("Rim Intensity", Range(0, 2)) = 0.42
        _OutlineWidth ("Outline Width", Range(0, 0.02)) = 0.0022
        _OutlineColor ("Outline Color", Color) = (0.24, 0.15, 0.13, 1)
        _OutlineFadeDistance ("Outline Fade Distance", Float) = 26
        _SpecularStep ("Specular Step", Range(0.4, 0.98)) = 0.92
        _SpecularIntensity ("Specular Intensity", Range(0, 1.5)) = 0.04
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200

        Pass
        {
            Name "OUTLINE"
            Tags { "LightMode"="Always" }
            Cull Front
            ZWrite On
            Offset 1, 1

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"

            float _OutlineWidth;
            float _OutlineFadeDistance;
            fixed4 _OutlineColor;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
            };

            v2f vert(appdata v)
            {
                v2f o;
                float3 n = normalize(v.normal);
                float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                float dist = distance(_WorldSpaceCameraPos, worldPos);
                float atten = saturate(_OutlineFadeDistance / max(dist, 0.8));
                v.vertex.xyz += n * (_OutlineWidth * atten);
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return _OutlineColor;
            }
            ENDCG
        }

        Pass
        {
            Name "TOON"
            Tags { "LightMode"="ForwardBase" }
            Cull Back
            ZWrite On

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _BaseColor;
            fixed4 _Color;
            fixed4 _ShadowColor;
            float _ShadowSmoothness;
            fixed4 _RimColor;
            float _RimPower;
            float _RimIntensity;
            float _SpecularStep;
            float _SpecularIntensity;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed3 albedo = tex2D(_MainTex, i.uv).rgb;
                albedo *= _BaseColor.rgb * _Color.rgb;

                float3 n = normalize(i.worldNormal);
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                float3 v = normalize(_WorldSpaceCameraPos - i.worldPos);
                float ndl = dot(n, l);
                float cel = smoothstep(-_ShadowSmoothness, _ShadowSmoothness, ndl);

                float3 ambient = unity_AmbientSky.rgb * 0.55 + 0.28;
                float3 lit = albedo * (_LightColor0.rgb * cel + ambient);
                float3 shade = albedo * _ShadowColor.rgb * (ambient + 0.45);
                float3 color = lerp(shade, lit, cel);

                float3 h = normalize(l + v);
                float spec = smoothstep(_SpecularStep, _SpecularStep + 0.035, saturate(dot(n, h)));
                color += albedo * _LightColor0.rgb * spec * _SpecularIntensity * cel;

                float fres = pow(1.0 - saturate(dot(n, v)), _RimPower);
                color += _RimColor.rgb * fres * _RimIntensity * cel;

                return fixed4(color, 1);
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
