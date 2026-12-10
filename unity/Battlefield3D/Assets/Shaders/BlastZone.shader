Shader "Battlefield3D/BlastZone"
{
    Properties
    {
        _Color ("Color", Color) = (1.4, 0.42, 0.12, 1)
        _Core ("Core", Float) = 0.4
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Lighting Off
        Fog { Mode Off }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Core;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = i.uv * 2.0 - 1.0;
                float r = length(p);
                float ang = atan2(p.y, p.x);
                float outer = 1.0 - smoothstep(0.0, 0.035, abs(r - 0.92));
                float inner = 1.0 - smoothstep(0.0, 0.028, abs(r - _Core));
                float pulseR = lerp(0.05, 0.92, frac(_Time.y * 0.45));
                float pulse = (1.0 - smoothstep(0.0, 0.04, abs(r - pulseR))) * (1.0 - frac(_Time.y * 0.45));
                float stripe = step(0.55, frac(ang * 5.5 + _Time.y * 0.15));
                float hatch = outer * (0.45 + stripe * 0.55);
                float disc = (1.0 - smoothstep(0.2, 0.95, r)) * 0.12;
                float a = saturate(hatch + inner + pulse * 0.85 + disc);
                a *= 1.0 - smoothstep(0.96, 1.02, r);
                return fixed4(_Color.rgb * a, a);
            }
            ENDCG
        }
    }
    Fallback Off
}
