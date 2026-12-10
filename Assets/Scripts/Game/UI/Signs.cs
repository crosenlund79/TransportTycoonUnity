using System.Collections.Generic;
using TT.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace TT.Game.UI
{
    /// <summary>Name signs above towns and stations, anchored to the world and clickable.</summary>
    public sealed class Signs
    {
        readonly UiRoot ui;
        readonly VisualElement layer;
        readonly List<(Label l, int id, bool town)> pool = new List<(Label, int, bool)>();
        World lastWorld;

        public Signs(UiRoot ui, VisualElement layer) { this.ui = ui; this.layer = layer; }

        Label Make(bool town)
        {
            var l = U.L("", town ? 15 : 12, Color.white, town);
            l.style.position = Position.Absolute;
            l.style.backgroundColor = town ? new Color(0.1f, 0.12f, 0.16f, 0.72f) : new Color(0.16f, 0.3f, 0.42f, 0.85f);
            U.Pad(l, 3); l.style.paddingLeft = l.style.paddingRight = 6; U.Radius(l, 3);
            l.style.whiteSpace = WhiteSpace.NoWrap;
            layer.Add(l);
            return l;
        }

        public void Update()
        {
            var w = ui.S.W;
            if (w != lastWorld) { foreach (var p in pool) p.l.RemoveFromHierarchy(); pool.Clear(); lastWorld = w; }
            if (w == null || Bootstrap.I.Backdrop || ui.S.Benchmark) { foreach (var p in pool) p.l.style.display = DisplayStyle.None; return; }
            var cam = ui.S.Rig.Cam; var panel = layer.panel; if (panel == null) return;
            float dist = ui.S.Rig.Distance;
            int k = 0;
            foreach (var t in w.Towns) Place(ref k, true, t.Id, $"{t.Name}  {t.Population:N0}", new Vector3(t.CX + 0.5f, ui.S.SafeHeight(t.CX + 0.5f, t.CY + 0.5f) + 1.4f, t.CY + 0.5f), cam, panel);
            if (dist < 60f)
                foreach (var st in w.Stations)
                {
                    if (st == null) continue;
                    int waiting = st.TotalWaiting;
                    string text = waiting > 0 ? $"{st.Name}  ({waiting})" : st.Name;
                    Place(ref k, false, st.Id, text, new Vector3(st.SignX + 0.5f, ui.S.SafeHeight(st.SignX + 0.5f, st.SignY + 0.5f) + 0.7f, st.SignY + 0.5f), cam, panel);
                }
            for (int i = k; i < pool.Count; i++) pool[i].l.style.display = DisplayStyle.None;
        }

        void Place(ref int k, bool town, int id, string text, Vector3 world, Camera cam, IPanel panel)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z < 0 || sp.x < -100 || sp.x > Screen.width + 100 || sp.y < -50 || sp.y > Screen.height + 50) return;
            while (pool.Count <= k)
            {
                var l = Make(town);
                int idx = pool.Count;
                l.RegisterCallback<ClickEvent>(_ =>
                {
                    var e = pool[idx];
                    var ww = ui.S.W; if (ww == null) return;
                    if (e.town) { if (e.id < ww.Towns.Count) ui.OpenTown(ww.Towns[e.id]); }
                    else { var st = ww.GetStation(e.id); if (st != null) ui.OpenStation(st); }
                });
                pool.Add((l, -1, town));
            }
            var p = pool[k];
            if (p.town != town)
            {
                p.l.style.fontSize = town ? 15 : 12;
                p.l.style.unityFontStyleAndWeight = town ? FontStyle.Bold : FontStyle.Normal;
                p.l.style.backgroundColor = town ? new Color(0.1f, 0.12f, 0.16f, 0.72f) : new Color(0.16f, 0.3f, 0.42f, 0.85f);
            }
            pool[k] = (p.l, id, town);
            if (p.l.text != text) p.l.text = text;
            Vector2 pp = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(sp.x, Screen.height - sp.y));
            p.l.style.display = DisplayStyle.Flex;
            p.l.style.left = pp.x - p.l.resolvedStyle.width * 0.5f;
            p.l.style.top = pp.y - 12;
            k++;
        }
    }
}
