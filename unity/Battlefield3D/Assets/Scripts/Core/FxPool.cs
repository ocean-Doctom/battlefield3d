using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Battlefield3D.Core
{
    /// <summary>
    /// 零碰撞体、零材质泄漏的轻量特效对象池：
    /// - 替代弹道光柱 / 命中火花 / 弹孔 / 爆炸球等「CreatePrimitive + Destroy(go, t)」写法，
    ///   避免每发子弹都创建并销毁 Collider（物理 broadphase 增删）与 GameObject；
    /// - 同色 Unlit 材质全局缓存复用，杜绝 new Material 每发泄漏；
    /// - 场景卸载时池根节点随场景销毁，空引用在取用时自动剔除。
    /// </summary>
    public static class FxPool
    {
        static readonly Dictionary<PrimitiveType, Mesh> meshes = new Dictionary<PrimitiveType, Mesh>(4);
        static readonly Dictionary<PrimitiveType, Stack<MeshRenderer>> free = new Dictionary<PrimitiveType, Stack<MeshRenderer>>(4);
        static readonly Dictionary<int, Material> unlitCache = new Dictionary<int, Material>(16);
        static FxPoolRunner runner;
        static Shader unlitShader;

        /// <summary>从池中取出一个无碰撞体的基础几何渲染器（已激活、关闭阴影、清空属性块）。lifetime &gt; 0 时到期自动回收。</summary>
        public static MeshRenderer Spawn(PrimitiveType type, Material mat, Vector3 pos, Quaternion rot, Vector3 scale, float lifetime = -1f)
        {
            EnsureRunner();
            if (!free.TryGetValue(type, out var stack))
            {
                stack = new Stack<MeshRenderer>(32);
                free[type] = stack;
            }

            MeshRenderer r = null;
            while (stack.Count > 0 && !r) r = stack.Pop();
            if (!r) r = Create(type);

            var tr = r.transform;
            tr.SetPositionAndRotation(pos, rot);
            tr.localScale = scale;
            r.sharedMaterial = mat;
            r.SetPropertyBlock(null);
            r.gameObject.SetActive(true);
            if (lifetime > 0f) runner.Schedule(r, type, Time.time + lifetime);
            return r;
        }

        /// <summary>立即归还对象（重复归还或已销毁对象会被安全忽略）。</summary>
        public static void Release(MeshRenderer r)
        {
            if (runner && r) runner.Unschedule(r);
            ReleaseInternal(r);
        }

        internal static void ReleaseInternal(MeshRenderer r)
        {
            if (!r || !r.gameObject.activeSelf) return;
            r.gameObject.SetActive(false);
            var type = runner ? runner.TypeOf(r) : PrimitiveType.Cube;
            if (!free.TryGetValue(type, out var stack))
            {
                stack = new Stack<MeshRenderer>(32);
                free[type] = stack;
            }
            stack.Push(r);
        }

        /// <summary>按颜色缓存的 Unlit/Color 共享材质（同色只创建一次）。</summary>
        public static Material UnlitColor(Color c)
        {
            Color32 c32 = c;
            int key = (c32.r << 24) | (c32.g << 16) | (c32.b << 8) | c32.a;
            if (unlitCache.TryGetValue(key, out var m) && m) return m;
            if (!unlitShader) unlitShader = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            m = new Material(unlitShader) { color = c, name = "FxUnlit_" + key.ToString("X8") };
            unlitCache[key] = m;
            return m;
        }

        /// <summary>获取内置基础几何网格（只在首次调用时创建一次临时 Primitive）。</summary>
        public static Mesh GetMesh(PrimitiveType type)
        {
            if (meshes.TryGetValue(type, out var mesh) && mesh) return mesh;
            var tmp = GameObject.CreatePrimitive(type);
            mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(tmp);
            meshes[type] = mesh;
            return mesh;
        }

        static MeshRenderer Create(PrimitiveType type)
        {
            var go = new GameObject("Fx_" + type);
            go.transform.SetParent(runner.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = GetMesh(type);
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            runner.Register(r, type);
            return r;
        }

        static void EnsureRunner()
        {
            if (runner) return;
            // 旧场景池根已随场景卸载销毁：清掉失效引用后重建
            foreach (var s in free.Values) s.Clear();
            runner = new GameObject("[FxPool]").AddComponent<FxPoolRunner>();
        }

        internal static void OnRunnerDestroyed(FxPoolRunner r)
        {
            if (runner != r) return;
            runner = null;
            foreach (var s in free.Values) s.Clear();
        }
    }

    /// <summary>FxPool 的单例驱动器：统一管理到期回收，替代大量 Destroy(go, t) 定时器。</summary>
    public class FxPoolRunner : MonoBehaviour
    {
        struct Timed { public MeshRenderer r; public float expire; }

        readonly List<Timed> timed = new List<Timed>(128);
        readonly Dictionary<MeshRenderer, PrimitiveType> types = new Dictionary<MeshRenderer, PrimitiveType>(128);

        internal void Register(MeshRenderer r, PrimitiveType t) => types[r] = t;
        internal PrimitiveType TypeOf(MeshRenderer r) => types.TryGetValue(r, out var t) ? t : PrimitiveType.Cube;

        internal void Schedule(MeshRenderer r, PrimitiveType t, float expire)
        {
            timed.Add(new Timed { r = r, expire = expire });
        }

        internal void Unschedule(MeshRenderer r)
        {
            for (int i = timed.Count - 1; i >= 0; i--)
                if (timed[i].r == r) { timed.RemoveAt(i); return; }
        }

        void Update()
        {
            float now = Time.time;
            for (int i = timed.Count - 1; i >= 0; i--)
            {
                var t = timed[i];
                if (now < t.expire) continue;
                // 交换删除，O(1)
                int last = timed.Count - 1;
                timed[i] = timed[last];
                timed.RemoveAt(last);
                FxPool.ReleaseInternal(t.r);
            }
        }

        void OnDestroy() => FxPool.OnRunnerDestroyed(this);
    }
}
