using UnityEngine;

namespace Battlefield3D.Core
{
    /// <summary>
    /// 全局输入路由调度器：根据 GameSettingsManager.IsMobileTouchEnabled 自动在 PC 键鼠与安卓触屏间无缝切换。
    /// 零 GC 静态单例访问，帧末自动重置触屏单帧触发标志。
    /// </summary>
    public sealed class InputRouter : MonoBehaviour
    {
        static readonly DesktopInputSource Desktop = new DesktopInputSource();
        static readonly MobileTouchInputSource Mobile = new MobileTouchInputSource();

        public static InputRouter Instance { get; private set; }
        public static MobileTouchInputSource MobileSource => Mobile;
        public static bool IsMobileActive => Application.isMobilePlatform
            && (!GameSettingsManager.Instance || GameSettingsManager.Instance.IsMobileTouchEnabled);
        public static IInputSource DesktopSource => Desktop;
        public static IInputService Current => IsMobileActive ? (IInputService)Mobile : Desktop;
        public static IVehicleInputProvider Vehicle => IsMobileActive
            ? (IVehicleInputProvider)MobileVehicleInput.Instance
            : DesktopVehicleInput.Instance;

        public static void EnsureInstance()
        {
            if (Instance) return;
            var go = new GameObject("InputRouter");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<InputRouter>();
        }

        void Awake()
        {
            if (Instance && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void LateUpdate()
        {
            Mobile.EndFrame();
        }
    }
}
