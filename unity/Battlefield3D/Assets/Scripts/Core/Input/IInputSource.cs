using UnityEngine;

namespace Battlefield3D.Core
{
    /// <summary>
    /// 跨平台统一输入抽象接口：彻底解耦 PC 键鼠与安卓触屏控制。
    /// 所有玩法控制器（角色/视角/武器/背包/载具/空降/地图/暂停）均只读取此接口，零直接调用 UnityEngine.Input。
    /// </summary>
    public interface IInputSource
    {
        // 基础移动与视角
        Vector2 GetMoveAxis();
        Vector2 GetLookDelta();
        bool IsSprintHeld();
        bool IsCrouchHeld();
        bool GetCrouchDown();
        bool GetJumpDown();
        bool IsBrakeHeld();

        // 战斗与武器
        bool IsFireHeld();
        bool GetFireDown();
        bool GetFireUp();
        bool GetAimToggleDown();
        bool IsAimHeld();          // 按住右键：红点开镜，松开退出
        bool GetReloadDown();
        bool GetHolsterToggleDown();
        bool GetWeaponSlot1Down();
        bool GetWeaponSlot2Down();
        float GetWeaponScrollDelta();

        // 视角 / 交互 / 系统界面
        bool GetPerspectiveToggleDown();
        bool GetInteractDown();   // F 键：拾取 / 跳伞 / 开伞 / 上下车
        bool GetInventoryToggleDown(); // Tab
        bool GetMapToggleDown();       // M
        bool GetPauseToggleDown();     // Esc / P
        bool GetCancelOverlayDown();   // Esc

        /// <summary>帧末清理触屏瞬时按下状态。</summary>
        void EndFrame();
    }
}
