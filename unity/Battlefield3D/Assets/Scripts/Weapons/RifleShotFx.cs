using System.Collections.Generic;
using UnityEngine;
using Battlefield3D.Core;
using Battlefield3D.Match;

namespace Battlefield3D.Combat
{
    public enum ImpactSurface
    {
        Concrete,
        Metal,
        Dirt,
        Flesh
    }

    /// <summary>
    /// 步枪枪口焰、短曳光、按表面区分的命中扬尘、碎屑、火星和弹坑。贴图运行时生成，粒子和弹坑走对象池。
    /// </summary>
    public class RifleShotFx : MonoBehaviour
    {
        const int MaxHoles = 40;
        const int MaxFlashes = 8;
        const int MaxImpacts = 10;
        const float HoleLife = 15f;
        const float ImpactLife = 0.72f;

        public static RifleShotFx Instance { get; private set; }

        readonly Stack<Flash> flashes = new Stack<Flash>(MaxFlashes);
        readonly Stack<Impact> impacts = new Stack<Impact>(MaxImpacts);
        readonly List<Flash> liveFlashes = new List<Flash>(MaxFlashes);
        readonly List<Impact> liveImpacts = new List<Impact>(MaxImpacts);
        readonly Hole[] holes = new Hole[MaxHoles];
        int holeCount;
        int holeCursor;

        Material starMat;
        Material flameMat;
        Material smokeMat;
        Material sparkMat;
        Material dustMat;
        Material debrisMat;
        Material holeMat;
        Material metalHoleMat;
        Material mudHoleMat;
        Texture2D starTex;
        Texture2D softTex;
        Texture2D holeTex;
        Texture2D dustTex;
        Texture2D metalHoleTex;
        Texture2D mudTex;
        Mesh quad;
        Mesh chip;
        AnimationCurve dustBrake;
        Gradient sparkFade;
        Gradient dustFade;
        Gradient debrisFade;

        public static void PlayMuzzleFlash(Transform muzzle)
        {
            if (!muzzle) return;
            Ensure().DoMuzzle(muzzle);
        }

        public static void SpawnImpact(Vector3 point, Vector3 normal)
        {
            SpawnImpact(point, normal, null);
        }

        public static void SpawnImpact(Vector3 point, Vector3 normal, Collider hitCollider)
        {
            if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
            Ensure().DoImpact(point, normal.normalized, hitCollider);
        }

        static RifleShotFx Ensure()
        {
            if (Instance) return Instance;
            var go = new GameObject("RifleShotFx");
            return go.AddComponent<RifleShotFx>();
        }

