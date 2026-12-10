Shader "Hidden/BfGrade"
{
    Properties { _MainTex ("", 2D) = "white" {} }
    SubShader
    {
        Pass
        {
            ZTest Always Cull Off ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata_img v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);
                float l = dot(c.rgb, float3(0.299, 0.587, 0.114));
                c.rgb = lerp(l.xxx, c.rgb, 1.15);
                c.rgb = saturate((c.rgb - 0.5) * 1.14 + 0.52);
                c.rgb *= float3(1.05, 1.02, 0.94);
                float2 d = i.uv - 0.5;
                float vig = smoothstep(0.85, 0.28, dot(d, d) * 2.4);
                c.rgb *= lerp(0.62, 1.0, vig);
                return c;
            }
            ENDCG
        }
    }
}
