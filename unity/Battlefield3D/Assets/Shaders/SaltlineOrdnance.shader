// 近战刀 / 无后坐力炮 / 反器材步枪。同一套体积着色：厚身、细镜、镜和枪管相离，镜片滤蓝光，准心只有一个点。
// _Kind：0 刀，1 炮，2 狙击。瞄准点必须和 C# 里的 AimPoint 一致。
Shader "Saltline/Ordnance"
{
    Properties
    {
        _Kind ("Kind", Float) = 0
        _PolymerColor ("Polymer", Color) = (0.08, 0.085, 0.09, 1)
        _MetalColor ("Metal", Color) = (0.45, 0.48, 0.50, 1)
        _CoatColor ("Lens Coat", Color) = (0.35, 0.55, 0.95, 1)
        _EdgeWearStrength ("Edge Wear", Range(0, 1)) = 0.72
        _EdgeWidth ("Edge Width", Range(0.2, 12)) = 3.4
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Cull Off
        ZWrite On
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha

        GrabPass { "_OrdnanceLensGrab" }

        Pass
        {
            Tags { "LightMode"="ForwardBase" }

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            float _Kind;
            float4 _PolymerColor;
            float4 _MetalColor;
            float4 _CoatColor;
            float _EdgeWearStrength;
            float _EdgeWidth;
            sampler2D _OrdnanceLensGrab;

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

            float sdCylY(float3 p, float h, float r)
            {
                float2 d = abs(float2(length(p.xz), p.y)) - float2(r, h);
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

            float3 OpticCenter()
            {
                if (_Kind < 1.5) return float3(-0.078, 0.102, -0.012);
                return float3(0.0, 0.092, -0.070);
            }

            // 刀尖朝 +Y，和原来的挥刀旋转一致。0 握把，1 刀身。
            float2 MapKnife(float3 p)
            {
                float grip = sdRoundBox(p - float3(0.0, -0.012, 0.0), float3(0.015, 0.050, 0.017), 0.005);
                float grooves = 1.0;
                for (int i = 0; i < 5; i++)
                {
                    float y = -0.046 + float(i) * 0.018;
                    grooves = min(grooves, sdBox(p - float3(0.0, y, 0.0), float3(0.020, 0.0032, 0.022)));
                }
                grip = max(grip, -grooves);
                float guard = sdRoundBox(p - float3(0.0, 0.046, 0.0), float3(0.008, 0.007, 0.030), 0.002);
                float pommel = sdRoundBox(p - float3(0.0, -0.070, 0.0), float3(0.017, 0.008, 0.019), 0.003);
                pommel = max(pommel, -sdCylX(p - float3(0.0, -0.070, 0.0), 0.030, 0.004));
                float2 poly = float2(min(grip, min(guard, pommel)), 0.0);

                float3 bp = p - float3(0.0, 0.155, 0.0);
                float blade = sdBox(bp, float3(0.0036, 0.100, 0.015));
                blade = max(blade, bp.y - 0.055 + bp.z * 2.2);
                blade = max(blade, -bp.z - 0.015 + max(bp.y, 0.0) * 0.045);
                float serr = 1.0;
                for (int s = 0; s < 6; s++)
                {
                    float y = -0.072 + float(s) * 0.007;
                    serr = min(serr, sdBox(bp - float3(0.0, y, 0.010), float3(0.006, 0.0016, 0.006)));
                }
                blade = max(blade, -serr);
                float fuller = min(
                    sdBox(bp - float3(0.0024, -0.012, 0.0), float3(0.0011, 0.060, 0.0035)),
                    sdBox(bp - float3(-0.0024, -0.012, 0.0), float3(0.0011, 0.060, 0.0035)));
                blade = max(blade, -fuller);
                return u(poly, float2(blade, 1.0));
            }

            // 卡尔·古斯塔夫：粗管、前口一圈通气孔、侧上方圆瞄具。瞄具和管身相离。
            float2 MapCannon(float3 p)
            {
                float tube = sdCylZ(p - float3(0.0, 0.0, 0.02), 0.26, 0.048);
                tube = max(tube, -sdCylZ(p - float3(0.0, 0.0, 0.02), 0.34, 0.026));
                float front = max(sdCylZ(p - float3(0.0, 0.0, 0.38), 0.048, 0.080), -sdCylZ(p - float3(0.0, 0.0, 0.38), 0.060, 0.032));
                float ports = 1.0;
                for (int i = 0; i < 8; i++)
                {
                    float a = 6.2831853 * (float(i) + 0.5) / 8.0;
                    float3 c = float3(cos(a) * 0.056, sin(a) * 0.056, 0.38);
                    ports = min(ports, sdCylZ(p - c, 0.055, 0.0065));
                }
                front = max(front, -ports);
                float rear = max(sdCylZ(p - float3(0.0, 0.0, -0.34), 0.046, 0.072), -sdCylZ(p - float3(0.0, 0.0, -0.34), 0.058, 0.034));
                float rail = sdRoundBox(p - float3(0.0, 0.058, 0.04), float3(0.010, 0.008, 0.16), 0.002);
                float2 body = float2(min(tube, min(front, min(rear, rail))), 0.0);

                float3 gp = rotX(p - float3(0.0, -0.055, 0.00), 0.20);
                float grip = sdRoundBox(gp, float3(0.016, 0.046, 0.018), 0.006);
                float pad = sdRoundBox(p - float3(0.0, -0.015, -0.42), float3(0.034, 0.042, 0.016), 0.004);
                body = u(body, float2(min(grip, pad), 0.0));

                float3 eyeC = float3(-0.078, 0.102, -0.012);
                float eye = max(sdCylZ(p - eyeC, 0.012, 0.018), -sdCylZ(p - eyeC, 0.016, 0.013));
                float housing = sdRoundBox(p - float3(-0.078, 0.102, 0.028), float3(0.016, 0.016, 0.028), 0.004);
                housing = max(housing, -sdCylZ(p - float3(-0.078, 0.102, 0.04), 0.09, 0.014));
                float mount = sdRoundBox(p - float3(-0.046, 0.067, 0.016), float3(0.026, 0.019, 0.010), 0.003);
                float2 metal = float2(min(eye, min(housing, mount)), 1.0);

                float2 gun = u(body, metal);
                gun = u(gun, float2(sdCylZ(p - eyeC, 0.0008, 0.0124), 2.0));
                return gun;
            }

            // 长管反器材。镜管架在机匣上方，和枪管留出空隙，不切进圆孔。
            float2 MapSniper(float3 p)
            {
                float barrel = sdCylZ(p - float3(0.0, 0.0, 0.28), 0.42, 0.011);
                float brake = sdCylZ(p - float3(0.0, 0.0, 0.70), 0.028, 0.020);
                brake = max(brake, -sdBox(p - float3(0.0, 0.0, 0.70), float3(0.032, 0.006, 0.014)));
                float2 metal = float2(min(barrel, brake), 1.0);

                float recv = sdRoundBox(p - float3(0.0, 0.006, -0.04), float3(0.040, 0.034, 0.20), 0.008);
                float hg = sdRoundBox(p - float3(0.0, 0.026, 0.24), float3(0.026, 0.014, 0.20), 0.004);
                float slots = 1.0;
                for (int i = 0; i < 7; i++)
                {
                    float z = 0.10 + float(i) * 0.042;
                    slots = min(slots, sdBox(p - float3(0.0, 0.040, z), float3(0.007, 0.006, 0.008)));
                }
                hg = max(hg, -slots);
                float lowRail = sdRoundBox(p - float3(0.0, -0.020, 0.30), float3(0.008, 0.005, 0.09), 0.0015);
                float teeth = 1.0;
                for (int t = 0; t < 5; t++)
                    teeth = min(teeth, sdBox(p - float3(0.0, -0.026, 0.22 + float(t) * 0.020), float3(0.007, 0.003, 0.004)));
                float mag = sdRoundBox(p - float3(0.0, -0.070, -0.02), float3(0.028, 0.064, 0.040), 0.003);
                float3 gp = rotX(p - float3(0.0, -0.02, -0.16), 0.35);
                float grip = sdRoundBox(gp, float3(0.014, 0.048, 0.016), 0.006);
                float topBar = sdRoundBox(p - float3(0.0, 0.030, -0.32), float3(0.014, 0.008, 0.18), 0.003);
                float lowBar = sdRoundBox(p - float3(0.0, -0.016, -0.36), float3(0.010, 0.008, 0.14), 0.003);
                float3 braceP = rotX(p - float3(0.0, 0.006, -0.44), -0.62);
                float brace = sdRoundBox(braceP, float3(0.008, 0.006, 0.07), 0.002);
                float butt = sdRoundBox(p - float3(0.0, 0.006, -0.52), float3(0.026, 0.050, 0.012), 0.003);
                float mono = sdCylY(p - float3(0.0, -0.09, -0.48), 0.05, 0.006);
                float foot = sdCylZ(p - float3(0.0, -0.145, -0.48), 0.004, 0.012);
                float2 poly = float2(min(recv, min(hg, min(lowRail, min(mag, min(grip, min(topBar, min(lowBar, min(brace, min(butt, min(mono, foot)))))))))), 0.0);
                poly = cut(poly, teeth);

                float3 eyeC = float3(0.0, 0.092, -0.070);
                float z0 = -0.078;
                float z1 = 0.06;
                float tz = saturate((p.z - z0) / (z1 - z0));
                float inner = lerp(0.020, 0.032, tz);
                float radial = length(p.xy - float2(0.0, 0.092));
                float2 wall = float2(max(inner - radial, radial - (inner + 0.004)), max(z0 - p.z, p.z - z1));
                float tube = min(max(wall.x, wall.y), 0.0) + length(max(wall, 0.0));
                float mount = sdRoundBox(p - float3(0.0, 0.050, -0.04), float3(0.007, 0.016, 0.028), 0.002);
                float elev = sdCylY(p - float3(0.0, 0.128, -0.04), 0.007, 0.006);
                float wind = sdCylX(p - float3(0.030, 0.092, -0.03), 0.005, 0.0045);
                metal = u(metal, float2(min(tube, min(mount, min(elev, wind))), 1.0));

                float2 gun = u(metal, poly);
                gun = u(gun, float2(sdCylZ(p - eyeC, 0.0008, 0.0192), 2.0));
                return gun;
            }

            float2 Map(float3 p)
            {
                if (_Kind < 0.5) return MapKnife(p);
                if (_Kind < 1.5) return MapCannon(p);
                return MapSniper(p);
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
                float3 bmin = float3(-0.05, -0.10, -0.05);
                float3 bmax = float3(0.05, 0.28, 0.05);
                if (_Kind >= 0.5 && _Kind < 1.5)
                {
                    bmin = float3(-0.13, -0.18, -0.48);
                    bmax = float3(0.11, 0.16, 0.52);
                }
                else if (_Kind >= 1.5)
                {
                    bmin = float3(-0.07, -0.18, -0.56);
                    bmax = float3(0.07, 0.16, 0.78);
                }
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

            float ScopeScale(float2 uv)
            {
                float barV = smoothstep(0.00045, 0.00010, abs(uv.x)) * smoothstep(0.0016, 0.0026, abs(uv.y)) * step(abs(uv.y), 0.011);
                float barH = smoothstep(0.00045, 0.00010, abs(uv.y)) * smoothstep(0.0016, 0.0026, abs(uv.x)) * step(abs(uv.x), 0.011);
                float fine = smoothstep(0.00016, 0.00004, abs(uv.x)) * step(abs(uv.y), 0.0028);
                fine = max(fine, smoothstep(0.00016, 0.00004, abs(uv.y)) * step(abs(uv.x), 0.0028));
                float marks = 0.0;
                for (int i = 1; i <= 4; i++)
                {
                    float o = 0.0017 * float(i);
                    float len = fmod(float(i), 2.0) < 0.5 ? 0.00135 : 0.00075;
                    marks = max(marks, smoothstep(0.00018, 0.00004, abs(abs(uv.y) - o)) * step(abs(uv.x), len));
                    marks = max(marks, smoothstep(0.00018, 0.00004, abs(abs(uv.x) - o)) * step(abs(uv.y), len * 0.65));
                }
                float dotC = smoothstep(0.00055, 0.00012, length(uv));
                return saturate(barV + barH + fine + marks + dotC);
            }

            float3 PaintReticle(float3 glass, float2 uv)
            {
                if (_Kind >= 1.5)
                    return lerp(glass, float3(0.02, 0.02, 0.02), ScopeScale(uv));
                return lerp(glass, float3(0.25, 1.0, 0.45), SightDot(uv));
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
                float3 glassP = OpticCenter();
                [loop]
                for (int s = 0; s < 96; s++)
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
                float panels = Groove(p.z, 0.004) * side;
                float aoLine = lerp(1.0, 0.55, saturate(panels));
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
                    float3 scene = tex2Dproj(_OrdnanceLensGrab, UNITY_PROJ_COORD(i.grab)).rgb;
                    float3 glass = lerp(FilterBlue(scene), float3(1.0, 0.90, 0.64), 0.07);
                    glass += _CoatColor.rgb * fres * 0.40;
                    glass += SampleEnv(reflect(-vW, nShade), 0.06) * fres * 0.22;
                    if (matId < 2.5)
                    {
                        float3 bore = normalize(mul((float3x3)unity_ObjectToWorld, float3(0.0, 0.0, 1.0)));
                        float3 optic = OpticCenter();
                        float3 glassW = mul(unity_ObjectToWorld, float4(optic, 1.0)).xyz;
                        float tp = dot(glassW - _WorldSpaceCameraPos, bore);
                        float3 objDot = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos + bore * tp, 1.0)).xyz;
                        glass = PaintReticle(glass, p.xy - objDot.xy);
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
                }

                if (throughGlass && hit)
                {
                    float3 bore = normalize(mul((float3x3)unity_ObjectToWorld, float3(0.0, 0.0, 1.0)));
                    float3 optic = OpticCenter();
                    float3 glassW = mul(unity_ObjectToWorld, float4(optic, 1.0)).xyz;
                    float tp = dot(glassW - _WorldSpaceCameraPos, bore);
                    float3 objDot = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos + bore * tp, 1.0)).xyz;
                    col = lerp(FilterBlue(col), float3(1.0, 0.90, 0.64), 0.07);
                    col = PaintReticle(col, glassP.xy - objDot.xy);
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
