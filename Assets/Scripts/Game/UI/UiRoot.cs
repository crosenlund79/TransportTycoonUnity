using System;
using System.Collections.Generic;
using TT.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace TT.Game.UI
{
    /// <summary>Owns the UI Toolkit document: HUD, toolbar, windows, menus, tooltips and notifications.</summary>
    public sealed partial class UiRoot : MonoBehaviour
    {
        public GameSession S;
        public ToolController T;
        public Bootstrap Boot;
        UIDocument doc;
        VisualElement root, hud, winLayer, menuLayer, toastLayer;
        Label tipLabel, cursorLabel, hintLabel, overlayLabel, moneyLabel, dateLabel, loanLabel, statusLabel;
        readonly List<Button> speedButtons = new List<Button>();
        readonly Dictionary<BuildTool, Button> toolButtons = new Dictionary<BuildTool, Button>();
        Button pieceButton;
        readonly List<Window> windows = new List<Window>();
        readonly List<(VisualElement e, float until)> toasts = new List<(VisualElement, float)>();
        float hudRefresh;
        public Minimap Map;
        Signs signs;

        public bool PointerOverUI()
        {
            if (root?.panel == null || Mouse.current == null) return false;
            Vector2 sp = Mouse.current.position.ReadValue();
            Vector2 pp = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(sp.x, Screen.height - sp.y));
            var picked = root.panel.Pick(pp);
            return picked != null && picked != root;
        }
        public bool KeyboardCaptured()
        {
            var f = root?.panel?.focusController?.focusedElement as VisualElement;
            while (f != null) { if (f is TextField || f is IntegerField) return true; f = f.parent; }
            return false;
        }

        void Awake()
        {
            var ps = Resources.Load<PanelSettings>("UI/Panel");
            doc = gameObject.AddComponent<UIDocument>();
            doc.panelSettings = ps;
        }

        void Start()
        {
            root = doc.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.style.flexGrow = 1;
            signs = new Signs(this, Layer("signs"));
            hud = Layer("hud"); winLayer = Layer("windows"); toastLayer = Layer("toasts"); menuLayer = Layer("menus");
            BuildHud();
            tipLabel = U.L("", 13); tipLabel.style.position = Position.Absolute; tipLabel.style.backgroundColor = new Color(0.05f, 0.06f, 0.08f, 0.95f);
            U.Pad(tipLabel, 6); U.Radius(tipLabel, 4); tipLabel.style.maxWidth = 360; tipLabel.pickingMode = PickingMode.Ignore; tipLabel.style.display = DisplayStyle.None;
            root.Add(tipLabel);
            cursorLabel = U.L("", 13); cursorLabel.style.position = Position.Absolute; cursorLabel.pickingMode = PickingMode.Ignore;
            cursorLabel.style.backgroundColor = new Color(0.05f, 0.06f, 0.08f, 0.88f); U.Pad(cursorLabel, 5); U.Radius(cursorLabel, 4); cursorLabel.style.maxWidth = 460;
            root.Add(cursorLabel);

            S.Rig.PointerOverUI = PointerOverUI; S.Rig.KeyboardCaptured = KeyboardCaptured;
            T.PointerOverUI = PointerOverUI; T.KeyboardCaptured = KeyboardCaptured;
            T.OnSelectVehicle = v => OpenVehicle(v);
            T.OnSelectStation = st => OpenStation(st);
            T.OnSelectIndustry = i => OpenIndustry(i);
            T.OnSelectTown = t => OpenTown(t);
            T.OnSelectDepot = d => OpenDepot(d);
            T.OnMessage = (text, err) => { if (err) Toast(text, U.Bad, 5f); };
            S.WorldChanged += OnWorldChanged;
            ShowMainMenu();
        }

        VisualElement Layer(string name)
        {
            var e = new VisualElement { name = name };
            e.style.position = Position.Absolute; e.style.left = 0; e.style.top = 0; e.style.right = 0; e.style.bottom = 0;
            e.pickingMode = PickingMode.Ignore;
            root.Add(e);
            return e;
        }

        void OnWorldChanged()
        {
            foreach (var w in windows.ToArray()) w.Close();
            windows.Clear();
            foreach (var f in floaters) f.l.RemoveFromHierarchy();
            floaters.Clear();
            if (S.W != null) { S.W.NoticePosted += OnNotice; hud.style.display = Boot.Backdrop ? DisplayStyle.None : DisplayStyle.Flex; Map?.Rebuild(); }
        }

        void OnNotice(Notice n)
        {
            if (S.Benchmark) return;
            Color c = n.Kind switch { NoticeKind.Good => U.Good, NoticeKind.Warning => U.Warn, NoticeKind.Finance => U.Accent, NoticeKind.Town => new Color(0.7f, 0.85f, 1f), _ => U.Text };
            Toast(n.Text, c, 7f, n);
        }

        public void Toast(string text, Color c, float seconds, Notice n = null)
        {
            var box = U.Box(new Color(0.1f, 0.12f, 0.15f, 0.92f), 6);
            box.style.marginTop = 4; box.style.maxWidth = 620;
            box.style.borderLeftWidth = 4; box.style.borderLeftColor = c;
            box.Add(U.L(text, 13, U.Text));
            box.RegisterCallback<ClickEvent>(_ => { if (n != null) FocusNotice(n); box.RemoveFromHierarchy(); });
            toastStack.Add(box);
            toasts.Add((box, Time.unscaledTime + seconds));
            while (toastStack.childCount > 5) toastStack.RemoveAt(0);
        }
        void FocusNotice(Notice n)
        {
            if (S.W == null) return;
            if (n.VehicleId >= 0) { var v = S.W.GetVehicle(n.VehicleId); if (v != null) { OpenVehicle(v); if (S.Vehicles.Infos.TryGetValue(v.Id, out var i)) S.Rig.JumpTo(i.Pos); } }
            else if (n.FocusX >= 0) S.Rig.JumpTo(new Vector3(n.FocusX + 0.5f, 0, n.FocusY + 0.5f));
        }

        VisualElement toastStack;

        // ------------------------------------------------------------------ HUD
        void BuildHud()
        {
            hud.style.display = DisplayStyle.None;
            // top bar
            var top = U.Row();
            top.style.position = Position.Absolute; top.style.left = 0; top.style.right = 0; top.style.top = 0; top.style.height = 40;
            top.style.backgroundColor = new Color(0.09f, 0.11f, 0.14f, 0.92f); top.style.paddingLeft = 10; top.style.paddingRight = 6;
            moneyLabel = U.L("", 17, U.Good, true); moneyLabel.style.minWidth = 150;
            Tooltips.Set(moneyLabel, "Company bank balance. Click for finances and loans.");
            moneyLabel.RegisterCallback<ClickEvent>(_ => OpenFinance());
            loanLabel = U.L("", 13, U.Dim); loanLabel.style.minWidth = 120;
            dateLabel = U.L("", 16, U.Text, true); dateLabel.style.minWidth = 120; dateLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            top.Add(moneyLabel); top.Add(loanLabel); top.Add(U.Grow()); top.Add(dateLabel); top.Add(U.Space(8));
            string[] sp = { "❚❚", "1×", "2×", "4×", "8×" };
            string[] spTip = { "Pause (Space). Construction is still possible while paused.", "Normal speed: 1 day = 2 s (key 1)", "Double speed (key 2)", "4× speed (key 3)", "8× speed (key 4)" };
            for (int i = 0; i < sp.Length; i++)
            {
                int k = i;
                var b = U.B(sp[i], () => S.SetSpeed(k), 44, spTip[i]);
                speedButtons.Add(b); top.Add(b);
            }
            top.Add(U.Grow());
            top.Add(U.B("Finances", OpenFinance, -1, "Balance, monthly reports, loan"));
            top.Add(U.B("Vehicles", OpenVehicleList, -1, "All vehicles with profit and status"));
            top.Add(U.B("Stations", OpenStationList, -1, "All your stations"));
            top.Add(U.B("Messages", OpenMessages, -1, "Recent news and warnings"));
            top.Add(U.B("Guide", OpenGuide, -1, "How to set up your first profitable route (F1)"));
            top.Add(U.B("Menu", TogglePauseMenu, -1, "Save, load, settings (Esc)"));
            hud.Add(top);

            // tool bar (left)
            var bar = U.Col();
            bar.style.position = Position.Absolute; bar.style.left = 6; bar.style.top = 50;
            bar.style.backgroundColor = new Color(0.09f, 0.11f, 0.14f, 0.9f); U.Pad(bar, 4); U.Radius(bar, 6);
            void ToolBtn(BuildTool t, string label, string tip)
            {
                var b = U.B(label, () => { T.SetTool(T.Tool == t && !T.PieceMode ? BuildTool.None : t); }, 132, tip);
                b.style.unityTextAlign = TextAnchor.MiddleLeft;
                toolButtons[t] = b; bar.Add(b);
            }
            ToolBtn(BuildTool.None, "Select / Inspect", "Click vehicles, stations, industries and towns to inspect them (Esc)");
            bar.Add(U.Space(4, 4));
            ToolBtn(BuildTool.Road, "Road", "Build roads. Drag to build a line; bridges over the river are automatic.");
            ToolBtn(BuildTool.BusStop, "Bus stop", "Drive-through bus stop on a straight road (collects and delivers passengers)");
            ToolBtn(BuildTool.TruckStop, "Truck bay", "Drive-through truck loading bay on a straight road (freight)");
            ToolBtn(BuildTool.RoadDepot, "Road depot", "Buy and service buses and trucks");
            bar.Add(U.Space(4, 4));
            ToolBtn(BuildTool.Rail, "Railway", "Lay railway track by dragging. Curves and junctions form automatically.");
            pieceButton = U.B("Track piece", () => T.SetTool(T.Tool == BuildTool.Rail && T.PieceMode ? BuildTool.None : BuildTool.Rail, true), 132, "Place a single straight or curved track piece; R cycles the shape");
            pieceButton.style.unityTextAlign = TextAnchor.MiddleLeft; bar.Add(pieceButton);
            ToolBtn(BuildTool.RailStation, "Rail station", "Drag along straight track to build a station (up to 10 tiles)");
            ToolBtn(BuildTool.Signal, "Signal", "Block signals: one-way or two-way. Click again to cycle.");
            ToolBtn(BuildTool.RailDepot, "Train depot", "Buy and assemble trains");
            bar.Add(U.Space(4, 4));
            ToolBtn(BuildTool.Demolish, "Demolish", "Remove your track, roads and buildings (costs money)");
            hud.Add(bar);

            // hint line (bottom centre)
            var hintBox = U.Col();
            hintBox.style.position = Position.Absolute; hintBox.style.bottom = 8; hintBox.style.left = 150; hintBox.style.right = 300;
            hintBox.style.alignItems = Align.Center; hintBox.pickingMode = PickingMode.Ignore;
            toastStack = U.Col(); toastStack.style.alignItems = Align.Center; toastStack.pickingMode = PickingMode.Ignore;
            hintLabel = U.L("", 13, U.Text); hintLabel.style.backgroundColor = new Color(0.08f, 0.1f, 0.13f, 0.85f); U.Pad(hintLabel, 5); U.Radius(hintLabel, 4); hintLabel.pickingMode = PickingMode.Ignore;
            statusLabel = U.L("", 13, U.Dim); statusLabel.pickingMode = PickingMode.Ignore;
            hintBox.Add(toastStack); hintBox.Add(U.Space(4, 4)); hintBox.Add(hintLabel);
            hud.Add(hintBox);

            // F3 overlay
            overlayLabel = U.L("", 13, Color.white); overlayLabel.style.position = Position.Absolute; overlayLabel.style.right = 8; overlayLabel.style.top = 48;
            overlayLabel.style.backgroundColor = new Color(0, 0, 0, 0.65f); U.Pad(overlayLabel, 6); U.Radius(overlayLabel, 4); overlayLabel.pickingMode = PickingMode.Ignore;
            overlayLabel.style.display = DisplayStyle.None;
            hud.Add(overlayLabel);

            Map = new Minimap(this);
            hud.Add(Map.Root);
        }

        readonly FrameStats stats = new FrameStats();

        void Update()
        {
            stats.Push(Time.unscaledDeltaTime);
            HandleKeys();
            if (S.W != null)
            {
                if (Time.unscaledTime >= hudRefresh) { hudRefresh = Time.unscaledTime + 0.1f; RefreshHud(); }
                for (int i = windows.Count - 1; i >= 0; i--)
                {
                    var w = windows[i];
                    if (w.Closed) { windows.RemoveAt(i); continue; }
                    if (w.Refresh != null && Time.unscaledTime >= w.nextRefresh) { w.nextRefresh = Time.unscaledTime + w.RefreshInterval; try { w.Refresh(); } catch (Exception e) { Debug.LogException(e); } }
                }
                Map?.Update();
            }
            signs?.Update();
            for (int i = toasts.Count - 1; i >= 0; i--)
            {
                if (Time.unscaledTime > toasts[i].until || toasts[i].e.parent == null) { toasts[i].e.RemoveFromHierarchy(); toasts.RemoveAt(i); }
                else toasts[i].e.style.opacity = Mathf.Clamp01((toasts[i].until - Time.unscaledTime) / 0.8f);
            }
            UpdateCursorLabel();
            UpdateTooltip();
            UpdateFloaters();
        }

        readonly List<(Label l, Vector3 pos, float t0)> floaters = new List<(Label, Vector3, float)>();
        public void AddFloater(string text, Color c, Vector3 worldPos)
        {
            if (floaters.Count > 24) { floaters[0].l.RemoveFromHierarchy(); floaters.RemoveAt(0); }
            var l = U.L(text, 15, c, true); l.style.position = Position.Absolute; l.pickingMode = PickingMode.Ignore;
            l.style.unityTextOutlineColor = Color.black; l.style.unityTextOutlineWidth = 0.6f;
            toastLayer.Add(l);
            floaters.Add((l, worldPos, Time.unscaledTime));
        }
        void UpdateFloaters()
        {
            var cam = S.Rig.Cam;
            for (int i = floaters.Count - 1; i >= 0; i--)
            {
                var f = floaters[i];
                float age = Time.unscaledTime - f.t0;
                if (age > 2.2f || cam == null) { f.l.RemoveFromHierarchy(); floaters.RemoveAt(i); continue; }
                Vector3 sp = cam.WorldToScreenPoint(f.pos + Vector3.up * age * 0.25f);
                if (sp.z < 0) { f.l.style.display = DisplayStyle.None; continue; }
                Vector2 pp = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(sp.x, Screen.height - sp.y));
                f.l.style.display = DisplayStyle.Flex;
                f.l.style.left = pp.x - 30; f.l.style.top = pp.y - 10;
                f.l.style.opacity = Mathf.Clamp01((2.2f - age) / 0.6f);
            }
        }

        public void OpenGuideHint()
        {
            Toast("Welcome! Open the Guide (F1) for a step-by-step first route. Tip: a bus line between two nearby towns pays off quickly.", U.Accent, 12f);
            OpenGuide();
        }

        void HandleKeys()
        {
            var kb = Keyboard.current;
            if (kb == null || KeyboardCaptured()) return;
            if (kb.f3Key.wasPressedThisFrame) { GameSettings.ShowOverlay = !GameSettings.ShowOverlay; overlayLabel.style.display = GameSettings.ShowOverlay ? DisplayStyle.Flex : DisplayStyle.None; }
            if (S.W == null) return;
            if (kb.spaceKey.wasPressedThisFrame) S.TogglePause();
            if (kb.digit1Key.wasPressedThisFrame) S.SetSpeed(1);
            if (kb.digit2Key.wasPressedThisFrame) S.SetSpeed(2);
            if (kb.digit3Key.wasPressedThisFrame) S.SetSpeed(3);
            if (kb.digit4Key.wasPressedThisFrame) S.SetSpeed(4);
            if (kb.f1Key.wasPressedThisFrame) OpenGuide();
            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (T.Tool != BuildTool.None || T.Picking) { /* handled by tool controller */ }
                else if (menuLayer.childCount > 0) CloseMenus(resume: true);
                else if (T.SelectedVehicle >= 0 || T.HighlightStation >= 0) { T.SelectedVehicle = -1; T.HighlightStation = -1; CloseTopWindow(); }
                else if (windows.Count > 0) CloseTopWindow();
                else TogglePauseMenu();
            }
        }

        void CloseTopWindow()
        {
            for (int i = windows.Count - 1; i >= 0; i--) if (!windows[i].Closed) { windows[i].Close(); return; }
        }

        void RefreshHud()
        {
            var w = S.W; var c = w.Company;
            moneyLabel.text = U.Money(c.Money); moneyLabel.style.color = c.Money < 0 ? U.Bad : U.Good;
            loanLabel.text = c.Loan > 0 ? "Loan " + U.Money(c.Loan) : "No loan";
            dateLabel.text = w.DateText;
            for (int i = 0; i < speedButtons.Count; i++) U.SetOn(speedButtons[i], S.SpeedIndex == i);
            foreach (var kv in toolButtons) U.SetOn(kv.Value, T.Tool == kv.Key && !(kv.Key == BuildTool.Rail && T.PieceMode));
            U.SetOn(pieceButton, T.Tool == BuildTool.Rail && T.PieceMode);
            string hint = T.Hint;
            if (string.IsNullOrEmpty(hint) && S.Paused) hint = "Paused — press Space or a speed button to continue. You can still build.";
            hintLabel.text = hint ?? ""; hintLabel.style.display = string.IsNullOrEmpty(hint) ? DisplayStyle.None : DisplayStyle.Flex;
            if (GameSettings.ShowOverlay)
            {
                int active = 0, trains = 0;
                foreach (var v in w.Vehicles) if (v.State != VState.InDepot) { active++; if (v.IsTrain) trains++; }
                overlayLabel.text =
                    $"FPS {stats.Fps:0}  (avg {stats.AvgMs:0.0} ms, worst {stats.WorstMs:0.0} ms)\n" +
                    $"Active vehicles {active}  (trains {trains}, road {active - trains})\n" +
                    $"Sim {S.SimMsLastFrame:0.00} ms/frame, last tick {w.LastTickMs:0.00} ms, {S.TicksLastFrame} ticks\n" +
                    $"Sim time {w.DateText}  speed {GameSession.Speeds[S.SpeedIndex]}×\n" +
                    $"Drawn {S.Vehicles.DrawnVehicles} vehicle parts, {S.Vehicles.DrawnInstances} instances\n" +
                    $"Quality {GameSettings.QualityNames[GameSettings.Quality]}  {Screen.width}×{Screen.height}";
            }
        }

        void UpdateCursorLabel()
        {
            string txt = null; bool ok = true;
            if (S.W != null && T.Tool != BuildTool.None && !PointerOverUI()) txt = T.PlanLabel(out ok);
            if (string.IsNullOrEmpty(txt) || Mouse.current == null) { cursorLabel.style.display = DisplayStyle.None; return; }
            cursorLabel.style.display = DisplayStyle.Flex;
            cursorLabel.text = txt;
            cursorLabel.style.color = ok ? U.Text : U.Bad;
            Vector2 sp = Mouse.current.position.ReadValue();
            Vector2 pp = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(sp.x, Screen.height - sp.y));
            cursorLabel.style.left = pp.x + 18; cursorLabel.style.top = pp.y + 18;
        }

        void UpdateTooltip()
        {
            string tip = Tooltips.Current();
            if (string.IsNullOrEmpty(tip) || Mouse.current == null) { tipLabel.style.display = DisplayStyle.None; return; }
            tipLabel.text = tip; tipLabel.style.display = DisplayStyle.Flex;
            Vector2 sp = Mouse.current.position.ReadValue();
            Vector2 pp = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(sp.x, Screen.height - sp.y));
            float pw = root.resolvedStyle.width;
            tipLabel.style.left = Mathf.Min(pp.x + 16, pw - 370); tipLabel.style.top = pp.y + 20;
            tipLabel.BringToFront();
        }

        // ------------------------------------------------------------------ windows
        public Window OpenWindow(string key, string title, float width, Func<Window, bool> build, Vector2? pos = null)
        {
            foreach (var w in windows) if (!w.Closed && w.Key == key) { w.Root.BringToFront(); return w; }
            var win = new Window(title, width) { Key = key };
            if (!build(win)) return null;
            int n = windows.Count;
            Vector2 p = pos ?? new Vector2(160 + (n % 6) * 26, 60 + (n % 6) * 26);
            win.Root.style.left = p.x; win.Root.style.top = p.y;
            winLayer.Add(win.Root);
            windows.Add(win);
            win.Refresh?.Invoke();
            return win;
        }
        public void CloseWindow(string key) { foreach (var w in windows) if (!w.Closed && w.Key == key) w.Close(); }
    }

    public sealed class FrameStats
    {
        readonly float[] buf = new float[120]; int n, i;
        public void Push(float dt) { buf[i] = dt; i = (i + 1) % buf.Length; if (n < buf.Length) n++; }
        public float AvgMs { get { float s = 0; for (int k = 0; k < n; k++) s += buf[k]; return n > 0 ? s / n * 1000f : 0; } }
        public float WorstMs { get { float m = 0; for (int k = 0; k < n; k++) m = Mathf.Max(m, buf[k]); return m * 1000f; } }
        public float Fps => AvgMs > 0 ? 1000f / AvgMs : 0;
    }
}