        void Awake()
        {
            if (Instance && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            quad = WithWhiteColors(FxPool.GetMesh(PrimitiveType.Quad));
            chip = ChipMesh();
            softTex = SoftCircle(64);
            starTex = Star(64);
            holeTex = BulletHole(128);
            dustTex = DustGrain(128);
            metalHoleTex = MetalDent(128);
            mudTex = MudMark(128);
            dustBrake = new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(0.12f, 1f),
                new Keyframe(0.22f, 0.05f),
                new Keyframe(1f, 0f));
            sparkFade = FadeGradient(0.15f, 0.72f);
            dustFade = FadeGradient(0.35f, 1f);
            debrisFade = FadeGradient(0.55f, 1f);

            var add = AdditiveShader();
            var cut = CutoutShader();
            var dustShader = Shader.Find("Battlefield3D/ImpactDust") ?? cut;
            starMat = new Material(add) { mainTexture = starTex, color = new Color(1f, 0.9f, 0.55f, 1f) };
            flameMat = new Material(add) { mainTexture = softTex, color = new Color(1f, 0.55f, 0.12f, 1f) };
            sparkMat = new Material(add) { mainTexture = softTex, color = Color.white };
            smokeMat = new Material(add) { mainTexture = softTex, color = new Color(0.72f, 0.7f, 0.66f, 0.35f) };
            dustMat = new Material(dustShader) { mainTexture = dustTex, color = Color.white };
            if (dustMat.HasProperty("_Hole")) dustMat.SetFloat("_Hole", 0.2f);
            var chunkShader = Shader.Find("Battlefield3D/ImpactChunk") ?? cut;
            debrisMat = new Material(chunkShader) { color = Color.white };
            holeMat = new Material(cut) { mainTexture = holeTex, color = Color.white };
            metalHoleMat = new Material(cut) { mainTexture = metalHoleTex, color = Color.white };
            mudHoleMat = new Material(cut) { mainTexture = mudTex, color = Color.white };
            ProceduralImpactAudio.Ensure();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            var cam = MatchContext.GetCamera();
            for (int i = liveFlashes.Count - 1; i >= 0; i--)
            {
                var f = liveFlashes[i];
                f.age += dt;
                if (cam)
                    FaceFlash(f, cam.transform);
                if (f.light)
                    f.light.intensity = Mathf.Lerp(7f, 0f, Mathf.Clamp01(f.age / 0.06f));
                if (f.age < 0.12f) continue;
                f.go.SetActive(false);
                liveFlashes.RemoveAt(i);
                if (flashes.Count < MaxFlashes) flashes.Push(f);
            }

            for (int i = liveImpacts.Count - 1; i >= 0; i--)
            {
                var hit = liveImpacts[i];
                hit.age += dt;
                if (hit.age < ImpactLife) continue;
                hit.go.SetActive(false);
                liveImpacts.RemoveAt(i);
                if (impacts.Count < MaxImpacts) impacts.Push(hit);
            }

            for (int i = 0; i < holeCount; i++)
            {
                var h = holes[i];
                if (!h.go || !h.go.activeSelf) continue;
                h.age += dt;
                float fade = h.age < HoleLife - 1.4f ? 1f : Mathf.Clamp01((HoleLife - h.age) / 1.4f);
                var c = h.tint;
                c.a = fade;
                h.block.SetColor("_Color", c);
                h.renderer.SetPropertyBlock(h.block);
                if (h.age < HoleLife) continue;
                h.go.SetActive(false);
            }
        }

        void DoMuzzle(Transform muzzle)
        {
            Flash f = flashes.Count > 0 ? flashes.Pop() : CreateFlash();
            f.age = 0f;
            f.go.SetActive(true);
            f.go.transform.SetPositionAndRotation(muzzle.position, muzzle.rotation);
            f.starSpin = Random.Range(0f, 360f);
            f.flameSpin = Random.Range(0f, 360f);
            var cam = MatchContext.GetCamera();
            if (cam) FaceFlash(f, cam.transform);
            float s = Random.Range(0.85f, 1.15f);
            f.star.localScale = Vector3.one * (0.22f * s);
            f.flame.localScale = Vector3.one * (0.16f * s);
            if (f.light)
            {
                f.light.enabled = true;
                f.light.intensity = 7f;
            }
            if (f.smoke)
            {
                f.smoke.Clear(true);
                f.smoke.Play(true);
            }
            liveFlashes.Add(f);
        }

        void DoImpact(Vector3 point, Vector3 normal, Collider hitCollider)
        {
            ImpactSurface surface = Classify(hitCollider, normal);
            Impact hit;
            if (impacts.Count > 0)
                hit = impacts.Pop();
            else if (liveImpacts.Count >= MaxImpacts)
            {
                hit = liveImpacts[0];
                liveImpacts.RemoveAt(0);
                hit.go.SetActive(false);
            }
            else
                hit = CreateImpact();

            hit.age = 0f;
            hit.go.SetActive(true);
            hit.go.transform.SetPositionAndRotation(point + normal * 0.02f, Quaternion.LookRotation(normal));
            ApplySurface(hit, surface);
            liveImpacts.Add(hit);
            if (surface != ImpactSurface.Flesh)
                PlaceHole(point, normal, surface);
            ProceduralImpactAudio.Play(point, surface);
        }

