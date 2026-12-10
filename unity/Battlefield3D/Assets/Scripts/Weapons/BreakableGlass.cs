using UnityEngine;

namespace Battlefield3D.Combat
{
    /// <summary>
    /// 可击碎的窗玻璃：被子弹或拳头击中后隐藏玻璃面板与碰撞体，并向受力方向迸出一团碎玻璃片。
    /// </summary>
    [DisallowMultipleComponent]
    public class BreakableGlass : MonoBehaviour, IDamageable
    {
        bool broken;

        public bool IsAlive => !broken;

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal)
        {
            if (broken) return;
            broken = true;
            var r = GetComponent<Renderer>();
            if (r) r.enabled = false;
            var col = GetComponent<Collider>();
            if (col) col.enabled = false;
            GlassShards.Spawn(transform, hitPoint, -hitNormal);
        }
    }

    public class GlassShards : MonoBehaviour
    {
        const float Life = 2.4f;

        static Material shardMat;

        Transform[] shards;
        Vector3[] velocity;
        Vector3[] spin;
        float floorY;
        float age;

        public static void Spawn(Transform pane, Vector3 hitPoint, Vector3 pushDir)
        {
            var go = new GameObject("GlassShards");
            go.transform.position = hitPoint;
            go.AddComponent<GlassShards>().Init(pane, hitPoint, pushDir);
        }

        void Init(Transform pane, Vector3 hitPoint, Vector3 pushDir)
        {
            if (!shardMat)
            {
                var sh = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Transparent");
                shardMat = new Material(sh) { color = new Color(0.82f, 0.93f, 0.97f, 0.55f) };
            }
            Vector3 size = pane.lossyScale;
            float w = Mathf.Max(size.x, size.z), h = size.y;
            Vector3 along = size.x >= size.z ? pane.right : pane.forward;
            Vector3 center = pane.position;
            floorY = center.y - h * 0.5f - 1.6f;
            if (Physics.Raycast(hitPoint + pushDir.normalized * 0.4f, Vector3.down, out var ground, 30f, ~0, QueryTriggerInteraction.Ignore))
                floorY = ground.point.y + 0.02f;

            int count = Mathf.Clamp(Mathf.RoundToInt(w * h * 9f), 10, 28);
            shards = new Transform[count];
            velocity = new Vector3[count];
            spin = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "Shard";
                Destroy(q.GetComponent<Collider>());
                q.transform.SetParent(transform, false);
                // 碎片均匀分布于整块玻璃，靠近着弹点的飞得更快
                Vector3 p = center + along * Random.Range(-0.5f, 0.5f) * w + Vector3.up * Random.Range(-0.5f, 0.5f) * h;
                q.transform.position = p;
                q.transform.rotation = Random.rotation;
                float s = Random.Range(0.05f, 0.2f);
                q.transform.localScale = new Vector3(s, s * Random.Range(0.4f, 1.2f), 1f);
                var r = q.GetComponent<Renderer>();
                r.sharedMaterial = shardMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                float near = 1f / (1f + (p - hitPoint).magnitude * 1.5f);
                shards[i] = q.transform;
                velocity[i] = pushDir.normalized * Random.Range(0.6f, 2.2f) * (0.4f + near) + Random.insideUnitSphere * 0.6f;
                spin[i] = Random.insideUnitSphere * 540f;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (age >= Life)
            {
                Destroy(gameObject);
                return;
            }
            for (int i = 0; i < shards.Length; i++)
            {
                var t = shards[i];
                if (t.position.y <= floorY)
                {
                    velocity[i] = Vector3.zero;
                    continue;
                }
                velocity[i].y -= 9.8f * dt;
                t.position += velocity[i] * dt;
                t.Rotate(spin[i] * dt, Space.Self);
            }
            if (age > Life - 0.5f)
            {
                float k = (Life - age) / 0.5f;
                for (int i = 0; i < shards.Length; i++)
                    shards[i].localScale *= Mathf.Lerp(0.9f, 1f, k);
            }
        }
    }
}
