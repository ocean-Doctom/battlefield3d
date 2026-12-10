using System;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using Battlefield3D.Core;

namespace Battlefield3D.UI
{
    /// <summary>
    /// 统一 UI Toolkit 生命周期与样式封装句柄：
    /// 负责创建/销毁独立 UIDocument、PanelSettings、PanelTextSettings 与全局 SDF 字体，
    /// 消除各界面脚本重复的 30+ 行样板代码与资源泄漏风险。
    /// </summary>
    public sealed class UiDocumentHandle : IDisposable
    {
        public GameObject GameObject { get; private set; }
        public PanelSettings PanelSettings { get; private set; }
        public PanelTextSettings TextSettings { get; private set; }
        public FontAsset SdfFont { get; private set; }
        public VisualElement Root { get; private set; }

        public UiDocumentHandle(string name, int sortingOrder, int fontAtlasSize = 48, bool alwaysScaleWithScreen = true)
        {
            GameObject = new GameObject(name);
            PanelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            if (alwaysScaleWithScreen || Application.isMobilePlatform)
            {
                PanelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                PanelSettings.referenceResolution = new Vector2Int(1280, 720);
                PanelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                PanelSettings.match = 0.5f;
            }
            else
            {
                PanelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
                PanelSettings.scale = 1f;
            }
            PanelSettings.sortingOrder = sortingOrder;

            TextSettings = ScriptableObject.CreateInstance<PanelTextSettings>();
            PanelSettings.textSettings = TextSettings;
            SdfFont = GameFontProvider.CreateSdfFont(fontAtlasSize);

            var doc = GameObject.AddComponent<UIDocument>();
            doc.panelSettings = PanelSettings;
            Root = doc.rootVisualElement;
            UiKit.FillParent(Root);
            Root.pickingMode = PickingMode.Ignore;
        }

        public void Dispose()
        {
            if (GameObject) UnityEngine.Object.Destroy(GameObject);
            if (PanelSettings) UnityEngine.Object.Destroy(PanelSettings);
            if (TextSettings) UnityEngine.Object.Destroy(TextSettings);
            if (SdfFont) UnityEngine.Object.Destroy(SdfFont);
            GameObject = null;
            PanelSettings = null;
            TextSettings = null;
            SdfFont = null;
            Root = null;
        }
    }

    /// <summary>
    /// 公共纯自绘 UI Toolkit 控件工厂（零 ThemeStyleSheet 依赖、统一视觉规范）。
    /// </summary>
    public static class UiKit
    {
        public static void FillParent(VisualElement ve)
        {
            ve.style.position = Position.Absolute;
            ve.style.left = 0;
            ve.style.right = 0;
            ve.style.top = 0;
            ve.style.bottom = 0;
        }

        public static void SetRadius(VisualElement ve, float r)
        {
            ve.style.borderTopLeftRadius = ve.style.borderTopRightRadius =
                ve.style.borderBottomLeftRadius = ve.style.borderBottomRightRadius = r;
        }

        public static void SetBorder(VisualElement ve, float w, Color c)
        {
            ve.style.borderLeftWidth = ve.style.borderRightWidth =
                ve.style.borderTopWidth = ve.style.borderBottomWidth = w;
            ve.style.borderLeftColor = ve.style.borderRightColor =
                ve.style.borderTopColor = ve.style.borderBottomColor = c;
        }

        public static Label Label(string text, int fontSize, Color color, FontAsset font, bool bold = false)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            if (font) l.style.unityFontDefinition = FontDefinition.FromSDFFont(font);
            l.style.fontSize = fontSize;
            l.style.color = color;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            return l;
        }

        public static VisualElement CircleButton(float diameter, float right, float bottom, Color bg, Color border, float borderW, Action onClick = null)
        {
            var b = new VisualElement();
            b.style.position = Position.Absolute;
            b.style.right = right;
            b.style.bottom = bottom;
            b.style.width = diameter;
            b.style.height = diameter;
            SetRadius(b, diameter * 0.5f);
            b.style.backgroundColor = bg;
            SetBorder(b, borderW, border);
            b.style.alignItems = Align.Center;
            b.style.justifyContent = Justify.Center;
            b.RegisterCallback<PointerEnterEvent>(_ => b.style.opacity = 0.88f);
            b.RegisterCallback<PointerLeaveEvent>(_ => b.style.opacity = 1f);
            if (onClick != null)
                b.RegisterCallback<PointerDownEvent>(evt => { onClick(); evt.StopPropagation(); });
            return b;
        }

        public static VisualElement ProgressBar(float height, Color trackColor, Color fillColor, out VisualElement fillEl)
        {
            float r = height * 0.5f;
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.style.height = height;
            track.style.backgroundColor = trackColor;
            SetRadius(track, r);
            track.style.overflow = Overflow.Hidden;

            fillEl = new VisualElement { pickingMode = PickingMode.Ignore };
            fillEl.style.height = Length.Percent(100);
            fillEl.style.width = Length.Percent(100);
            fillEl.style.backgroundColor = fillColor;
            SetRadius(fillEl, r);
            track.Add(fillEl);
            return track;
        }
    }
}