        void ApplySurface(Impact hit, ImpactSurface surface)
        {
            switch (surface)
            {
                case ImpactSurface.Metal:
                    TuneSparks(hit.sparks, 24, 9f, 18f, 0.48f, 1.5f, 0.02f, 0.045f,
                        new Color(1f, 0.96f, 0.7f), new Color(1f, 0.7f, 0.18f), 6f, true, 0.62f);
                    TuneDust(hit.dust, 0, 8f, 12f, 0.4f, 0.1f, 24f, 0.05f, 0.12f, Color.gray, Color.gray);
                    TuneDebris(hit.debris, 5, 4f, 8f, 2.4f, new Color(0.75f, 0.72f, 0.64f), new Color(0.4f, 0.38f, 0.34f));
                    break;
                case ImpactSurface.Dirt:
                    TuneSparks(hit.sparks, 2, 3f, 6f, 0.28f, 1.4f, 0.02f, 0.04f,
                        new Color(0.7f, 0.5f, 0.22f), new Color(0.4f, 0.28f, 0.1f), 1.4f, false, 0.2f);
                    TuneDust(hit.dust, 16, 6f, 11f, 0.55f, 1.15f, 74f, 0.08f, 0.26f,
                        new Color(0.62f, 0.45f, 0.22f), new Color(0.28f, 0.36f, 0.14f));
                    TuneDebris(hit.debris, 8, 4.5f, 9f, 2.8f, new Color(0.48f, 0.32f, 0.14f), new Color(0.2f, 0.34f, 0.12f));
                    break;
                case ImpactSurface.Flesh:
                    TuneSparks(hit.sparks, 12, 6f, 13f, 0.22f, 0.35f, 0.018f, 0.05f,
                        new Color(1f, 0.97f, 0.82f), new Color(1f, 0.5f, 0.16f), 2.4f, false, 0.2f);
                    TuneDust(hit.dust, 0, 6f, 10f, 0.3f, 0.1f, 30f, 0.04f, 0.1f, Color.white, Color.white);
                    TuneDebris(hit.debris, 0, 3f, 6f, 2f, Color.gray, Color.gray);
                    break;
                default:
                    TuneSparks(hit.sparks, 7, 6f, 12f, 0.38f, 1.8f, 0.025f, 0.055f,
                        new Color(1f, 0.74f, 0.24f), new Color(1f, 0.4f, 0.08f), 2.6f, true, 0.4f);
                    TuneDust(hit.dust, 14, 10f, 16f, 0.42f, 0.15f, 26f, 0.05f, 0.16f,
                        new Color(0.8f, 0.78f, 0.74f), new Color(0.46f, 0.44f, 0.4f));
                    TuneDebris(hit.debris, 6, 3.5f, 8f, 2.6f, new Color(0.58f, 0.56f, 0.52f), new Color(0.32f, 0.3f, 0.28f));
                    break;
            }
        }

        void TuneSparks(ParticleSystem ps, short count, float speedMin, float speedMax, float life, float gravity,
            float sizeMin, float sizeMax, Color a, Color b, float stretch, bool bounce, float bounceAmt)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.startLifetime = life;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.gravityModifier = new ParticleSystem.MinMaxCurve(gravity);
            var shape = ps.shape;
            shape.angle = 38f;
            var col = ps.collision;
            col.enabled = bounce;
            col.bounce = new ParticleSystem.MinMaxCurve(bounceAmt);
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.lengthScale = stretch;
            Fire(ps, count);
        }

