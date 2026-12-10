using UnityEngine;

namespace Battlefield3D.Core
{
    /// <summary>
    /// 安卓/移动端触屏输入实现（由 MobileTouchOverlay 触屏按钮直接驱动，并可与 PC 键盘调试共存）。
    /// </summary>
    public sealed class MobileTouchInputSource : IInputService
    {
        readonly DesktopInputSource fallbackDesktop = new DesktopInputSource();

        Vector2 moveAxis;
        Vector2 lookDelta;
        bool sprintHeld, crouchHeld, brakeHeld, fireHeld;
        int crouchFrame = -10, jumpFrame = -10, fireDownFrame = -10, fireUpFrame = -10;
        int aimFrame = -10, reloadFrame = -10, holsterFrame = -10;
        int slot1Frame = -10, slot2Frame = -10, perspFrame = -10, interactFrame = -10;
        int invFrame = -10, mapFrame = -10, pauseFrame = -10, cancelFrame = -10;

        static bool Consume(ref int frameStamp)
        {
            if (frameStamp < 0) return false;
            // 允许同帧或下一帧 Update 消费（防止 UI Toolkit 回调在 Update 之后触发却被同帧 LateUpdate 清掉）
            if (Time.frameCount <= frameStamp + 1)
            {
                frameStamp = -10;
                return true;
            }
            frameStamp = -10;
            return false;
        }

        // --- 供 MobileTouchOverlay 调用的写入接口 ---
        public void SetMoveAxis(Vector2 v) => moveAxis = Vector2.ClampMagnitude(v, 1f);
        public void AddLookDelta(Vector2 d) => lookDelta += d;
        public void SetSprintHeld(bool v) => sprintHeld = v;
        public void SetBrakeHeld(bool v) => brakeHeld = v;
        public void SetFireHeld(bool v)
        {
            if (v && !fireHeld) fireDownFrame = Time.frameCount;
            else if (!v && fireHeld) fireUpFrame = Time.frameCount;
            fireHeld = v;
        }
        public void TriggerCrouch() { crouchHeld = !crouchHeld; crouchFrame = Time.frameCount; }
        public void TriggerJump() => jumpFrame = Time.frameCount;
        public void TriggerAimToggle() => aimFrame = Time.frameCount;
        public void TriggerReload() => reloadFrame = Time.frameCount;
        public void TriggerHolster() => holsterFrame = Time.frameCount;
        public void TriggerSlot1() => slot1Frame = Time.frameCount;
        public void TriggerSlot2() => slot2Frame = Time.frameCount;
        public void TriggerPerspective() => perspFrame = Time.frameCount;
        public void TriggerInteract() => interactFrame = Time.frameCount;
        public void TriggerInventory() => invFrame = Time.frameCount;
        public void TriggerMap() => mapFrame = Time.frameCount;
        public void TriggerPause() => pauseFrame = Time.frameCount;
        public void TriggerCancel() => cancelFrame = Time.frameCount;

        // 真机移动端（Application.isMobilePlatform）严禁回退读取 PC Mouse X/Y 与鼠标左键，
        // 否则 Unity 默认的触屏模拟鼠标（simulateMouseWithTouches）会把左手摇杆和多指落点当成鼠标狂甩导致视角乱飞！
        static bool AllowDesktopFallback => !Application.isMobilePlatform;

        public Vector2 GetMoveAxis() => moveAxis.sqrMagnitude > 0.001f ? moveAxis : (AllowDesktopFallback ? fallbackDesktop.GetMoveAxis() : Vector2.zero);
        public Vector2 GetLookDelta() => AllowDesktopFallback && lookDelta.sqrMagnitude <= 0.0001f ? fallbackDesktop.GetLookDelta() : lookDelta;
        public bool IsSprintHeld() => sprintHeld || (AllowDesktopFallback && fallbackDesktop.IsSprintHeld());
        public bool IsCrouchHeld() => crouchHeld || (AllowDesktopFallback && fallbackDesktop.IsCrouchHeld());
        public bool GetCrouchDown() => Consume(ref crouchFrame) || (AllowDesktopFallback && fallbackDesktop.GetCrouchDown());
        public bool GetJumpDown() => Consume(ref jumpFrame) || (AllowDesktopFallback && fallbackDesktop.GetJumpDown());
        public bool IsBrakeHeld() => brakeHeld || (AllowDesktopFallback && fallbackDesktop.IsBrakeHeld());

