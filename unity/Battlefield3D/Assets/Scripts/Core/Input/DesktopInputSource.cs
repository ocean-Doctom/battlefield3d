using UnityEngine;

namespace Battlefield3D.Core
{
    /// <summary>
    /// PC 键鼠输入实现（实现 IInputSource，全工程唯一直接读取 PC 键鼠的入口）。
    /// </summary>
    public sealed class DesktopInputSource : IInputService
    {
        public Vector2 GetMoveAxis()
        {
            float x = 0f, y = 0f;
            if (UnityEngine.Input.GetKey(KeyCode.D)) x += 1f;
            if (UnityEngine.Input.GetKey(KeyCode.A)) x -= 1f;
            if (UnityEngine.Input.GetKey(KeyCode.W)) y += 1f;
            if (UnityEngine.Input.GetKey(KeyCode.S)) y -= 1f;
            return new Vector2(x, y);
        }

        public Vector2 GetLookDelta()
        {
            return new Vector2(UnityEngine.Input.GetAxis("Mouse X"), UnityEngine.Input.GetAxis("Mouse Y"));
        }

        public bool IsSprintHeld() => UnityEngine.Input.GetKey(KeyCode.LeftShift) || UnityEngine.Input.GetKey(KeyCode.RightShift);
        public bool IsCrouchHeld() => UnityEngine.Input.GetKey(KeyCode.C) || UnityEngine.Input.GetKey(KeyCode.LeftControl);
        public bool GetCrouchDown() => UnityEngine.Input.GetKeyDown(KeyCode.C);
        public bool GetJumpDown() => UnityEngine.Input.GetKeyDown(KeyCode.Space);
        public bool IsBrakeHeld() => UnityEngine.Input.GetKey(KeyCode.Space);

        public bool IsFireHeld() => UnityEngine.Input.GetMouseButton(0);
        public bool GetFireDown() => UnityEngine.Input.GetMouseButtonDown(0);
        public bool GetFireUp() => UnityEngine.Input.GetMouseButtonUp(0);
        public bool GetAimToggleDown() => UnityEngine.Input.GetMouseButtonDown(1);
        public bool IsAimHeld() => UnityEngine.Input.GetMouseButton(1);
        public bool GetReloadDown() => UnityEngine.Input.GetKeyDown(KeyCode.R);
        public bool GetHolsterToggleDown() => UnityEngine.Input.GetKeyDown(KeyCode.X);
        public bool GetWeaponSlot1Down() => UnityEngine.Input.GetKeyDown(KeyCode.Alpha1);
        public bool GetWeaponSlot2Down() => UnityEngine.Input.GetKeyDown(KeyCode.Alpha2);
        public float GetWeaponScrollDelta() => UnityEngine.Input.GetAxis("Mouse ScrollWheel");

        public bool GetPerspectiveToggleDown() => UnityEngine.Input.GetKeyDown(KeyCode.V);
        public bool GetInteractDown() => UnityEngine.Input.GetKeyDown(KeyCode.F);
        public bool GetInventoryToggleDown() => UnityEngine.Input.GetKeyDown(KeyCode.Tab);
        public bool GetMapToggleDown() => UnityEngine.Input.GetKeyDown(KeyCode.M);
        public bool GetPauseToggleDown() => UnityEngine.Input.GetKeyDown(KeyCode.Escape) || UnityEngine.Input.GetKeyDown(KeyCode.P);
        public bool GetCancelOverlayDown() => UnityEngine.Input.GetKeyDown(KeyCode.Escape);

        public void EndFrame() { }
    }
}
