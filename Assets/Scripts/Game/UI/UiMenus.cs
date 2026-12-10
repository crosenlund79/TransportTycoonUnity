using System.Collections.Generic;
using System.IO;
using System.Linq;
using TT.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace TT.Game.UI
{
    public sealed partial class UiRoot
    {
        bool resumeAfterMenu;

        VisualElement MenuPanel(string title, float width, bool dim = true)
        {
            CloseMenus(false);
            var shade = new VisualElement();
            shade.style.position = Position.Absolute; shade.style.left = 0; shade.style.right = 0; shade.style.top = 0; shade.style.bottom = 0;
            shade.style.backgroundColor = dim ? new Color(0, 0, 0, 0.45f) : Color.clear;
            shade.style.alignItems = Align.Center; shade.style.justifyContent = Justify.Center;
            var box = U.Box(U.Panel, 18); box.style.width = width;
            var t = U.L(title, 26, U.Accent, true); t.style.unityTextAlign = TextAnchor.MiddleCenter; t.style.marginBottom = 10;
            box.Add(t);
            shade.Add(box);
            menuLayer.Add(shade);
            return box;
        }

        public void CloseMenus(bool resume)
        {
            menuLayer.Clear();
            if (resume && resumeAfterMenu && S.W != null) { S.TogglePause(); }
            resumeAfterMenu = false;
        }

        static Button Big(string text, System.Action a, string tip = null)
        {
            var b = U.B(text, a, -1, tip); b.style.height = 38; b.style.fontSize = 17; b.style.marginTop = 4; return b;
        }

        // ------------------------------------------------------------------ main menu
        public void ShowMainMenu()
        {
            hud.style.display = DisplayStyle.None;
            var box = MenuPanel("Ironvale Transport", 460, false);
            box.style.backgroundColor = new Color(0.1f, 0.12f, 0.15f, 0.9f);
            var sub = U.L("A transport management prototype", 14, U.Dim); sub.style.unityTextAlign = TextAnchor.MiddleCenter; box.Add(sub);
            box.Add(U.Space(1, 10));
            var seedField = U.Field(new IntegerField("Map seed") { value = Random.Range(1, 999999) });
            seedField.style.color = U.Text;
            var newRow = U.Row(seedField, U.B("Random", () => seedField.value = Random.Range(1, 999999)));
            seedField.style.flexGrow = 1;
            box.Add(newRow);
            box.Add(Big("New game", () => { CloseMenus(false); Boot.StartNew(seedField.value); }, "Generate a new 128×128 world from the seed. The same seed always gives the same map."));
            string autoInfo = null, manualInfo = null;
            bool hasAuto = File.Exists(GameSession.AutoSlot) && SaveLoad.Peek(GameSession.AutoSlot, out autoInfo);
            bool hasManual = File.Exists(GameSession.ManualSlot) && SaveLoad.Peek(GameSession.ManualSlot, out manualInfo);
            var cont = Big("Continue (autosave)", () => LoadSlot(GameSession.AutoSlot), hasAuto ? autoInfo : "No autosave yet");
            cont.SetEnabled(hasAuto); box.Add(cont);
            var load = Big("Load saved game", () => LoadSlot(GameSession.ManualSlot), hasManual ? manualInfo : "No saved game yet");
            load.SetEnabled(hasManual); box.Add(load);
            if (hasAuto) { var l = U.L("Autosave: " + autoInfo, 12, U.Dim); box.Add(l); }
            if (hasManual) { var l = U.L("Saved game: " + manualInfo, 12, U.Dim); box.Add(l); }
            box.Add(U.Space(1, 8));
            box.Add(U.L("Performance benchmark (shared rail and road networks, ~40% trains):", 13, U.Dim));
            var bench = U.Row();
            foreach (int n in new[] { 50, 100, 250, 500 }) { int k = n; var b = U.B($"{n} vehicles", () => { CloseMenus(false); Boot.StartBenchmark(k); }, -1, $"Runs {k} moving vehicles at 4× speed for 60 s and reports frame times."); b.style.flexGrow = 1; bench.Add(b); }
            box.Add(bench);
            box.Add(U.Space(1, 8));
            box.Add(Big("Settings", () => ShowSettings(ShowMainMenu)));
            box.Add(Big("Quit", () => { Application.Quit(); }));
            var foot = U.L($"Saves: {GameSession.SaveDir}", 11, U.Dim); foot.style.marginTop = 8; box.Add(foot);
        }

        void LoadSlot(string path)
        {
            try
            {
                var w = SaveLoad.Load(path);
                CloseMenus(false);
                S.Begin(w);
                S.SetSpeed(1);
                Boot.FocusStart();
                Toast($"Loaded game: {w.DateText}, {Money.Format(w.Company.Money)}.", U.Good, 5);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Load failed: " + e);
                Toast("Could not load the saved game: " + e.Message, U.Bad, 8);
            }
        }

        // ------------------------------------------------------------------ pause menu
        public void TogglePauseMenu()
        {
            if (menuLayer.childCount > 0) { CloseMenus(true); return; }
            if (S.W == null) return;
            bool wasRunning = !S.Paused;
            if (wasRunning) S.TogglePause();
            ShowPauseMenu();
            resumeAfterMenu = wasRunning;
        }

        void ShowPauseMenu()
        {
            bool resume = resumeAfterMenu;
            var box = MenuPanel("Paused", 380);
            resumeAfterMenu = resume;
            box.Add(Big("Resume", () => CloseMenus(true)));
            box.Add(Big("Save game", () =>
            {
                if (S.Benchmark) { Toast("Benchmark sessions are not saved.", U.Warn, 4); return; }
                if (S.SaveTo(GameSession.ManualSlot, out var err)) Toast($"Game saved ({S.W.DateText}).", U.Good, 4); else Toast("Save failed: " + err, U.Bad, 6);
                CloseMenus(true);
            }, "One manual save slot (overwritten). The game also autosaves every three months."));
            bool hasManual = File.Exists(GameSession.ManualSlot);
            var load = Big("Load saved game", () => LoadSlot(GameSession.ManualSlot)); load.SetEnabled(hasManual); box.Add(load);
            box.Add(Big("Settings", () => ShowSettings(ShowPauseMenu)));
            box.Add(Big("Exit to main menu", () => { CloseMenus(false); T.SetTool(BuildTool.None); S.End(); Boot.ShowMenuBackdrop(); ShowMainMenu(); }));
            box.Add(Big("Quit", () => Application.Quit()));
        }

        // ------------------------------------------------------------------ settings
        void ShowSettings(System.Action back)
        {
            bool resume = resumeAfterMenu;
            var box = MenuPanel("Settings", 520, S.W != null);
            resumeAfterMenu = resume;
            var q = U.Field(new DropdownField("Graphics quality", GameSettings.QualityNames.ToList(), GameSettings.Quality));
            q.RegisterValueChangedCallback(_ => { GameSettings.Quality = q.index; GameSettings.ApplyQuality(S.Rig.Cam); ApplyRuntimeQuality(); });
            Tooltips.Set(q, "Low: short shadows, no ambient occlusion, fewer trees and night lights. High: long soft shadows, SSAO, full detail.");
            box.Add(q);
            var res = Screen.resolutions.Select(r => $"{r.width}×{r.height}").Distinct().ToList();
            if (res.Count == 0) res.Add($"{Screen.width}×{Screen.height}");
            string cur = $"{GameSettings.Width}×{GameSettings.Height}";
            var rd = U.Field(new DropdownField("Resolution", res, Mathf.Max(0, res.IndexOf(cur))));
            rd.RegisterValueChangedCallback(_ => { var p = rd.value.Split('×'); GameSettings.Width = int.Parse(p[0]); GameSettings.Height = int.Parse(p[1]); GameSettings.ApplyDisplay(); });
            box.Add(rd);
            var fs = U.Field(new Toggle("Fullscreen") { value = GameSettings.Fullscreen });
            fs.RegisterValueChangedCallback(e => { GameSettings.Fullscreen = e.newValue; GameSettings.ApplyDisplay(); });
            box.Add(fs);
            box.Add(VolumeSlider("Master volume", GameSettings.MasterVolume, v => GameSettings.MasterVolume = v));
            box.Add(VolumeSlider("Effects volume", GameSettings.EffectsVolume, v => GameSettings.EffectsVolume = v));
            box.Add(VolumeSlider("Ambience volume", GameSettings.AmbienceVolume, v => GameSettings.AmbienceVolume = v));
            var dn = U.Field(new Toggle("Day / night cycle") { value = GameSettings.DayNightCycle });
            dn.RegisterValueChangedCallback(e => { GameSettings.DayNightCycle = e.newValue; S.Sky.Enabled = e.newValue; });
            box.Add(dn);
            var es = U.Field(new Toggle("Edge scrolling") { value = GameSettings.EdgeScroll });
            es.RegisterValueChangedCallback(e => { GameSettings.EdgeScroll = e.newValue; S.Rig.EdgeScroll = e.newValue; });
            box.Add(es);
            foreach (var e in new VisualElement[] { q, rd, fs, dn, es }) e.style.color = U.Text;
            box.Add(U.L("F3 toggles the performance overlay.", 12, U.Dim));
            box.Add(Big("Back", () => { GameSettings.Save(); back(); }));
        }

        VisualElement VolumeSlider(string label, float value, System.Action<float> set)
        {
            var s = U.Field(new Slider(label, 0, 1) { value = value });
            s.style.color = U.Text;
            s.RegisterValueChangedCallback(e => { set(e.newValue); });
            return s;
        }

        public System.Action ApplyRuntimeQualityHook;
        void ApplyRuntimeQuality() => ApplyRuntimeQualityHook?.Invoke();

        // ------------------------------------------------------------------ benchmark report
        public void ShowBenchmarkReport(string text)
        {
            var box = MenuPanel("Benchmark result", 640);
            var l = U.L(text, 13); box.Add(l);
            box.Add(Big("Main menu", () => { CloseMenus(false); S.End(); Boot.ShowMenuBackdrop(); ShowMainMenu(); }));
            box.Add(Big("Keep watching", () => CloseMenus(false)));
        }
    }
}
