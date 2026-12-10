// 第一人称卡宾：物体空间 SDF 球体追踪。外形、倒角、开孔、拉丝金属和准直红点都在这里算，不靠方块拼枪。
Shader "Saltline/Rifle"
{
    Properties
    {
        _PolymerColor ("Polymer", Color) = (0.09, 0.10, 0.085, 1)
        _MetalColor ("Metal", Color) = (0.55, 0.58, 0.62, 1)
        _CoatColor ("Lens Coat", Color) = (0.35, 0.55, 0.95, 1)
        _EdgeWearStrength ("Edge Wear", Range(0, 1)) = 0.72
        _EdgeWidth ("Edge Width", Range(0.2, 12)) = 3.4
        _EmissionColor ("Tactical Lamp", Color) = (0.25, 1.0, 0.45, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Cull Off
        ZWrite On
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha

        GrabPass { "_RifleLensGrab" }

        Pass
        {
            Tags { "LightMode"="ForwardBase" }

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            float4 _PolymerColor;
            float4 _MetalColor;
            float4 _CoatColor;
            float _EdgeWearStrength;
            float _EdgeWidth;
            float4 _EmissionColor;
            sampler2D _RifleLensGrab;

            float Groove(float d, float w)
            {
                return 1.0 - smoothstep(0.0, w, abs(d));
            }

            float3 SampleEnv(float3 dir, float rough)
            {
                float lod = saturate(rough) * 7.0;
                float4 cube = UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, dir, lod);
                float3 probe = DecodeHDR(cube, unity_SpecCube0_HDR);
                float3 sky = lerp(float3(0.045, 0.050, 0.055), float3(0.62, 0.68, 0.74), saturate(dir.y * 0.55 + 0.42));
                return lerp(sky, probe, saturate(dot(probe, float3(0.3, 0.4, 0.3)) * 4.0));
            }

            #define OPTIC float3(0.0, 0.062, -0.010)
            #define BORE_Y 0.001

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 obj : TEXCOORD0;
                float4 grab : TEXCOORD1;
            };

            struct FragOut
            {
                half4 color : SV_Target;
                float depth : SV_Depth;
            };

            float sdBox(float3 p, float3 b)
            {
                float3 q = abs(p) - b;
                return length(max(q, 0.0)) + min(max(q.x, max(q.y, q.z)), 0.0);
            }

            float sdRoundBox(float3 p, float3 b, float r)
            {
                float3 bb = max(b - r, 0.001);
                return sdBox(p, bb) - r;
            }

            float sdCylZ(float3 p, float h, float r)
            {
                float2 d = abs(float2(length(p.xy), p.z)) - float2(r, h);
                return min(max(d.x, d.y), 0.0) + length(max(d, 0.0));
            }

            float sdCylX(float3 p, float h, float r)
            {
                float2 d = abs(float2(length(p.yz), p.x)) - float2(r, h);
                return min(max(d.x, d.y), 0.0) + length(max(d, 0.0));
            }

            float3 rotX(float3 p, float a)
            {
                float s = sin(a);
                float c = cos(a);
                return float3(p.x, c * p.y - s * p.z, s * p.y + c * p.z);
            }

            float2 u(float2 a, float2 b)
            {
                return a.x < b.x ? a : b;
            }

            float2 u2(float2 a, float2 b, float k)
            {
                float h = saturate(0.5 + 0.5 * (b.x - a.x) / k);
                float d = lerp(b.x, a.x, h) - k * h * (1.0 - h);
                return float2(d, h > 0.5 ? a.y : b.y);
            }

            float2 cut(float2 a, float c)
            {
                return float2(max(a.x, -c), a.y);
            }

            float hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float vnoise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = hash31(i);
                float n100 = hash31(i + float3(1, 0, 0));
                float n010 = hash31(i + float3(0, 1, 0));
                float n110 = hash31(i + float3(1, 1, 0));
                float n001 = hash31(i + float3(0, 0, 1));
                float n101 = hash31(i + float3(1, 0, 1));
                float n011 = hash31(i + float3(0, 1, 1));
                float n111 = hash31(i + float3(1, 1, 1));
                return lerp(
                    lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                    lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y),
                    f.z);
            }

            // Steyr AUG：无托，弹匣在握把后方，枪管从圆角矩形窗口下沿穿出去。
            // 0 聚合物，1 金属，2 目镜，3 物镜。
            float2 Map(float3 p)
            {
                float stock = sdRoundBox(p - float3(0.0, -0.008, -0.150), float3(0.046, 0.046, 0.185), 0.016);
                float butt = sdRoundBox(p - float3(0.0, -0.010, -0.352), float3(0.048, 0.052, 0.016), 0.006);
                float spine = sdRoundBox(p - float3(0.0, 0.026, -0.180), float3(0.026, 0.012, 0.130), 0.008);
                float2 poly = float2(min(stock, min(butt, spine)), 0.0);

                float3 gp = rotX(p - float3(0.0, -0.012, 0.028), 0.28);
                float grip = sdRoundBox(gp - float3(0.0, -0.052, 0.0), float3(0.020, 0.040, 0.018), 0.006);
                float gripToe = sdRoundBox(gp - float3(0.0, -0.090, 0.004), float3(0.022, 0.008, 0.022), 0.003);
                poly = u2(poly, float2(min(grip, gripToe), 0.0), 0.007);

                float3 mp = rotX(p - float3(0.0, -0.018, -0.078), -0.06);
                float mag = sdRoundBox(mp - float3(0.0, -0.068, 0.0), float3(0.022, 0.060, 0.032), 0.003);
                float plate = sdRoundBox(mp - float3(0.0, -0.128, 0.0), float3(0.026, 0.006, 0.036), 0.0015);
                float waffle = 1.0;
                for (int w = 0; w < 4; w++)
                {
                    float wy = -0.028 - float(w) * 0.026;
                    waffle = min(waffle, sdBox(mp - float3(0.0, wy, 0.0), float3(0.024, 0.0032, 0.034)));
                }
                mag = max(mag, -waffle);
                poly = u(poly, float2(min(mag, plate), 0.0));

                float hg = sdRoundBox(p - float3(0.0, 0.004, 0.175), float3(0.036, 0.016, 0.100), 0.009);
                float vfg = sdRoundBox(p - float3(0.0, -0.018, 0.210), float3(0.013, 0.026, 0.014), 0.004);
                poly = u2(poly, float2(min(hg, vfg), 0.0), 0.006);

                float barrel = sdCylZ(p - float3(0.0, BORE_Y, 0.210), 0.220, 0.009);
                float hider = sdCylZ(p - float3(0.0, BORE_Y, 0.418), 0.020, 0.014);
                float cage = sdCylZ(p - float3(0.0, BORE_Y, 0.424), 0.012, 0.0065);
                float slotA = sdBox(p - float3(0.0, BORE_Y, 0.412), float3(0.024, 0.003, 0.008));
                float slotB = sdBox(p - float3(0.0, BORE_Y, 0.424), float3(0.003, 0.024, 0.008));
                hider = max(hider, -min(cage, min(slotA, slotB)));
                float post = sdBox(p - float3(0.0, 0.0145, 0.352), float3(0.0030, 0.0045, 0.004));
                float hoodL = sdBox(p - float3(-0.0072, 0.0145, 0.356), float3(0.0014, 0.0045, 0.006));
                float hoodR = sdBox(p - float3(0.0072, 0.0145, 0.356), float3(0.0014, 0.0045, 0.006));
                float2 metal = float2(min(min(barrel, hider), min(post, min(hoodL, hoodR))), 1.0);

                float charge = sdRoundBox(p - float3(-0.048, 0.016, -0.012), float3(0.012, 0.007, 0.032), 0.003);
                float pinA = sdCylX(p - float3(0.0, 0.006, -0.300), 0.050, 0.0024);
                float pinB = sdCylX(p - float3(0.0, -0.018, -0.230), 0.050, 0.0022);
                metal = u(metal, float2(min(charge, min(pinA, pinB)), 1.0));

                float2 gun = u2(metal, poly, 0.004);
                float hole = sdRoundBox(p - float3(0.0, -0.030, 0.010), float3(0.024, 0.020, 0.024), 0.006);
                gun = cut(gun, hole);
                float trigger = sdRoundBox(p - float3(0.0, -0.018, 0.018), float3(0.004, 0.014, 0.0035), 0.0012);
                gun = u(gun, float2(trigger, 1.0));

                float port = sdRoundBox(p - float3(0.044, 0.004, -0.055), float3(0.008, 0.014, 0.024), 0.003);
                gun = cut(gun, port);

                float vents = 1.0;
                for (int s = 0; s < 6; s++)
                {
                    float z = 0.100 + float(s) * 0.026;
                    float3 q = float3(abs(p.x) - 0.034, p.y - 0.006, p.z - z);
                    vents = min(vents, sdRoundBox(q, float3(0.008, 0.0045, 0.007), 0.002));
                }
                gun = cut(gun, vents);

                float3 ringC = float3(0.0, 0.062, 0.018);
                float outer = sdCylZ(p - ringC, 0.030, 0.049);
                float inner = sdCylZ(p - ringC, 0.038, 0.040);
                float bell = max(sdCylZ(p - float3(0.0, 0.062, 0.046), 0.008, 0.047), -sdCylZ(p - float3(0.0, 0.062, 0.046), 0.012, 0.042));
                float house = min(max(outer, -inner), bell);
                float turret = sdRoundBox(p - float3(0.0, 0.112, 0.010), float3(0.007, 0.008, 0.007), 0.003);
                float mount = sdRoundBox(p - float3(0.0, 0.0015, 0.016), float3(0.005, 0.0115, 0.024), 0.002);
                gun = u(gun, float2(min(house, min(turret, mount)), 1.0));

                float rearGlass = sdCylZ(p - OPTIC, 0.0009, 0.0392);
                float frontGlass = sdCylZ(p - float3(0.0, 0.062, 0.046), 0.0008, 0.0412);
                gun = u(gun, float2(rearGlass, 2.0));
                gun = u(gun, float2(frontGlass, 3.0));
                return gun;
            }

            float3 NormalAt(float3 p)
            {
                float e = 0.00135;
                float3 k1 = float3(1, -1, -1);
                float3 k2 = float3(-1, -1, 1);
                float3 k3 = float3(-1, 1, -1);
                float3 k4 = float3(1, 1, 1);
                return normalize(
                    k1 * Map(p + k1 * e).x +
                    k2 * Map(p + k2 * e).x +
                    k3 * Map(p + k3 * e).x +
                    k4 * Map(p + k4 * e).x);
            }

            float Occ(float3 p, float3 n)
            {
                float a = saturate(Map(p + n * 0.01).x / 0.01);
                float b = saturate(Map(p + n * 0.032).x / 0.032);
                return saturate(a * 0.55 + b * 0.45);
            }

            float2 HitBox(float3 ro, float3 rd)
            {
                float3 bmin = float3(-0.11, -0.18, -0.42);
                float3 bmax = float3(0.11, 0.15, 0.50);
                float3 inv = 1.0 / rd;
                float3 t0 = (bmin - ro) * inv;
                float3 t1 = (bmax - ro) * inv;
                float3 tn = min(t0, t1);
                float3 tf = max(t0, t1);
                float tN = max(tn.x, max(tn.y, tn.z));
                float tF = min(tf.x, min(tf.y, tf.z));
                return float2(tN, tF);
            }

            float Ggx(float NoH, float a)
            {
                float a2 = a * a;
                float d = (NoH * a2 - NoH) * NoH + 1.0;
                return a2 / (3.14159265 * d * d + 1e-5);
            }

            float Smith(float NoV, float NoL, float a)
            {
                float k = (a + 1.0);
                k = k * k * 0.125;
                float gv = NoV / (NoV * (1.0 - k) + k);
                float gl = NoL / (NoL * (1.0 - k) + k);
                return gv * gl;
            }

            float3 FilterBlue(float3 c)
            {
                return c * float3(1.05, 0.98, 0.70);
            }

            float SightDot(float2 delta)
            {
                return smoothstep(0.0016, 0.00025, length(delta));
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.obj = v.vertex.xyz;
                o.grab = ComputeGrabScreenPos(o.pos);
                return o;
            }

            FragOut frag(v2f i)
            {
                FragOut o;
                float3 ro = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1.0)).xyz;
                float3 rd = i.obj - ro;
                float rdLen = max(length(rd), 1e-5);
                rd /= rdLen;
                rd.x = abs(rd.x) < 1e-5 ? (rd.x < 0.0 ? -1e-5 : 1e-5) : rd.x;
                rd.y = abs(rd.y) < 1e-5 ? (rd.y < 0.0 ? -1e-5 : 1e-5) : rd.y;
                rd.z = abs(rd.z) < 1e-5 ? (rd.z < 0.0 ? -1e-5 : 1e-5) : rd.z;
                rd = normalize(rd);

                float2 span = HitBox(ro, rd);
                if (span.y < max(span.x, 0.0))
                    discard;

                float t = max(span.x, 0.0);
                float matId = 0.0;
                bool hit = false;
                bool throughGlass = false;
                float3 glassP = OPTIC;
                [loop]
                for (int s = 0; s < 72; s++)
                {
                    float2 h = Map(ro + rd * t);
                    if (h.x < 0.00055)
                    {
                        if (h.y > 1.5)
                        {
                            if (!throughGlass)
                                glassP = ro + rd * t;
                            throughGlass = true;
                            t += 0.01;
                            if (t > span.y)
                                break;
                            continue;
                        }
                        hit = true;
                        matId = h.y;
                        break;
                    }
                    t += max(h.x, 0.0004);
                    if (t > span.y)
                        break;
                }
                if (!hit && !throughGlass)
                    discard;
                if (!hit)
                {
                    matId = 2.0;
                    t = dot(glassP - ro, rd);
                }
                else
                {
                    for (int r = 0; r < 4; r++)
                    {
                        float2 h = Map(ro + rd * t);
                        if (h.y > 1.5)
                            break;
                        t += h.x;
                        matId = h.y;
                    }
                }

                float3 p = ro + rd * t;
                float3 n = NormalAt(p);
                float3 nW = normalize(mul((float3x3)unity_ObjectToWorld, n));
                float3 hitW = mul(unity_ObjectToWorld, float4(p, 1.0)).xyz;
                float3 vW = normalize(_WorldSpaceCameraPos - hitW);

                float side = saturate(abs(n.x) * 2.0);
                float panels = Groove(p.z - 0.070, 0.0032) * side;
                panels = max(panels, Groove(p.z + 0.078, 0.0028) * step(p.y, 0.02));
                panels = max(panels, Groove(p.y + 0.006, 0.0020) * side);
                panels = max(panels, Groove(p.z + 0.340, 0.0045));
                panels = max(panels, Groove(abs(p.x) - 0.034, 0.0022) * step(0.08, p.z) * step(p.z, 0.28));
                float aoLine = lerp(1.0, 0.38, saturate(panels));
                float3 nShade = nW;
                float grit = 0.5;
                if (matId < 0.5)
                {
                    float a = vnoise(p * 170.0);
                    float b = vnoise(p * 170.0 + float3(19.0, 7.0, 3.0));
                    nShade = normalize(nW + float3(a - 0.5, b - 0.5, a - b) * 0.42);
                    grit = a;
                }

                float3 L = _WorldSpaceLightPos0.xyz;
                if (dot(L, L) < 1e-4)
                    L = float3(0.32, 0.86, 0.28);
                L = normalize(L);
                float3 lightCol = _LightColor0.rgb;
                if (dot(lightCol, lightCol) < 0.04)
                    lightCol = float3(1.0, 0.96, 0.90);

                float ndl = saturate(dot(nShade, L));
                float ndv = saturate(dot(nShade, vW));
                float3 H = normalize(L + vW);
                float ndh = saturate(dot(nShade, H));
                float ao = Occ(p, n) * aoLine;
                float edge = saturate(length(fwidth(nW)) * _EdgeWidth);
                float edgeMask = saturate(edge * (0.65 + pow(1.0 - ndv, 3.0) * 1.4)) * _EdgeWearStrength;
                float3 silver = float3(0.78, 0.80, 0.82);
                float3 sh = ShadeSH9(float4(nShade, 1.0));

                float3 col;
                float alpha = 1.0;
                if (matId > 1.5)
                {
                    float fres = pow(1.0 - ndv, 2.2);
                    float3 scene = tex2Dproj(_RifleLensGrab, UNITY_PROJ_COORD(i.grab)).rgb;
                    float3 glass = lerp(FilterBlue(scene), float3(1.0, 0.90, 0.64), 0.07);
                    glass += _CoatColor.rgb * fres * 0.40;
                    glass += SampleEnv(reflect(-vW, nShade), 0.06) * fres * 0.22;
                    if (matId < 2.5)
                    {
                        float3 bore = normalize(mul((float3x3)unity_ObjectToWorld, float3(0.0, 0.0, 1.0)));
                        float3 glassW = mul(unity_ObjectToWorld, float4(OPTIC, 1.0)).xyz;
                        float tp = dot(glassW - _WorldSpaceCameraPos, bore);
                        float3 onPlane = _WorldSpaceCameraPos + bore * tp;
                        float3 objDot = mul(unity_WorldToObject, float4(onPlane, 1.0)).xyz;
                        float cover = SightDot(p.xy - objDot.xy);
                        glass = lerp(glass, float3(0.25, 1.0, 0.45), cover);
                    }
                    col = glass;
                    alpha = 1.0;
                }
                else if (matId > 0.5)
                {
                    float brush = sin(dot(p, float3(0.15, 0.35, 16.0)) * 240.0 + vnoise(p * float3(6.0, 2.0, 18.0)) * 5.0);
                    brush = brush * 0.5 + 0.5;
                    float rough = lerp(0.32, 0.22, brush);
                    float metalness = lerp(0.85, 0.92, brush);
                    float3 baseCol = _MetalColor.rgb * lerp(0.72, 1.05, brush);
                    float scratch = smoothstep(0.8, 0.97, vnoise(float3(p.x * 200.0, p.y * 24.0, p.z * 8.0)));
                    baseCol = lerp(baseCol, silver, saturate(scratch * 0.35 + edgeMask));
                    rough = lerp(rough, 0.16, edgeMask);
                    float spec = Ggx(ndh, rough) * Smith(max(ndv, 0.04), max(ndl, 0.04), rough);
                    float3 F0 = lerp(float3(0.04, 0.04, 0.04), baseCol, metalness);
                    float3 F = F0 + (1.0 - F0) * pow(1.0 - saturate(dot(H, vW)), 5.0);
                    float3 specCol = spec * F * ndl * lightCol;
                    float3 refl = SampleEnv(reflect(-vW, nShade), rough);
                    col = baseCol * lightCol * (0.08 + 0.22 * ndl) * (1.0 - metalness);
                    col += specCol * 0.55 + refl * F * 0.85 + sh * baseCol * 0.15;
                    col += silver * edgeMask * 0.35;
                    col *= lerp(0.5, 1.0, ao);
                }
                else
                {
                    float pores = smoothstep(0.55, 0.9, vnoise(p * 210.0));
                    float smoothP = lerp(0.35, 0.48, grit);
                    float rough = lerp(1.0 - smoothP, (1.0 - smoothP) * 0.75, pores);
                    float3 baseCol = _PolymerColor.rgb * lerp(0.78, 1.15, grit);
                    baseCol = lerp(baseCol, baseCol * 0.55, pores * 0.65);
                    baseCol = lerp(baseCol, silver, edgeMask * 0.55);
                    float spec = Ggx(ndh, rough) * Smith(max(ndv, 0.04), max(ndl, 0.04), rough);
                    float3 F0 = float3(0.04, 0.04, 0.04);
                    float3 F = F0 + (1.0 - F0) * pow(1.0 - saturate(dot(H, vW)), 5.0);
                    float3 refl = SampleEnv(reflect(-vW, nShade), rough);
                    col = baseCol * (sh + lightCol * ndl * 0.9);
                    col += spec * F * lightCol * ndl * 0.22 + refl * F * 0.18;
                    col += silver * edgeMask * 0.22;
                    col *= lerp(0.4, 1.0, ao);
                    float lamp = smoothstep(0.010, 0.0015, length(p.yz - float2(0.010, -0.230)));
                    lamp *= step(0.028, -p.x);
                    col += _EmissionColor.rgb * lamp * 2.8;
                }

                if (throughGlass && hit)
                {
                    float3 bore = normalize(mul((float3x3)unity_ObjectToWorld, float3(0.0, 0.0, 1.0)));
                    float3 glassW = mul(unity_ObjectToWorld, float4(OPTIC, 1.0)).xyz;
                    float tp = dot(glassW - _WorldSpaceCameraPos, bore);
                    float3 objDot = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos + bore * tp, 1.0)).xyz;
                    col = lerp(FilterBlue(col), float3(1.0, 0.90, 0.64), 0.07);
                    float cover = SightDot(glassP.xy - objDot.xy);
                    col = lerp(col, float3(0.25, 1.0, 0.45), cover);
                    alpha = 1.0;
                }

                float4 clip = UnityObjectToClipPos(float4(p, 1.0));
                o.color = half4(saturate(col), alpha);
                o.depth = clip.z / clip.w;
                return o;
            }
            ENDCG
        }
    }
    FallBack Off
}
