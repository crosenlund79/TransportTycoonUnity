using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace TT.Game.UI
{
    /// <summary>Small helpers to build UI Toolkit trees in code with a consistent look.</summary>
    public static class U
    {
        public static readonly Color Panel = new Color(0.12f, 0.14f, 0.17f, 0.94f);
        public static readonly Color PanelLight = new Color(0.19f, 0.22f, 0.26f, 0.96f);
        public static readonly Color Header = new Color(0.17f, 0.33f, 0.45f, 1f);
        public static readonly Color Accent = new Color(0.95f, 0.72f, 0.25f, 1f);
        public static readonly Color Text = new Color(0.92f, 0.93f, 0.9f);
        public static readonly Color Dim = new Color(0.66f, 0.7f, 0.72f);
        public static readonly Color Good = new Color(0.45f, 0.85f, 0.45f);
        public static readonly Color Bad = new Color(0.95f, 0.45f, 0.4f);
        public static readonly Color Warn = new Color(0.98f, 0.78f, 0.35f);
        public static readonly Color Btn = new Color(0.25f, 0.29f, 0.34f);
        public static readonly Color BtnHover = new Color(0.32f, 0.38f, 0.45f);
        public static readonly Color BtnActive = new Color(0.2f, 0.45f, 0.62f);

        public static VisualElement Col(params VisualElement[] kids) { var e = new VisualElement(); e.style.flexDirection = FlexDirection.Column; foreach (var k in kids) if (k != null) e.Add(k); return e; }
        public static VisualElement Row(params VisualElement[] kids) { var e = new VisualElement(); e.style.flexDirection = FlexDirection.Row; e.style.alignItems = Align.Center; foreach (var k in kids) if (k != null) e.Add(k); return e; }
        public static VisualElement Space(float w = 8, float h = 8) { var e = new VisualElement(); e.style.width = w; e.style.height = h; e.style.flexShrink = 0; return e; }
        public static VisualElement Grow() { var e = new VisualElement(); e.style.flexGrow = 1; return e; }

        public static Label L(string text, float size = 14, Color? color = null, bool bold = false)
        {
            var l = new Label(text);
            l.style.fontSize = size;
            l.style.color = color ?? Text;
            l.style.marginLeft = l.style.marginRight = 0; l.style.paddingLeft = l.style.paddingRight = 2;
            l.style.marginTop = l.style.marginBottom = 1;
            if (bold) l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.whiteSpace = WhiteSpace.Normal;
            return l;
        }
        public static Label H(string text) { var l = L(text, 15, Accent, true); l.style.marginTop = 6; return l; }

        public static Button B(string text, Action onClick, float width = -1, string tip = null)
        {
            var b = new Button(() => { TT.Game.Bootstrap.I?.Audio?.PlayUi("click", 0.35f); onClick?.Invoke(); }) { text = text };
            StyleButton(b);
            if (width > 0) b.style.width = width;
            if (tip != null) Tooltips.Set(b, tip);
            return b;
        }
        public static void StyleButton(Button b, float fontSize = 14)
        {
            b.style.backgroundColor = Btn;
            b.style.color = Text;
            b.style.fontSize = fontSize;
            b.style.borderTopWidth = b.style.borderBottomWidth = b.style.borderLeftWidth = b.style.borderRightWidth = 1;
            var bc = new Color(0.36f, 0.42f, 0.48f);
            b.style.borderTopColor = b.style.borderBottomColor = b.style.borderLeftColor = b.style.borderRightColor = bc;
            Radius(b, 4);
            b.style.paddingLeft = b.style.paddingRight = 8; b.style.paddingTop = b.style.paddingBottom = 3;
            b.style.marginLeft = b.style.marginRight = 2; b.style.marginTop = b.style.marginBottom = 2;
            b.RegisterCallback<MouseEnterEvent>(_ => { if (!b.ClassListContains("on")) b.style.backgroundColor = BtnHover; });
            b.RegisterCallback<MouseLeaveEvent>(_ => { if (!b.ClassListContains("on")) b.style.backgroundColor = Btn; });
        }
        public static void SetOn(Button b, bool on)
        {
            if (on) b.AddToClassList("on"); else b.RemoveFromClassList("on");
            b.style.backgroundColor = on ? BtnActive : Btn;
        }
        public static void Radius(VisualElement e, float r) { e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r; }
        public static void Pad(VisualElement e, float p) { e.style.paddingLeft = e.style.paddingRight = e.style.paddingTop = e.style.paddingBottom = p; }
        public static void Border(VisualElement e, Color c, float w = 1)
        {
            e.style.borderTopWidth = e.style.borderBottomWidth = e.style.borderLeftWidth = e.style.borderRightWidth = w;
            e.style.borderTopColor = e.style.borderBottomColor = e.style.borderLeftColor = e.style.borderRightColor = c;
        }
        public static VisualElement Box(Color bg, float pad = 8)
        {
            var e = new VisualElement();
            e.style.backgroundColor = bg; Pad(e, pad); Radius(e, 6);
            Border(e, new Color(0, 0, 0, 0.35f));
            return e;
        }
        /// <summary>Cargo colours brightened enough to read on dark panels.</summary>
        public static Color UiColor(Color c) { float l = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f; return l < 0.45f ? Color.Lerp(c, Color.white, 0.45f - l + 0.15f) : c; }
        public static VisualElement Bar(float fraction, Color c, float width = 120, float height = 8)
        {
            c = UiColor(c);
            var bg = new VisualElement(); bg.style.width = width; bg.style.height = height; bg.style.flexShrink = 0; bg.style.backgroundColor = new Color(1, 1, 1, 0.12f); Radius(bg, 3);
            var fg = new VisualElement(); fg.style.width = Length.Percent(Mathf.Clamp01(fraction) * 100f); fg.style.height = Length.Percent(100); fg.style.backgroundColor = c; Radius(fg, 3);
            bg.Add(fg); return bg;
        }
        public static VisualElement Swatch(Color c, float s = 10) { c = UiColor(c); var e = new VisualElement(); e.style.width = s; e.style.height = s; e.style.backgroundColor = c; Radius(e, 2); e.style.marginRight = 4; e.style.flexShrink = 0; return e; }
        public static ScrollView Scroll(float maxHeight)
        {
            var s = new ScrollView(ScrollViewMode.Vertical);
            s.style.maxHeight = maxHeight;
            s.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            return s;
        }
        /// <summary>Readable dark input fields (text, integer, dropdown, slider labels) on our dark panels.</summary>
        public static T Field<T>(T f) where T : VisualElement
        {
            f.style.color = Text;
            f.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                f.Query(className: "unity-base-text-field__input").ForEach(e => { e.style.backgroundColor = new Color(0.08f, 0.09f, 0.11f); e.style.color = Text; });
                f.Query(className: "unity-base-popup-field__input").ForEach(e => { e.style.backgroundColor = new Color(0.08f, 0.09f, 0.11f); e.style.color = Text; });
                f.Query<Label>().ForEach(l => l.style.color = Text);
                f.Query(className: "unity-text-element").ForEach(e => e.style.color = Text);
            });
            return f;
        }
        public static string Money(long v) => TT.Sim.Money.Format(v);
        public static Color MoneyColor(long v) => v < 0 ? Bad : Good;
    }

    /// <summary>A draggable window with a title bar, close button and content area.</summary>
    public class Window
    {
        public readonly VisualElement Root, Content, TitleBar;
        public readonly Label Title;
        public string Key;
        public Action OnClosed;
        public Action Refresh;
        public float RefreshInterval = 0.3f;
        internal float nextRefresh;
        public bool Closed { get; private set; }
        Vector2 dragStart, posStart; bool dragging;

        public Window(string title, float width)
        {
            Root = new VisualElement();
            Root.style.position = Position.Absolute;
            Root.style.width = width;
            Root.style.backgroundColor = U.Panel;
            U.Radius(Root, 6); U.Border(Root, new Color(0, 0, 0, 0.5f));
            TitleBar = U.Row();
            TitleBar.style.backgroundColor = U.Header;
            TitleBar.style.borderTopLeftRadius = TitleBar.style.borderTopRightRadius = 6;
            TitleBar.style.paddingLeft = 8; TitleBar.style.paddingRight = 2; TitleBar.style.height = 28;
            Title = U.L(title, 15, Color.white, true);
            Title.style.flexGrow = 1; Title.style.whiteSpace = WhiteSpace.NoWrap; Title.style.overflow = Overflow.Hidden;
            var close = U.B("×", Close); close.style.width = 26; close.style.paddingLeft = close.style.paddingRight = 0; close.style.fontSize = 16;
            TitleBar.Add(Title); TitleBar.Add(close);
            Content = new VisualElement(); U.Pad(Content, 8);
            Root.Add(TitleBar); Root.Add(Content);
            TitleBar.RegisterCallback<PointerDownEvent>(e => { dragging = true; dragStart = e.position; posStart = new Vector2(Root.resolvedStyle.left, Root.resolvedStyle.top); TitleBar.CapturePointer(e.pointerId); Root.BringToFront(); });
            TitleBar.RegisterCallback<PointerMoveEvent>(e => { if (!dragging) return; Vector2 d = (Vector2)e.position - dragStart; Root.style.left = posStart.x + d.x; Root.style.top = Mathf.Max(0, posStart.y + d.y); });
            TitleBar.RegisterCallback<PointerUpEvent>(e => { dragging = false; TitleBar.ReleasePointer(e.pointerId); });
            Root.RegisterCallback<PointerDownEvent>(_ => Root.BringToFront(), TrickleDown.TrickleDown);
        }
        public void Close()
        {
            if (Closed) return;
            Closed = true;
            Root.RemoveFromHierarchy();
            OnClosed?.Invoke();
        }
    }

    /// <summary>Hover tooltips for any element.</summary>
    public static class Tooltips
    {
        static readonly Dictionary<VisualElement, Func<string>> tips = new Dictionary<VisualElement, Func<string>>();
        public static VisualElement Hovered;
        public static void Set(VisualElement e, string text) => Set(e, () => text);
        public static void Set(VisualElement e, Func<string> text)
        {
            bool had = tips.ContainsKey(e);
            tips[e] = text;
            if (had) return;
            e.RegisterCallback<MouseEnterEvent>(_ => Hovered = e);
            e.RegisterCallback<MouseLeaveEvent>(_ => { if (Hovered == e) Hovered = null; });
            e.RegisterCallback<DetachFromPanelEvent>(_ => { if (Hovered == e) Hovered = null; tips.Remove(e); });
        }
        public static string Current() => Hovered != null && tips.TryGetValue(Hovered, out var f) ? f() : null;
    }
}
