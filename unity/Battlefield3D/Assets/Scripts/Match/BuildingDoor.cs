using System.Collections.Generic;
using UnityEngine;
using Battlefield3D.Core;

namespace Battlefield3D.Match
{
    /// <summary>
    /// 轻量级可交互建筑门（纯 BoxCollider、零 MeshCollider、零每帧 GC）：
    /// - 支持和平精英式靠近自动推开（玩家与士兵均可触发）及 [F] 手动开关；
    /// - 全部门由 BuildingDoorInstaller 集中调度更新，避免数百个独立 Update 开销。
    /// </summary>
    public class BuildingDoor : MonoBehaviour
    {
        public static readonly List<BuildingDoor> AllDoors = new List<BuildingDoor>(256);

        Transform hingePivot;
        Collider doorCollider;
        Vector3 centerWorld;
        bool isOpen;
        float openSign = 1f;
        float currentAngle;
        float targetAngle;
        float autoCloseTimer;

        public Vector3 CenterWorld => centerWorld;
        public bool IsOpen => isOpen;

        public void Initialize(Transform hinge, Collider col, Vector3 center)
        {
            hingePivot = hinge;
            doorCollider = col;
            centerWorld = center;
            isOpen = false;
            currentAngle = 0f;
            targetAngle = 0f;
        }

        void OnEnable()
        {
            if (!AllDoors.Contains(this)) AllDoors.Add(this);
        }

        void OnDisable()
        {
            AllDoors.Remove(this);
        }

        public void SetOpen(bool open, Vector3 actorPos, bool playSound = true)
        {
            if (isOpen == open)
            {
                if (open) autoCloseTimer = 3.5f;
                return;
            }
            isOpen = open;
            if (open)
            {
                Vector3 toDoor = centerWorld - actorPos;
                float dot = Vector3.Dot(transform.forward, toDoor);
                openSign = dot >= 0f ? 1f : -1f;
                targetAngle = 92f * openSign;
                autoCloseTimer = 3.5f;
            }
            else
            {
                targetAngle = 0f;
            }
            if (playSound) BattleAudioManager.PlayDoor(centerWorld, open);
        }

        public void Toggle(Vector3 actorPos)
        {
            SetOpen(!isOpen, actorPos, true);
        }

        public void TickAnimation(float dt)
        {
            if (isOpen && autoCloseTimer > 0f)
            {
                autoCloseTimer -= dt;
                if (autoCloseTimer <= 0f)
                    SetOpen(false, centerWorld, true);
            }

            if (Mathf.Abs(currentAngle - targetAngle) > 0.15f)
            {
                currentAngle = Mathf.Lerp(currentAngle, targetAngle, 1f - Mathf.Exp(-10f * dt));
                if (hingePivot) hingePivot.localRotation = Quaternion.Euler(0f, currentAngle, 0f);
            }
            else if (currentAngle != targetAngle)
            {
                currentAngle = targetAngle;
                if (hingePivot) hingePivot.localRotation = Quaternion.Euler(0f, currentAngle, 0f);
            }

            if (doorCollider)
                doorCollider.enabled = Mathf.Abs(currentAngle) < 28f;
        }
    }
}
