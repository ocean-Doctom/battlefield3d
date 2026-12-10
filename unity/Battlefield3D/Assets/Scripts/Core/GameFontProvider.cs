using UnityEngine;
using UnityEngine.TextCore.Text;

namespace Battlefield3D.Core
{
    /// <summary>
    /// 全局统一字体提供器：全项目统一使用静态粗体黑体「思源黑体 Bold (NotoSansCJKsc-Bold.otf)」，
    /// 中英文与数字字重完全一致、粗壮硬朗有游戏质感，打包后无需依赖系统字体。
    /// </summary>
    public static class GameFontProvider
    {
        static readonly string[] FallbackOsFonts =
        {
            "Microsoft YaHei UI Bold",
            "Microsoft YaHei Bold",
            "SimHei",
            "Microsoft YaHei UI",
            "Arial"
        };

        static Font cachedFont;

        public static Font GetBaseFont(int size = 48)
        {
            if (cachedFont) return cachedFont;

            var bundled = Resources.Load<Font>("Fonts/NotoSansCJKsc-Bold");
            if (bundled)
            {
                cachedFont = bundled;
                return cachedFont;
            }

            var all = Resources.LoadAll<Font>("Fonts");
            if (all != null && all.Length > 0 && all[0])
            {
                cachedFont = all[0];
                return cachedFont;
            }

            cachedFont = Font.CreateDynamicFontFromOSFont(FallbackOsFonts, size);
            return cachedFont;
        }

        public static FontAsset CreateSdfFont(int size = 48)
        {
            var f = GetBaseFont(size);
            return f ? FontAsset.CreateFontAsset(f) : null;
        }
    }
}
