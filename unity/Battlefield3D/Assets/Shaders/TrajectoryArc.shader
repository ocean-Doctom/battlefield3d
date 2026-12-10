Shader "Battlefield3D/TrajectoryArc"
{
    Properties
    {
        _Color ("Color", Color) = (1.6, 0.72, 0.18, 1)
        _Dash ("Dash", Float) = 14
        _Speed ("Speed", Float) = 1.6
        _Fade ("Fade", Float) = 0.12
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
            float _Dash;
            float _Speed;
            float _Fade;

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
                float x = saturate(i.uv.x);
                float dash = frac(x * _Dash - _Time.y * _Speed);
                float on = smoothstep(0.42, 0.55, dash);
                float glow = smoothstep(0.0, 0.18, dash) * smoothstep(0.55, 0.28, dash);
                float fade = smoothstep(0.0, _Fade, x) * smoothstep(1.0, 1.0 - _Fade, x);
                float a = saturate(on + glow * 0.65) * fade;
                return fixed4(_Color.rgb * a, a);
            }
            ENDCG
        }
    }
    Fallback Off
}
