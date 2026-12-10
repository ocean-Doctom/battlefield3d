using UnityEngine;
using Battlefield3D.Core;

namespace Battlefield3D.Combat
{
    /// <summary>
    /// 压制炮落点爆炸：火球、冲击波、火星、浓烟、点光源和距离衰减震动。
    /// 粒子和噪声都在运行时配好，不依赖外部贴图。
    /// </summary>
    public class ExplosionVfx : MonoBehaviour
    {
        const float LightDuration = 0.25f;
        const float ShakeDuration = 0.32f;
        const float Life = 2.7f;
        const float ShakeRadius = 18f;
        const float ShakeAmplitude = 0.16f;

        Light pointLight;
        float age;

        public static void Spawn(Vector3 position, Vector3 normal)
        {
            if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
            normal.Normalize();
            var root = new GameObject("Explosion_VFX");
            root.transform.position = position + normal * 0.06f;
            root.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal);

            var fx = root.AddComponent<ExplosionVfx>();
            var light = root.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.58f, 0.18f);
            light.intensity = 16f;
            light.range = 11f;
            light.shadows = LightShadows.None;
            fx.pointLight = light;

            Shader shader = Shader.Find("Battlefield3D/ExplosionFireball");
            Material fire = MakeMat(shader, 0f, 4.5f, new Color(1f, 0.72f, 0.28f, 1f));
            Material smoke = MakeMat(shader, 1f, 1f, new Color(0.35f, 0.30f, 0.26f, 0.85f));
            Material ring = MakeMat(shader, 2f, 2.2f, new Color(1f, 0.78f, 0.42f, 1f));
            BuildFlash(root.transform, fire);
            BuildFireball(root.transform, fire);
            BuildShockwave(root.transform, ring);
            BuildSparks(root.transform, fire);
            BuildSmoke(root.transform, smoke);
        }

        void LateUpdate()
        {
            age += Time.deltaTime;
            if (pointLight)
            {
                float t = Mathf.Clamp01(age / LightDuration);
                pointLight.intensity = Mathf.Lerp(16f, 0f, t * t);
                if (t >= 1f) pointLight.enabled = false;
            }

            Camera cam = MatchContext.GetCamera();
            if (cam && age < ShakeDuration)
            {
                float dist = Vector3.Distance(cam.transform.position, transform.position);
                float atten = 1f - Mathf.Clamp01(dist / ShakeRadius);
                float mag = ShakeAmplitude * atten * (1f - age / ShakeDuration);
                if (mag > 0.0001f)
                    cam.transform.position += Random.insideUnitSphere * mag;
            }

            if (age >= Life)
                Destroy(gameObject);
        }

        static Material MakeMat(Shader shader, float mode, float brightness, Color color)
        {
            if (!shader) shader = Shader.Find("Particles/Additive") ?? Shader.Find("Sprites/Default");
            var m = new Material(shader);
            if (m.HasProperty("_Mode")) m.SetFloat("_Mode", mode);
            if (m.HasProperty("_Brightness")) m.SetFloat("_Brightness", brightness);
            if (m.HasProperty("_NoiseScale")) m.SetFloat("_NoiseScale", mode < 0.5f ? 5.5f : 3.2f);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            else m.color = color;
            return m;
        }

        static ParticleSystem MakeSystem(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = true;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 64;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return ps;
        }

        static void BuildFlash(Transform parent, Material mat)
        {
            var ps = MakeSystem(parent, "CoreFlash");
            var main = ps.main;
            main.duration = 0.08f;
            main.startLifetime = 0.08f;
            main.startSpeed = 0f;
            main.startSize = 2.6f;
            main.startColor = new Color(6f, 5.4f, 3.8f, 1f);
            main.maxParticles = 4;
            Burst(ps, 2);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(new Color(6f, 5.2f, 3.6f), new Color(2f, 0.7f, 0.15f), 1f, 0f);
            Assign(ps, mat, ParticleSystemRenderMode.Billboard);
        }

        static void BuildFireball(Transform parent, Material mat)
        {
            var ps = MakeSystem(parent, "Fireball");
            var main = ps.main;
            main.duration = 0.32f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.32f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.7f, 1.5f);
            main.startColor = new Color(4.2f, 2.4f, 0.7f, 1f);
            main.maxParticles = 24;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.15f;
            Burst(ps, 14);
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, Grow(0.55f, 1.35f));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Keys(
                new Color(4.5f, 3.4f, 1.5f), new Color(1.8f, 0.42f, 0.06f), new Color(0.18f, 0.07f, 0.05f),
                1f, 0.7f, 0f);
            Assign(ps, mat, ParticleSystemRenderMode.Billboard);
        }

        static void BuildShockwave(Transform parent, Material mat)
        {
            var ps = MakeSystem(parent, "Shockwave");
            ps.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var main = ps.main;
            main.duration = 0.25f;
            main.startLifetime = 0.25f;
            main.startSpeed = 0f;
            main.startSize = 6.5f;
            main.startColor = new Color(2.4f, 1.6f, 0.7f, 1f);
            main.maxParticles = 2;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            Burst(ps, 1);
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, Grow(0.15f, 1f));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(new Color(2.2f, 1.5f, 0.65f), new Color(0.6f, 0.25f, 0.08f), 1f, 0f);
            var renderer = Assign(ps, mat, ParticleSystemRenderMode.Mesh);
            renderer.mesh = FxPool.GetMesh(PrimitiveType.Quad);
            renderer.alignment = ParticleSystemRenderSpace.Local;
        }

        static void BuildSparks(Transform parent, Material mat)
        {
            var ps = MakeSystem(parent, "Sparks");
            var main = ps.main;
            main.duration = 0.2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(7f, 16f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.08f);
            main.startColor = new Color(3.2f, 1.5f, 0.35f, 1f);
            main.gravityModifier = new ParticleSystem.MinMaxCurve(1.7f);
            main.maxParticles = 56;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.2f;
            Burst(ps, 42);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(new Color(3.4f, 1.8f, 0.45f), new Color(0.7f, 0.12f, 0.02f), 1f, 0f);
            var collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.dampen = new ParticleSystem.MinMaxCurve(0.38f);
            collision.bounce = new ParticleSystem.MinMaxCurve(0.42f);
            collision.lifetimeLoss = new ParticleSystem.MinMaxCurve(0.18f);
            collision.radiusScale = 0.35f;
            collision.quality = ParticleSystemCollisionQuality.Medium;
            collision.collidesWith = Physics.DefaultRaycastLayers;
            collision.sendCollisionMessages = false;
            var renderer = Assign(ps, mat, ParticleSystemRenderMode.Stretch);
            renderer.lengthScale = 2.5f;
            renderer.velocityScale = 0.05f;
            renderer.cameraVelocityScale = 0f;
        }

        static void BuildSmoke(Transform parent, Material mat)
        {
            var ps = MakeSystem(parent, "Smoke");
            var main = ps.main;
            main.duration = 0.45f;
            main.startDelay = 0.1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.startColor = new Color(0.22f, 0.18f, 0.15f, 0.55f);
            main.gravityModifier = new ParticleSystem.MinMaxCurve(-0.08f);
            main.maxParticles = 28;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.35f;
            Burst(ps, 16);
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, Grow(0.7f, 2.6f));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(new Color(0.28f, 0.22f, 0.18f), new Color(0.08f, 0.07f, 0.06f), 0.5f, 0f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.55f;
            noise.frequency = 0.35f;
            noise.scrollSpeed = 0.25f;
            noise.damping = true;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);
            Assign(ps, mat, ParticleSystemRenderMode.Billboard);
        }

        static void Burst(ParticleSystem ps, short count)
        {
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, count) });
        }

        static ParticleSystemRenderer Assign(ParticleSystem ps, Material mat, ParticleSystemRenderMode mode)
        {
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.material = mat;
            renderer.renderMode = mode;
            return renderer;
        }

        static ParticleSystem.MinMaxGradient Fade(Color a, Color b, float alphaA, float alphaB)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 1f) },
                new[] { new GradientAlphaKey(alphaA, 0f), new GradientAlphaKey(alphaB, 1f) });
            return new ParticleSystem.MinMaxGradient(g);
        }

        static ParticleSystem.MinMaxGradient Keys(Color a, Color b, Color c, float a0, float a1, float a2)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 0.4f), new GradientColorKey(c, 1f) },
                new[] { new GradientAlphaKey(a0, 0f), new GradientAlphaKey(a1, 0.45f), new GradientAlphaKey(a2, 1f) });
            return new ParticleSystem.MinMaxGradient(g);
        }

        static AnimationCurve Grow(float from, float to)
        {
            return new AnimationCurve(
                new Keyframe(0f, from),
                new Keyframe(1f, to));
        }
    }
}