        public bool IsFireHeld() => fireHeld || (AllowDesktopFallback && fallbackDesktop.IsFireHeld());
        public bool GetFireDown() => Consume(ref fireDownFrame) || (AllowDesktopFallback && fallbackDesktop.GetFireDown());
        public bool GetFireUp() => Consume(ref fireUpFrame) || (AllowDesktopFallback && fallbackDesktop.GetFireUp());
        public bool GetAimToggleDown() => Consume(ref aimFrame) || (AllowDesktopFallback && fallbackDesktop.GetAimToggleDown());
        public bool IsAimHeld() => AllowDesktopFallback && fallbackDesktop.IsAimHeld();
        public bool GetReloadDown() => Consume(ref reloadFrame) || (AllowDesktopFallback && fallbackDesktop.GetReloadDown());
        public bool GetHolsterToggleDown() => Consume(ref holsterFrame) || (AllowDesktopFallback && fallbackDesktop.GetHolsterToggleDown());
        public bool GetWeaponSlot1Down() => Consume(ref slot1Frame) || (AllowDesktopFallback && fallbackDesktop.GetWeaponSlot1Down());
        public bool GetWeaponSlot2Down() => Consume(ref slot2Frame) || (AllowDesktopFallback && fallbackDesktop.GetWeaponSlot2Down());
        public float GetWeaponScrollDelta() => AllowDesktopFallback ? fallbackDesktop.GetWeaponScrollDelta() : 0f;

        public bool GetPerspectiveToggleDown() => Consume(ref perspFrame) || (AllowDesktopFallback && fallbackDesktop.GetPerspectiveToggleDown());
        public bool GetInteractDown() => Consume(ref interactFrame) || (AllowDesktopFallback && fallbackDesktop.GetInteractDown());
        public bool GetInventoryToggleDown() => Consume(ref invFrame) || (AllowDesktopFallback && fallbackDesktop.GetInventoryToggleDown());
        public bool GetMapToggleDown() => Consume(ref mapFrame) || (AllowDesktopFallback && fallbackDesktop.GetMapToggleDown());
        public bool GetPauseToggleDown() => Consume(ref pauseFrame) || (AllowDesktopFallback && fallbackDesktop.GetPauseToggleDown());
        public bool GetCancelOverlayDown() => Consume(ref cancelFrame) || (AllowDesktopFallback && fallbackDesktop.GetCancelOverlayDown());

        public void EndFrame()
        {
            lookDelta = Vector2.zero;
            int expire = Time.frameCount - 1;
            if (crouchFrame < expire) crouchFrame = -10;
            if (jumpFrame < expire) jumpFrame = -10;
            if (fireDownFrame < expire) fireDownFrame = -10;
            if (fireUpFrame < expire) fireUpFrame = -10;
            if (aimFrame < expire) aimFrame = -10;
            if (reloadFrame < expire) reloadFrame = -10;
            if (holsterFrame < expire) holsterFrame = -10;
            if (slot1Frame < expire) slot1Frame = -10;
            if (slot2Frame < expire) slot2Frame = -10;
            if (perspFrame < expire) perspFrame = -10;
            if (interactFrame < expire) interactFrame = -10;
            if (invFrame < expire) invFrame = -10;
            if (mapFrame < expire) mapFrame = -10;
            if (pauseFrame < expire) pauseFrame = -10;
            if (cancelFrame < expire) cancelFrame = -10;
        }
    }
}
