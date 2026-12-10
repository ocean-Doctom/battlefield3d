using System;
using UnityEngine;
using UnityEngine.Rendering;
using Battlefield3D.Combat;

namespace Battlefield3D.Match
{
    public struct SafeZoneSnapshot
    {
        public int phase;
        public bool shrinking;
        public float timeRemaining;
        public float phaseProgress;
        public Vector2 currentCenter;
        public float currentRadius;
        public Vector2 nextCenter;
        public float nextRadius;
    }

    /// <summary>
    /// 4 阶段战术安全区缩圈机制：
    /// - 包含等待倒计时与平滑缩圈，生成大型双面半透明无碰撞圆柱体毒圈边界墙
    /// - 圈外玩家与人机每 1.5s 受到递进毒圈伤害
    /// - 通过公开事件 OnSafeZoneUpdated 向小地图/全图推送白圈与蓝圈数据
    /// </summary>
    public class SafeZoneController : MonoBehaviour
    {
        public static SafeZoneController Instance { get; private set; }

        [Serializable]
        public struct ZonePhase
        {
            public float waitDuration;
            public float shrinkDuration;
            public float targetRadius;
            public float damagePerTick;
        }

        [Header("初始安全区")]
        [SerializeField] Vector2 initialCenter = Vector2.zero;
        [SerializeField] float initialRadius = 250f;
        [SerializeField] float wallHeight = 160f;
        [SerializeField] float damageInterval = 1.5f;

        [Header("4 阶段缩圈配置")]
        [SerializeField] ZonePhase[] phases =
        {
            new ZonePhase { waitDuration = 40f, shrinkDuration = 35f, targetRadius = 155f, damagePerTick = 4f },
            new ZonePhase { waitDuration = 30f, shrinkDuration = 30f, targetRadius = 88f,  damagePerTick = 8f },
            new ZonePhase { waitDuration = 25f, shrinkDuration = 25f, targetRadius = 42f,  damagePerTick = 14f },
            new ZonePhase { waitDuration = 20f, shrinkDuration = 25f, targetRadius = 10f,  damagePerTick = 22f }
        };

        int phaseIndex;
        bool shrinking;
        float timer;
        float damageTimer;

        Vector2 startCenter;
        float startRadius;
        Vector2 currentCenter;
        float currentRadius;
        Vector2 nextCenter;
        float nextRadius;

        Transform wallTransform;

        public event Action<SafeZoneSnapshot> OnSafeZoneUpdated;

        public Vector2 CurrentCenter => currentCenter;
        public float CurrentRadius => currentRadius;
        public Vector2 NextCenter => nextCenter;
        public float NextRadius => nextRadius;

        void Awake()
        {
            Instance = this;
        }

        void Start()
        {
            currentCenter = initialCenter;
            currentRadius = initialRadius;
            BuildCylinderWall();
            BeginPhase(0);
        }

        void Update()
        {
            if (phases == null || phases.Length == 0) return;

            float dt = Time.deltaTime;
            var cur = phases[Mathf.Clamp(phaseIndex, 0, phases.Length - 1)];

            if (!shrinking)
            {
                timer -= dt;
                if (timer <= 0f)
                {
                    shrinking = true;
                    timer = Mathf.Max(1f, cur.shrinkDuration);
                    startCenter = currentCenter;
                    startRadius = currentRadius;
                }
            }
            else
            {
                timer -= dt;
                float t = 1f - Mathf.Clamp01(timer / Mathf.Max(1f, cur.shrinkDuration));
                currentCenter = Vector2.Lerp(startCenter, nextCenter, t);
                currentRadius = Mathf.Lerp(startRadius, nextRadius, t);

                if (timer <= 0f)
                {
                    currentCenter = nextCenter;
                    currentRadius = nextRadius;
                    if (phaseIndex + 1 < phases.Length)
                        BeginPhase(phaseIndex + 1);
                    else
                    {
                        shrinking = false;
                        timer = 0f;
                    }
                }
            }

            UpdateWallVisual();
            TickOutsideDamage(dt, cur.damagePerTick);
            BroadcastSnapshot(cur);
        }

        public bool IsInsideSafeZone(Vector3 worldPos)
        {
            Vector2 p = new Vector2(worldPos.x, worldPos.z);
            return Vector2.Distance(p, currentCenter) <= currentRadius;
        }

        void BeginPhase(int index)
        {
            phaseIndex = index;
            shrinking = false;
            var p = phases[phaseIndex];
            timer = Mathf.Max(1f, p.waitDuration);
            nextRadius = p.targetRadius;
            float maxShift = Mathf.Max(0f, currentRadius - nextRadius) * 0.55f;
            Vector2 rnd = UnityEngine.Random.insideUnitCircle * maxShift;
            nextCenter = currentCenter + rnd;
        }

