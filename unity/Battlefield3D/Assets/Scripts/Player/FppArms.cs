using UnityEngine;

namespace Battlefield3D.Combat
{
    /// <summary>
    /// 第一人称手臂。挂在相机下的武器挂点上，双手用双骨 IK 托住枪的握把和护木，并跟着枪的后坐力一起动。
    /// </summary>
    public class FppArms : MonoBehaviour
    {
        const float UpperLen = 0.24f;
        const float ForeLen = 0.22f;

        Transform weapon;
        Transform gripR;
        Transform gripL;
        Transform shoulderR;
        Transform shoulderL;
        Transform elbowR;
        Transform elbowL;
        Transform handR;
        Transform handL;
        Transform upperArmR;
        Transform foreArmR;
        Transform upperArmL;
        Transform foreArmL;
        bool built;

        public void SetShown(bool shown)
        {
            if (!built) Build();
            for (int i = 0; i < transform.childCount; i++)
            {
                var child = transform.GetChild(i);
                if (child.gameObject.activeSelf != shown)
                    child.gameObject.SetActive(shown);
            }
            enabled = shown;
        }

        void LateUpdate()
        {
            if (!built) Build();
            var holder = transform.parent;
            if (!holder) return;
            Transform found = null;
            for (int i = 0; i < holder.childCount; i++)
            {
                var child = holder.GetChild(i);
                if (child == transform || !child.gameObject.activeInHierarchy) continue;
                found = child;
                break;
            }
            if (found != weapon)
            {
                weapon = found;
                gripR = null;
                gripL = null;
            }
            if (!weapon)
                return;
            EnsureGrips();
            SolveArm(shoulderR.position, gripR.position, holder.right + holder.up * -0.6f, elbowR, handR, upperArmR, foreArmR, 0.045f);
            SolveArm(shoulderL.position, gripL.position, holder.right * -0.2f + holder.up * -1f, elbowL, handL, upperArmL, foreArmL, 0.042f);
        }

        void EnsureGrips()
        {
            if (gripR && gripR.parent == weapon && gripL && gripL.parent == weapon) return;
            var muzzle = weapon.Find("MuzzlePoint");
            Vector3 m = muzzle ? muzzle.localPosition : new Vector3(0f, 0f, 0.4f);
            bool knife = m.y > 0.12f && m.y > Mathf.Abs(m.z);
            Vector3 along = m.sqrMagnitude > 1e-4f ? m.normalized : Vector3.forward;
            if (knife)
            {
                gripR = MakeGrip("FppGripR", new Vector3(0.02f, -0.03f, 0.02f));
                gripL = MakeGrip("FppGripL", new Vector3(-0.02f, 0.07f, 0.03f));
            }
            else
            {
                gripR = MakeGrip("FppGripR", -along * 0.05f + Vector3.down * 0.045f);
                float fore = Mathf.Clamp(m.magnitude * 0.38f, 0.12f, 0.26f);
                gripL = MakeGrip("FppGripL", along * fore + Vector3.down * 0.012f);
            }
        }

        Transform MakeGrip(string gripName, Vector3 localPos)
        {
            var existing = weapon.Find(gripName);
            Transform grip = existing ? existing : new GameObject(gripName).transform;
            grip.SetParent(weapon, false);
            grip.localPosition = localPos;
            grip.localRotation = Quaternion.identity;
            grip.localScale = Vector3.one;
            return grip;
        }

        void SolveArm(Vector3 root, Vector3 target, Vector3 poleDir, Transform elbow, Transform hand, Transform upper, Transform fore, float radius)
        {
            Vector3 to = target - root;
            float reach = UpperLen + ForeLen - 0.01f;
            float dist = Mathf.Clamp(to.magnitude, 0.08f, reach);
            Vector3 dir = to.sqrMagnitude > 1e-6f ? to.normalized : Vector3.forward;
            float cos = Mathf.Clamp((UpperLen * UpperLen + dist * dist - ForeLen * ForeLen) / (2f * UpperLen * dist), -1f, 1f);
            float bend = Mathf.Acos(cos) * Mathf.Rad2Deg;
            Vector3 axis = Vector3.Cross(dir, poleDir);
            if (axis.sqrMagnitude < 1e-6f) axis = Vector3.Cross(dir, Vector3.right);
            axis.Normalize();
            Vector3 elbowPos = root + Quaternion.AngleAxis(bend, axis) * dir * UpperLen;
            Vector3 handPos = root + dir * dist;
            elbow.position = elbowPos;
            hand.position = handPos;
            PlaceBone(upper, root, elbowPos, radius);
            PlaceBone(fore, elbowPos, handPos, radius * 0.86f);
            hand.rotation = Quaternion.LookRotation(dir, axis);
        }

        static void PlaceBone(Transform bone, Vector3 a, Vector3 b, float radius)
        {
            Vector3 delta = b - a;
            float len = Mathf.Max(0.02f, delta.magnitude);
            bone.position = (a + b) * 0.5f;
            bone.rotation = Quaternion.FromToRotation(Vector3.up, delta);
            bone.localScale = new Vector3(radius * 2f, len * 0.5f, radius * 2f);
        }

        void Build()
        {
            if (built) return;
            built = true;
            var sleeve = MakeMat(new Color(0.16f, 0.18f, 0.22f));
            var skin = MakeMat(new Color(0.76f, 0.62f, 0.52f));
            shoulderR = Anchor("ShoulderR", new Vector3(0.16f, -0.22f, 0.16f));
            shoulderL = Anchor("ShoulderL", new Vector3(-0.06f, -0.22f, 0.2f));
            elbowR = Anchor("ElbowR", Vector3.zero);
            elbowL = Anchor("ElbowL", Vector3.zero);
            handR = Limb("HandR", PrimitiveType.Sphere, skin, 0.09f);
            handL = Limb("HandL", PrimitiveType.Sphere, skin, 0.084f);
            upperArmR = Limb("UpperR", PrimitiveType.Cylinder, sleeve, 1f);
            foreArmR = Limb("ForeR", PrimitiveType.Cylinder, sleeve, 1f);
            upperArmL = Limb("UpperL", PrimitiveType.Cylinder, sleeve, 1f);
            foreArmL = Limb("ForeL", PrimitiveType.Cylinder, sleeve, 1f);
        }

        Transform Anchor(string anchorName, Vector3 localPos)
        {
            var go = new GameObject(anchorName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        Transform Limb(string limbName, PrimitiveType type, Material mat, float scale)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = limbName;
            var col = go.GetComponent<Collider>();
            if (col) Destroy(col);
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * scale;
            var r = go.GetComponent<Renderer>();
            if (r)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return go.transform;
        }

        static Material MakeMat(Color color)
        {
            var sh = Shader.Find("Battlefield3D/AnimeCharacterToon")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Diffuse");
            var mat = new Material(sh);
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_SpecularIntensity")) mat.SetFloat("_SpecularIntensity", 0.02f);
            if (mat.HasProperty("_OutlineWidth")) mat.SetFloat("_OutlineWidth", 0.001f);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.05f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
            return mat;
        }
    }
}
