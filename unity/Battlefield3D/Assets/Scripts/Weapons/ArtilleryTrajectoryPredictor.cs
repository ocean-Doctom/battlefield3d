using UnityEngine;

namespace Battlefield3D.Combat
{
    /// <summary>
    /// 按住瞄准时画出和炮弹相同步进的抛物线，并在命中点放杀伤圈。
    /// </summary>
    public class ArtilleryTrajectoryPredictor : MonoBehaviour
    {
        public static ArtilleryTrajectoryPredictor Instance { get; private set; }

        readonly Vector3[] points = new Vector3[ArtilleryBallistics.MaxSteps];
        LineRenderer line;
        Transform reticle;
        Renderer reticleRenderer;
        Material reticleMat;
        bool built;

        public static ArtilleryTrajectoryPredictor Ensure()
        {
            if (Instance) return Instance;
            var go = new GameObject("ArtilleryTrajectory");
            return go.AddComponent<ArtilleryTrajectoryPredictor>();
        }

        void Awake()
        {
            if (Instance && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            BuildVisuals();
            Hide();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void BuildVisuals()
        {
            if (built) return;
            built = true;

            var arcShader = Shader.Find("Battlefield3D/TrajectoryArc");
            if (!arcShader || !arcShader.isSupported)
                arcShader = Shader.Find("Battlefield3D/FxAdditive") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            var arcMat = new Material(arcShader);
            if (arcMat.HasProperty("_Color")) arcMat.SetColor("_Color", new Color(1.7f, 0.62f, 0.16f, 1f));

            line = gameObject.GetComponent<LineRenderer>();
            if (!line) line = gameObject.AddComponent<LineRenderer>();
            line.sharedMaterial = arcMat;
            line.textureMode = LineTextureMode.Stretch;
            line.alignment = LineAlignment.View;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 4;
            line.numCornerVertices = 2;
            line.startWidth = 0.07f;
            line.endWidth = 0.07f;
            line.positionCount = 0;
            line.useWorldSpace = true;

            var blastShader = Shader.Find("Battlefield3D/BlastZone");
            if (!blastShader || !blastShader.isSupported)
                blastShader = arcShader;
            reticleMat = new Material(blastShader);
            if (reticleMat.HasProperty("_Color")) reticleMat.SetColor("_Color", new Color(1.5f, 0.38f, 0.1f, 1f));
            if (reticleMat.HasProperty("_Core"))
                reticleMat.SetFloat("_Core", Mathf.Clamp(ArtilleryBallistics.CoreRadius / ArtilleryBallistics.BlastRadius, 0.15f, 0.85f));

            var existing = transform.Find("BlastReticle");
            GameObject quadGo;
            if (existing)
                quadGo = existing.gameObject;
            else
            {
                quadGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quadGo.name = "BlastReticle";
                var col = quadGo.GetComponent<Collider>();
                if (col)
                {
                    if (Application.isPlaying) Destroy(col);
                    else DestroyImmediate(col);
                }
                quadGo.transform.SetParent(transform, false);
            }
            reticle = quadGo.transform;
            reticle.localScale = Vector3.one * (ArtilleryBallistics.BlastRadius * 2f);
            reticleRenderer = quadGo.GetComponent<Renderer>();
            if (reticleRenderer)
            {
                reticleRenderer.sharedMaterial = reticleMat;
                reticleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                reticleRenderer.receiveShadows = false;
            }
        }

        public void Hide()
        {
            if (line) line.positionCount = 0;
            if (reticle) reticle.gameObject.SetActive(false);
        }

        public void Show(Vector3 origin, Vector3 velocity, LayerMask mask, Transform ignoreRoot, int teamId)
        {
            BuildVisuals();
            Vector3 pos = origin;
            Vector3 vel = velocity;
            points[0] = pos;
            int count = 1;
            bool impacted = false;
            RaycastHit hit = default;
            for (int i = 1; i < ArtilleryBallistics.MaxSteps; i++)
            {
                Vector3 prev = pos;
                ArtilleryBallistics.Step(ref pos, ref vel, ArtilleryBallistics.StepDt);
                if (ArtilleryBallistics.SegmentHit(prev, pos, mask, ignoreRoot, teamId, out hit))
                {
                    points[count++] = hit.point;
                    impacted = true;
                    break;
                }
                points[count++] = pos;
                if (pos.y < -30f) break;
            }

            line.positionCount = count;
            for (int i = 0; i < count; i++)
                line.SetPosition(i, points[i]);

            if (!impacted || !reticle)
            {
                if (reticle) reticle.gameObject.SetActive(false);
                return;
            }
            Vector3 n = hit.normal.sqrMagnitude > 1e-6f ? hit.normal.normalized : Vector3.up;
            reticle.gameObject.SetActive(true);
            reticle.SetPositionAndRotation(hit.point + n * 0.03f, Quaternion.LookRotation(n));
        }
    }
}
