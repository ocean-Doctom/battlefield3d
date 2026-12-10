// 压制炮爆炸：程序化噪声溶解火球、软边浓烟、地面冲击波环。内置管线，不采样外部贴图。
Shader "Battlefield3D/ExplosionFireball"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.7, 0.25, 1)
        _Brightness ("Brightness", Float) = 4
        _NoiseScale ("Noise Scale", Float) = 5
        _Mode ("Mode", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off

        Pass
        {
            Blend One One
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Color;
            float _Brightness;
            float _NoiseScale;
            float _Mode;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 345.45));
                p += dot(p, p + 34.345);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash(i);
                float b = Hash(i + float2(1, 0));
                float c = Hash(i + float2(0, 1));
                float d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                for (int i = 0; i < 4; i++)
                {
                    v += a * Noise(p);
                    p = p * 2.02 + float2(1.7, 9.2);
                    a *= 0.5;
                }
                return v;
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 q = i.uv * 2.0 - 1.0;
                float r = length(q);
                float soft = saturate(1.0 - r);
                soft *= soft;
                float n = Fbm(i.uv * _NoiseScale + _Time.y * float2(0.35, 0.8));
                float life = saturate(i.color.a);

                if (_Mode < 0.5)
                {
                    float thresh = 1.0 - life;
                    float burn = smoothstep(thresh, thresh + 0.22, n * 0.65 + soft);
                    float3 col = i.color.rgb * _Color.rgb * _Brightness * burn;
                    return float4(col, 1);
                }

                if (_Mode < 1.5)
                    return 0;

                float ring = smoothstep(0.72, 0.86, r) * (1.0 - smoothstep(0.90, 1.0, r));
                ring *= lerp(0.65, 1.0, n);
                float3 wave = i.color.rgb * _Color.rgb * _Brightness * ring * life;
                return float4(wave, 1);
            }
            ENDCG
        }

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Color;
            float _Brightness;
            float _NoiseScale;
            float _Mode;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 345.45));
                p += dot(p, p + 34.345);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash(i);
                float b = Hash(i + float2(1, 0));
                float c = Hash(i + float2(0, 1));
                float d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    v += a * Noise(p);
                    p = p * 2.02 + float2(1.7, 9.2);
                    a *= 0.5;
                }
                return v;
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                if (_Mode < 0.5 || _Mode > 1.5)
                    return 0;
                float2 q = i.uv * 2.0 - 1.0;
                float r = length(q);
                float soft = saturate(1.0 - r);
                soft *= soft;
                float n = Fbm(i.uv * _NoiseScale + _Time.y * float2(0.15, 0.25));
                float puff = soft * lerp(0.5, 1.0, n);
                float a = puff * saturate(i.color.a) * _Color.a;
                return float4(i.color.rgb * _Color.rgb, a);
            }
            ENDCG
        }
    }
    FallBack Off
}
