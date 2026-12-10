// 短曳光和枪口星光。物体空间：方条沿 Z，四边形在 XY。
Shader "Saltline/Fx"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.86, 0.45, 1)
        _Mode ("Mode", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Color;
            float _Mode;

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 obj : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.obj = v.vertex.xyz;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float3 rgb = _Color.rgb;
                float a;
                if (_Mode > 0.5)
                {
                    float2 p = i.obj.xy / 0.5;
                    float r = length(p);
                    float ang = atan2(p.y, p.x);
                    float spikes = pow(saturate(abs(sin(ang * 5.0))), 12.0);
                    float core = exp(-r * r * 22.0);
                    float star = exp(-r * 5.5) * spikes;
                    float ring = exp(-abs(r - 0.22) * 18.0);
                    a = core * 1.7 + star * 0.9 + ring * 0.22;
                    rgb = lerp(float3(1.0, 0.32, 0.05), float3(1.0, 0.96, 0.82), saturate(core));
                    a *= _Color.a;
                }
                else
                {
                    float r = length(i.obj.xy) / 0.5;
                    float along = saturate(i.obj.z + 0.5);
                    float head = smoothstep(0.0, 0.035, along);
                    float tail = smoothstep(1.0, 0.42, along);
                    float core = exp(-r * r * 26.0);
                    float glow = exp(-r * r * 3.4);
                    a = (core * 1.55 + glow * 0.42) * head * tail * _Color.a;
                }
                if (a < 0.004)
                    discard;
                return half4(rgb * a, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
