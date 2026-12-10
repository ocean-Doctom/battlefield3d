using UnityEngine;
using Battlefield3D.Core;

namespace Battlefield3D.Combat
{
    /// <summary>
    /// 压制炮唯一的弹道积分。预测线和炮弹每一步都走这里，重力用 Physics.gravity。
    /// </summary>
    public static class ArtilleryBallistics
    {
        public const float LaunchSpeed = 15f;
        public const float Drag = 0.22f;
        public const float StepDt = 0.05f;
        public const int MaxSteps = 110;
        public const float BlastRadius = 6.5f;
        public const float CoreRadius = 2.6f;
        public const float MinPitch = 15f;
        public const float MaxPitch = 75f;

        static readonly RaycastHit[] hits = new RaycastHit[16];

        public static Vector3 Velocity(Vector3 flatForward, float pitchDeg)
        {
            if (flatForward.sqrMagnitude < 1e-6f) flatForward = Vector3.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude < 1e-6f) flatForward = Vector3.forward;
            flatForward.Normalize();
            float rad = Mathf.Clamp(pitchDeg, MinPitch, MaxPitch) * Mathf.Deg2Rad;
            Vector3 dir = flatForward * Mathf.Cos(rad) + Vector3.up * Mathf.Sin(rad);
            return dir * LaunchSpeed;
        }

        public static void Step(ref Vector3 pos, ref Vector3 vel, float dt)
        {
            vel += Physics.gravity * dt;
            vel *= 1f / (1f + Drag * dt);
            pos += vel * dt;
        }

        public static bool SegmentHit(Vector3 from, Vector3 to, LayerMask mask, Transform ignoreRoot, int teamId, out RaycastHit best)
        {
            best = default;
            Vector3 delta = to - from;
            float dist = delta.magnitude;
            if (dist < 1e-4f) return false;
            int count = Physics.RaycastNonAlloc(from, delta / dist, hits, dist, mask, QueryTriggerInteraction.Ignore);
            float min = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var col = hits[i].collider;
                if (!col) continue;
                if (ignoreRoot && (col.transform == ignoreRoot || col.transform.IsChildOf(ignoreRoot))) continue;
                if (teamId >= 0)
                {
                    var team = col.GetComponentInParent<TeamComponent>();
                    if (team && team.TeamId == teamId) continue;
                }
                if (hits[i].distance < min)
                {
                    min = hits[i].distance;
                    best = hits[i];
                    found = true;
                }
            }
            return found;
        }
    }
}