        void TickOutsideDamage(float dt, float dmg)
        {
            damageTimer -= dt;
            if (damageTimer > 0f) return;
            damageTimer = damageInterval;

            var targets = TeamComponent.AllActive;
            for (int i = targets.Count - 1; i >= 0; i--)
            {
                var t = targets[i];
                if (!t || IsInsideSafeZone(t.transform.position)) continue;
                var h = t.Health;
                if (h && h.IsAlive)
                    h.TakeTrueDamage(dmg);
            }
        }

        void BroadcastSnapshot(ZonePhase cur)
        {
            float total = shrinking ? Mathf.Max(1f, cur.shrinkDuration) : Mathf.Max(1f, cur.waitDuration);
            OnSafeZoneUpdated?.Invoke(new SafeZoneSnapshot
            {
                phase = phaseIndex + 1,
                shrinking = shrinking,
                timeRemaining = Mathf.Max(0f, timer),
                phaseProgress = 1f - Mathf.Clamp01(timer / total),
                currentCenter = currentCenter,
                currentRadius = currentRadius,
                nextCenter = nextCenter,
                nextRadius = nextRadius
            });
        }

        void BuildCylinderWall()
        {
            var go = new GameObject("SafeZone_BoundaryWall");
            go.transform.SetParent(transform, false);
            wallTransform = go.transform;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = BuildDoubleSidedCylinderMesh(72, 1f, wallHeight);

            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            // 使用支持顶点色 Alpha 垂直渐变的柔和半透明光幕（底部浅蓝可见，向上自然淡出消失，绝不在天空形成“大锅盖”）
            var sh = Shader.Find("Legacy Shaders/Particles/Alpha Blended")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Sprites/Default");
            var mat = new Material(sh);
            if (mat.HasProperty("_TintColor")) mat.SetColor("_TintColor", new Color(0.18f, 0.70f, 1.0f, 0.35f));
            else mat.color = new Color(0.18f, 0.70f, 1.0f, 0.25f);
            mat.renderQueue = 3100;
            mr.sharedMaterial = mat;
            UpdateWallVisual();
        }

        void UpdateWallVisual()
        {
            if (!wallTransform) return;
            wallTransform.position = new Vector3(currentCenter.x, -5f, currentCenter.y);
            wallTransform.localScale = new Vector3(Mathf.Max(0.5f, currentRadius), 1f, Mathf.Max(0.5f, currentRadius));
        }

        static Mesh BuildDoubleSidedCylinderMesh(int segs, float radius, float height)
        {
            // 3 层垂直环：底部清晰光带(y=0) -> 中下部柔和半透(y=18m) -> 顶部完全淡出(y=height, alpha=0)
            float[] ys = { 0f, 18f, height };
            float[] alphas = { 0.34f, 0.12f, 0.0f };
            int ringVerts = segs + 1;
            int rows = ys.Length;
            var verts = new Vector3[ringVerts * rows];
            var colors = new Color[ringVerts * rows];
            var tris = new int[segs * (rows - 1) * 12];

            for (int r = 0; r < rows; r++)
            {
                Color col = new Color(0.18f, 0.72f, 1.0f, alphas[r]);
                for (int i = 0; i <= segs; i++)
                {
                    float a = (float)i / segs * Mathf.PI * 2f;
                    int idx = r * ringVerts + i;
                    verts[idx] = new Vector3(Mathf.Cos(a) * radius, ys[r], Mathf.Sin(a) * radius);
                    colors[idx] = col;
                }
            }

            int k = 0;
            for (int r = 0; r < rows - 1; r++)
            {
                int row0 = r * ringVerts;
                int row1 = (r + 1) * ringVerts;
                for (int i = 0; i < segs; i++)
                {
                    int a0 = row0 + i, a1 = row0 + i + 1;
                    int b0 = row1 + i, b1 = row1 + i + 1;
                    // 外面
                    tris[k++] = a0; tris[k++] = b0; tris[k++] = a1;
                    tris[k++] = a1; tris[k++] = b0; tris[k++] = b1;
                    // 内面（双面渲染）
                    tris[k++] = a0; tris[k++] = a1; tris[k++] = b0;
                    tris[k++] = a1; tris[k++] = b1; tris[k++] = b0;
                }
            }

            var mesh = new Mesh { name = "SafeZoneWallMesh" };
            mesh.vertices = verts;
            mesh.colors = colors;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