        void TuneDust(ParticleSystem ps, short count, float speedMin, float speedMax, float life, float gravity,
            float angle, float sizeMin, float sizeMax, Color a, Color b)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.startLifetime = life;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.gravityModifier = new ParticleSystem.MinMaxCurve(gravity);
            var shape = ps.shape;
            shape.angle = angle;
            Fire(ps, count);
        }

        void TuneDebris(ParticleSystem ps, short count, float speedMin, float speedMax, float gravity, Color a, Color b)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.gravityModifier = new ParticleSystem.MinMaxCurve(gravity);
            var col = ps.collision;
            col.enabled = count > 0;
            Fire(ps, count);
        }

        static void Fire(ParticleSystem ps, short count)
        {
            if (!ps) return;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            if (count <= 0)
            {
                renderer.enabled = false;
                return;
            }
            renderer.enabled = true;
            var emission = ps.emission;
            var burst = emission.GetBurst(0);
            burst.count = new ParticleSystem.MinMaxCurve(count);
            emission.SetBurst(0, burst);
            ps.Play();
        }

        void PlaceHole(Vector3 point, Vector3 normal, ImpactSurface surface)
        {
            Hole h;
            if (holeCount < MaxHoles)
            {
                h = CreateHole();
                holes[holeCount++] = h;
            }
            else
            {
                h = holes[holeCursor];
                holeCursor = (holeCursor + 1) % MaxHoles;
            }
            h.age = 0f;
            h.go.SetActive(true);
            float scaleMin;
            float scaleMax;
            Material mat;
            Color tint;
            switch (surface)
            {
                case ImpactSurface.Metal:
                    mat = metalHoleMat;
                    tint = Color.white;
                    scaleMin = 0.045f;
                    scaleMax = 0.07f;
                    break;
                case ImpactSurface.Dirt:
                    mat = mudHoleMat;
                    tint = new Color(0.55f, 0.4f, 0.22f, 1f);
                    scaleMin = 0.14f;
                    scaleMax = 0.2f;
                    break;
                default:
                    mat = holeMat;
                    tint = Color.white;
                    scaleMin = 0.09f;
                    scaleMax = 0.13f;
                    break;
            }
            h.renderer.sharedMaterial = mat;
            h.tint = tint;
            Vector3 up = Mathf.Abs(normal.y) > 0.92f ? Vector3.forward : Vector3.up;
            h.go.transform.SetPositionAndRotation(
                point + normal * 0.014f,
                Quaternion.LookRotation(-normal, up) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            h.go.transform.localScale = Vector3.one * Random.Range(scaleMin, scaleMax);
            h.block.SetColor("_Color", tint);
            h.renderer.SetPropertyBlock(h.block);
        }

        static ImpactSurface Classify(Collider col, Vector3 normal)
        {
            if (!col) return ImpactSurface.Concrete;
            if (col.GetComponentInParent<HealthComponent>() || col.GetComponentInParent<TeamComponent>())
                return ImpactSurface.Flesh;
            if (col.GetComponentInParent<VehicleController>())
                return ImpactSurface.Metal;
            if (col is TerrainCollider)
                return normal.y < 0.45f ? ImpactSurface.Concrete : ImpactSurface.Dirt;

            if (NameHas(col, "metal") || NameHas(col, "iron") || NameHas(col, "steel") || NameHas(col, "vehicle") || NameHas(col, "gate"))
                return ImpactSurface.Metal;
            if (NameHas(col, "dirt") || NameHas(col, "grass") || NameHas(col, "soil") || NameHas(col, "sand") || NameHas(col, "mud") || NameHas(col, "terrain"))
                return ImpactSurface.Dirt;
            string layer = LayerMask.LayerToName(col.gameObject.layer);
            if (Has(layer, "metal") || Has(layer, "vehicle"))
                return ImpactSurface.Metal;
            if (Has(layer, "dirt") || Has(layer, "grass") || Has(layer, "water"))
                return ImpactSurface.Dirt;
            if (Has(col.tag, "metal") || Has(col.tag, "vehicle"))
                return ImpactSurface.Metal;
            if (Has(col.tag, "dirt") || Has(col.tag, "grass") || Has(col.tag, "enemy") || Has(col.tag, "player"))
            {
                if (Has(col.tag, "enemy") || Has(col.tag, "player"))
                    return ImpactSurface.Flesh;
                return ImpactSurface.Dirt;
            }

            var phys = col.sharedMaterial;
            if (phys)
            {
                if (Has(phys.name, "metal") || Has(phys.name, "iron") || Has(phys.name, "steel"))
                    return ImpactSurface.Metal;
                if (Has(phys.name, "dirt") || Has(phys.name, "grass") || Has(phys.name, "mud") || Has(phys.name, "soil"))
                    return ImpactSurface.Dirt;
                if (Has(phys.name, "flesh") || Has(phys.name, "body"))
                    return ImpactSurface.Flesh;
            }
            return ImpactSurface.Concrete;
        }

        static bool NameHas(Collider col, string key)
        {
            Transform t = col.transform;
            for (int depth = 0; depth < 3 && t; depth++)
            {
                if (Has(t.name, key)) return true;
                t = t.parent;
            }
            return false;
        }

        static bool Has(string text, string key)
        {
            return !string.IsNullOrEmpty(text) && text.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        Flash CreateFlash()
        {
            var go = new GameObject("MuzzleFlash");
            go.transform.SetParent(transform, false);
            var f = new Flash { go = go };
            f.star = Quad("Star", go.transform, starMat, 0.22f);
            f.flame = Quad("Flame", go.transform, flameMat, 0.16f);
            f.smoke = OneShot(go.transform, "MuzzleSmoke", smokeMat, 4, 0.28f, 0.45f, 0.12f, 0.4f, new Color(0.7f, 0.68f, 0.64f, 0.35f), false);
            var lightGo = new GameObject("FlashLight");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0f, 0.12f);
            f.light = lightGo.AddComponent<Light>();
            f.light.type = LightType.Point;
            f.light.color = new Color(1f, 0.62f, 0.22f);
            f.light.range = 2.8f;
            f.light.shadows = LightShadows.None;
            go.SetActive(false);
            return f;
        }

        Impact CreateImpact()
        {
            var go = new GameObject("Impact");
            go.transform.SetParent(transform, false);
            var hit = new Impact { go = go };
            hit.sparks = MakeSparks(go.transform);
            hit.dust = MakeDust(go.transform);
            hit.debris = MakeDebris(go.transform);
            go.SetActive(false);
            return hit;
        }

        ParticleSystem MakeSparks(Transform parent)
        {
            var ps = NewSystem(parent, "Sparks", 36, sparkMat, ParticleSystemRenderMode.Stretch);
            var main = ps.main;
            main.startLifetime = 0.38f;
            main.gravityModifier = new ParticleSystem.MinMaxCurve(1.6f);
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 0.02f;
            var over = ps.colorOverLifetime;
            over.enabled = true;
            over.color = new ParticleSystem.MinMaxGradient(sparkFade);
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.dampen = new ParticleSystem.MinMaxCurve(0.42f);
            col.bounce = new ParticleSystem.MinMaxCurve(0.4f);
            col.lifetimeLoss = new ParticleSystem.MinMaxCurve(0.22f);
            col.radiusScale = 0.2f;
            col.quality = ParticleSystemCollisionQuality.Low;
            col.sendCollisionMessages = false;
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.lengthScale = 2.6f;
            renderer.velocityScale = 0.05f;
            return ps;
        }

        ParticleSystem MakeDust(Transform parent)
        {
            var ps = NewSystem(parent, "Dust", 24, dustMat, ParticleSystemRenderMode.Billboard);
            var main = ps.main;
            main.startLifetime = 0.45f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = new ParticleSystem.MinMaxCurve(0.15f);
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 26f;
            shape.radius = 0.03f;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, dustBrake);
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.55f),
                new Keyframe(0.25f, 1f),
                new Keyframe(1f, 1.25f)));
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(0f);
            rot.y = new ParticleSystem.MinMaxCurve(0f);
            rot.z = new ParticleSystem.MinMaxCurve(-1.4f, 1.4f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.45f;
            noise.frequency = 1.6f;
            noise.scrollSpeed = 0.35f;
            noise.damping = true;
            noise.quality = ParticleSystemNoiseQuality.Low;
            var over = ps.colorOverLifetime;
            over.enabled = true;
            over.color = new ParticleSystem.MinMaxGradient(dustFade);
            return ps;
        }

        ParticleSystem MakeDebris(Transform parent)
        {
            var ps = NewSystem(parent, "Debris", 10, debrisMat, ParticleSystemRenderMode.Mesh);
            var main = ps.main;
            main.startLifetime = 0.58f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.028f, 0.055f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = new ParticleSystem.MinMaxCurve(2.6f);
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 32f;
            shape.radius = 0.02f;
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.dampen = new ParticleSystem.MinMaxCurve(0.38f);
            col.bounce = new ParticleSystem.MinMaxCurve(0.4f);
            col.lifetimeLoss = new ParticleSystem.MinMaxCurve(0.16f);
            col.radiusScale = 0.45f;
            col.quality = ParticleSystemCollisionQuality.Low;
            col.sendCollisionMessages = false;
            var over = ps.colorOverLifetime;
            over.enabled = true;
            over.color = new ParticleSystem.MinMaxGradient(debrisFade);
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.mesh = chip;
            renderer.alignment = ParticleSystemRenderSpace.View;
            return ps;
        }

        static void FaceFlash(Flash f, Transform cam)
        {
            Quaternion face = cam.rotation;
            if (f.star) f.star.rotation = face * Quaternion.Euler(0f, 0f, f.starSpin);
            if (f.flame) f.flame.rotation = face * Quaternion.Euler(0f, 0f, f.flameSpin);
        }

        static ParticleSystem NewSystem(Transform parent, string name, int max, Material mat, ParticleSystemRenderMode mode)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.2f;
            main.startLifetime = 0.4f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 8f);
            main.startSize = 0.08f;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)1) });
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            if (mat) renderer.sharedMaterial = mat;
            renderer.renderMode = mode;
            renderer.enableGPUInstancing = false;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.SetActive(true);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        static Gradient FadeGradient(float hold, float end)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, hold), new GradientAlphaKey(0f, end) });
            return g;
        }

        Hole CreateHole()
        {
            var go = new GameObject("BulletHole");
            go.transform.SetParent(transform, false);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = quad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = holeMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var h = new Hole { go = go, renderer = r, block = new MaterialPropertyBlock(), tint = Color.white };
            go.SetActive(false);
            return h;
        }

        Transform Quad(string name, Transform parent, Material mat, float scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        ParticleSystem OneShot(Transform parent, string name, Material mat, short count, float size, float life, float speedMin, float speedMax, Color color, bool sparks)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.15f;
            main.startLifetime = life;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = size;
            main.startColor = color;
            main.maxParticles = count + 4;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            if (sparks) main.gravityModifier = new ParticleSystem.MinMaxCurve(1.6f);
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, count) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = sparks ? 0.02f : 0.05f;
            var over = ps.colorOverLifetime;
            over.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(color, 0f), new GradientColorKey(color * 0.4f, 1f) },
                new[] { new GradientAlphaKey(color.a, 0f), new GradientAlphaKey(0f, 1f) });
            over.color = new ParticleSystem.MinMaxGradient(g);
            if (sparks)
            {
                var collision = ps.collision;
                collision.enabled = true;
                collision.type = ParticleSystemCollisionType.World;
                collision.mode = ParticleSystemCollisionMode.Collision3D;
                collision.dampen = new ParticleSystem.MinMaxCurve(0.4f);
                collision.bounce = new ParticleSystem.MinMaxCurve(0.35f);
                collision.lifetimeLoss = new ParticleSystem.MinMaxCurve(0.25f);
                collision.radiusScale = 0.2f;
                collision.quality = ParticleSystemCollisionQuality.Medium;
                collision.sendCollisionMessages = false;
            }
            else
            {
                var sizeOver = ps.sizeOverLifetime;
                sizeOver.enabled = true;
                sizeOver.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.8f)));
            }
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            if (mat) renderer.sharedMaterial = mat;
            renderer.enableGPUInstancing = false;
            renderer.renderMode = sparks ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (sparks)
            {
                renderer.lengthScale = 2.2f;
                renderer.velocityScale = 0.04f;
            }
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.SetActive(true);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        static Shader AdditiveShader()
        {
            return FirstSupported(
                "Battlefield3D/FxAdditive",
                "Sprites/Default",
                "UI/Default",
                "Unlit/Transparent");
        }

        static Shader FirstSupported(params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                var s = Shader.Find(names[i]);
                if (s && s.isSupported && s.name != "Hidden/InternalErrorShader")
                    return s;
            }
            return Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default");
        }

        static Shader CutoutShader()
        {
            return Shader.Find("Sprites/Default")
                ?? Shader.Find("Unlit/Transparent")
                ?? Shader.Find("Legacy Shaders/Transparent/Diffuse");
        }

        static Mesh WithWhiteColors(Mesh src)
        {
            var m = Instantiate(src);
            m.name = src.name + "_VC";
            var cols = new Color[m.vertexCount];
            for (int i = 0; i < cols.Length; i++)
                cols[i] = Color.white;
            m.colors = cols;
            return m;
        }

        static Mesh ChipMesh()
        {
            var m = new Mesh { name = "DebrisChip" };
            m.vertices = new[]
            {
                new Vector3(0f, 0.55f, 0.05f),
                new Vector3(-0.48f, -0.22f, 0.28f),
                new Vector3(0.52f, -0.16f, 0.12f),
                new Vector3(0.04f, -0.08f, -0.5f)
            };
            m.uv = new[]
            {
                new Vector2(0.5f, 1f),
                new Vector2(0f, 0f),
                new Vector2(1f, 0.1f),
                new Vector2(0.45f, 0.15f)
            };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 3, 1, 1, 3, 2 };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        public static Texture2D SoftCircle(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f;
                    float dy = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    a = a * a * (3f - 2f * a);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        public static Texture2D Star(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f;
                    float dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);
                    float ray = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 2f)), 8f) + Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 2f + 1.57f)), 14f);
                    float a = Mathf.Clamp01(ray * Mathf.Clamp01(1f - r) + Mathf.Clamp01(0.35f - r) * 2f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        public static Texture2D BulletHole(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f;
                    float dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = 0f;
                    float shade = 1f;
                    if (r < 0.16f)
                    {
                        a = 1f;
                        shade = 0.02f;
                    }
                    else if (r < 0.42f)
                    {
                        float t = (r - 0.16f) / 0.26f;
                        a = 1f - t * 0.35f;
                        shade = Mathf.Lerp(0.05f, 0.22f, t);
                    }
                    else if (r < 0.72f)
                    {
                        float t = (r - 0.42f) / 0.30f;
                        a = (1f - t) * 0.55f;
                        shade = Mathf.Lerp(0.28f, 0.45f, t);
                    }
                    byte c = (byte)(shade * 255f);
                    px[y * n + x] = new Color32(c, (byte)(c * 0.9f), (byte)(c * 0.75f), (byte)(Mathf.Clamp01(a) * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        public static Texture2D DustGrain(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            float inv = 1f / Mathf.Max(1, n - 1);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x * inv;
                    float v = y * inv;
                    float nx = Fbm(u * 5f, v * 5f);
                    float ny = Fbm(u * 5f + 3.2f, v * 5f + 7.1f);
                    float dx = u * 2f - 1f + (nx - 0.5f) * 0.7f;
                    float dy = v * 2f - 1f + (ny - 0.5f) * 0.7f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float hi = Fbm(u * 16f, v * 16f);
                    float mid = Fbm(u * 3.2f, v * 3.2f);
                    float edge = 1f - Mathf.SmoothStep(0.28f, 0.92f, r + (hi - 0.5f) * 0.45f);
                    float hole = hi < 0.34f && r > 0.1f ? 0.05f : 1f;
                    float light = Mathf.Lerp(0.32f, 1f, mid);
                    light *= Mathf.Lerp(0.5f, 1.15f, Mathf.Clamp01(0.55f + dx * 0.35f));
                    float a = Mathf.Clamp01(edge * hole);
                    byte c = (byte)(Mathf.Clamp01(light) * 255f);
                    px[y * n + x] = new Color32(c, c, c, (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        public static Texture2D MetalDent(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f;
                    float dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float shade = 0.15f;
                    float a = 0f;
                    if (r < 0.07f)
                    {
                        shade = 0.08f;
                        a = 0.95f;
                    }
                    else if (r < 0.16f)
                    {
                        float t = (r - 0.07f) / 0.09f;
                        shade = Mathf.Lerp(0.15f, 0.95f, t);
                        a = 0.9f;
                    }
                    else if (r < 0.28f)
                    {
                        float t = (r - 0.16f) / 0.12f;
                        shade = Mathf.Lerp(0.85f, 0.35f, t);
                        a = (1f - t) * 0.7f;
                    }
                    byte c = (byte)(Mathf.Clamp01(shade) * 255f);
                    px[y * n + x] = new Color32(c, (byte)(c * 0.96f), (byte)(c * 0.82f), (byte)(Mathf.Clamp01(a) * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        public static Texture2D MudMark(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            float inv = 1f / Mathf.Max(1, n - 1);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x * inv;
                    float v = y * inv;
                    float dx = u * 2f - 1f;
                    float dy = v * 2f - 1f;
                    float warp = Fbm(u * 6f, v * 6f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy) + (warp - 0.5f) * 0.35f;
                    float a = Mathf.Clamp01(1f - Mathf.SmoothStep(0.2f, 0.85f, r));
                    float shade = Mathf.Lerp(0.18f, 0.42f, Mathf.Clamp01(r));
                    byte cr = (byte)(Mathf.Clamp01(shade * 0.85f) * 255f);
                    byte cg = (byte)(Mathf.Clamp01(shade * 0.62f) * 255f);
                    byte cb = (byte)(Mathf.Clamp01(shade * 0.32f) * 255f);
                    px[y * n + x] = new Color32(cr, cg, cb, (byte)(a * 220f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        static float Hash(int x, int y)
        {
            int h = x * 374761393 + y * 668265263;
            h = (h ^ (h >> 13)) * 1274126177;
            return (h & 0x7fffffff) / (float)0x7fffffff;
        }

        static float Noise(float x, float y)
        {
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float tx = x - x0;
            float ty = y - y0;
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            float a = Hash(x0, y0);
            float b = Hash(x0 + 1, y0);
            float c = Hash(x0, y0 + 1);
            float d = Hash(x0 + 1, y0 + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        static float Fbm(float x, float y)
        {
            float f = 0f;
            float a = 0.5f;
            for (int i = 0; i < 4; i++)
            {
                f += a * Noise(x, y);
                x = x * 2.05f + 1.7f;
                y = y * 2.05f + 9.2f;
                a *= 0.5f;
            }
            return f;
        }

        sealed class Flash
        {
            public GameObject go;
            public Transform star;
            public Transform flame;
            public ParticleSystem smoke;
            public Light light;
            public float age;
            public float starSpin;
            public float flameSpin;
        }

        sealed class Impact
        {
            public GameObject go;
            public ParticleSystem sparks;
            public ParticleSystem dust;
            public ParticleSystem debris;
            public float age;
        }

        sealed class Hole
        {
            public GameObject go;
            public Renderer renderer;
            public MaterialPropertyBlock block;
            public Color tint;
            public float age;
        }
    }
}
