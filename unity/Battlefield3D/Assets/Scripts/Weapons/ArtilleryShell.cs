using UnityEngine;
using Battlefield3D.Core;

namespace Battlefield3D.Combat
{
    /// <summary>
    /// 和预测线使用同一步进。飞到阻挡就在命中点爆炸。
    /// </summary>
    public class ArtilleryShell : MonoBehaviour
    {
        Vector3 pos;
        Vector3 vel;
        float accum;
        LayerMask mask;
        Transform ignoreRoot;
        int teamId;
        float age;
        bool exploded;
        static Material shellMat;

        public static void Launch(Vector3 origin, Vector3 velocity, LayerMask mask, Transform ignoreRoot, int teamId)
        {
            var go = new GameObject("ArtilleryShell");
            var vis = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            vis.name = "ShellMesh";
            var col = vis.GetComponent<Collider>();
            if (col) Destroy(col);
            vis.transform.SetParent(go.transform, false);
            vis.transform.localScale = Vector3.one * 0.16f;
            var r = vis.GetComponent<Renderer>();
            if (r)
            {
                if (!shellMat)
                {
                    var sh = Shader.Find("Battlefield3D/FxAdditive")
                        ?? Shader.Find("Unlit/Color")
                        ?? Shader.Find("Sprites/Default");
                    shellMat = new Material(sh) { color = new Color(0.35f, 0.32f, 0.28f, 1f) };
                }
                r.sharedMaterial = shellMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var shell = go.AddComponent<ArtilleryShell>();
            shell.pos = origin;
            shell.vel = velocity;
            shell.mask = mask;
            shell.ignoreRoot = ignoreRoot;
            shell.teamId = teamId;
            go.transform.position = origin;
        }

        void Update()
        {
            if (exploded) return;
            accum += Time.deltaTime;
            age += Time.deltaTime;
            int guard = 0;
            while (accum >= ArtilleryBallistics.StepDt && guard++ < 6)
            {
                accum -= ArtilleryBallistics.StepDt;
                Vector3 prev = pos;
                ArtilleryBallistics.Step(ref pos, ref vel, ArtilleryBallistics.StepDt);
                if (ArtilleryBallistics.SegmentHit(prev, pos, mask, ignoreRoot, teamId, out RaycastHit hit))
                {
                    Explode(hit.point, hit.normal);
                    return;
                }
                transform.position = pos;
                if (age > ArtilleryBallistics.MaxSteps * ArtilleryBallistics.StepDt || pos.y < -40f)
                {
                    Explode(pos, Vector3.up);
                    return;
                }
            }
        }

        void Explode(Vector3 point, Vector3 normal)
        {
            if (exploded) return;
            exploded = true;
            if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
            if (CombatFormController.Instance)
                CombatFormController.Instance.ResolveArtilleryImpact(point, normal);
            else
            {
                ExplosionVfx.Spawn(point, normal);
                BattleAudioManager.PlayExplosion(point);
            }
            Destroy(gameObject);
        }
    }
}
