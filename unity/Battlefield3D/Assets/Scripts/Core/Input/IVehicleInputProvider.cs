using UnityEngine;

namespace Battlefield3D.Core
{
    /// <summary>
    /// 载具驾驶输入。桌面端和触屏各自实现，载具控制器只读这个接口。
    /// </summary>
    public interface IVehicleInputProvider
    {
        float Steer { get; }
        float Throttle { get; }
        bool Handbrake { get; }
        bool InteractDown { get; }
        bool Boost { get; }
        Vector2 Look { get; }
    }

    public sealed class DesktopVehicleInput : IVehicleInputProvider
    {
        public static readonly DesktopVehicleInput Instance = new DesktopVehicleInput();

        public float Steer => InputRouter.DesktopSource.GetMoveAxis().x;
        public float Throttle => InputRouter.DesktopSource.GetMoveAxis().y;
        public bool Handbrake => InputRouter.DesktopSource.IsBrakeHeld();
        public bool InteractDown => InputRouter.DesktopSource.GetInteractDown();
        public bool Boost => InputRouter.DesktopSource.IsSprintHeld();
        public Vector2 Look => InputRouter.DesktopSource.GetLookDelta();
    }

    public sealed class MobileVehicleInput : IVehicleInputProvider
    {
        public static readonly MobileVehicleInput Instance = new MobileVehicleInput();

        float steer;
        float throttle;
        bool handbrake;
        bool boost;
        int interactFrame = -10;

        public float Steer => steer;
        public float Throttle => throttle;
        public bool Handbrake => handbrake;
        public bool Boost => boost;

        public bool InteractDown
        {
            get
            {
                if (interactFrame < 0) return false;
                bool hit = Time.frameCount <= interactFrame + 1;
                interactFrame = -10;
                return hit;
            }
        }

        public Vector2 Look => InputRouter.MobileSource.GetLookDelta();

        public void SetSteer(float value) => steer = Mathf.Clamp(value, -1f, 1f);
        public void SetThrottle(float value) => throttle = Mathf.Clamp(value, -1f, 1f);
        public void SetHandbrake(bool held) => handbrake = held;
        public void SetBoost(bool held) => boost = held;
        public void TriggerInteract() => interactFrame = Time.frameCount;

        public void ClearDrive()
        {
            steer = 0f;
            throttle = 0f;
            handbrake = false;
            boost = false;
        }
    }
}
