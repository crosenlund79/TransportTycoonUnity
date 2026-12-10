using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TT.Sim;
using UnityEngine;

namespace TT.Game
{
    /// <summary>
    /// Benchmark protocol: (1) deploy — run at 8× until every vehicle has left its depot (max 240 s real time);
    /// (2) measure 30 s at 1×; (3) measure 30 s at 4×. Fixed overview camera. Reports frame-time statistics,
    /// simulation cost and how many vehicles were actually moving, to screen and to a text file.
    /// </summary>
    public sealed class BenchmarkRunner : MonoBehaviour
    {
        Bootstrap boot;
        int total, trains, road;
        string outPath; bool quit;
        int phase = -1; float phaseStart;
        readonly List<float> frames = new List<float>();
        readonly List<float> simMs = new List<float>();
        readonly List<int> moving = new List<int>();
        readonly StringBuilder report = new StringBuilder();
        float deploySeconds;
        const float MeasureSeconds = 30f, DeployLimit = 240f;

        public void Begin(Bootstrap b, int n, int t, int r, string path, bool quitWhenDone)
        {
            boot = b; total = n; trains = t; road = r; outPath = path; quit = quitWhenDone;
            phase = 0; phaseStart = Time.realtimeSinceStartup;
            frames.Clear(); simMs.Clear(); moving.Clear(); report.Clear();
            boot.Session.SetSpeed(4);
            boot.Ui.Toast($"Benchmark: deploying {n} vehicles ({t} trains, {r} road vehicles) at 8× ...", UI.U.Accent, 8);
        }

        void Update()
        {
            if (phase < 0 || boot.Session.W == null || !boot.Session.Benchmark) { phase = -1; return; }
            var w = boot.Session.W;
            float now = UnityEngine.Time.realtimeSinceStartup;
            int active = 0, mov = 0;
            foreach (var v in w.Vehicles) { if (v.State != VState.InDepot) active++; if (v.CurrentSpeed > 0.01f) mov++; }
            if (phase == 0)
            {
                if (active >= total || now - phaseStart > DeployLimit)
                {
                    deploySeconds = now - phaseStart;
                    report.AppendLine(FormattableString.Invariant($"Deployment: {active}/{total} vehicles out of depots after {deploySeconds:0} s real time ({w.DateText})."));
                    NextPhase(1, 1);
                }
                return;
            }
            frames.Add(Time.unscaledDeltaTime);
            simMs.Add(boot.Session.SimMsLastFrame);
            moving.Add(mov);
            if (now - phaseStart >= MeasureSeconds)
            {
                Summarise(phase == 1 ? "1×" : "4×", active);
                if (phase == 1) NextPhase(2, 3);
                else Finish();
            }
        }

        void NextPhase(int p, int speedIdx)
        {
            phase = p; phaseStart = Time.realtimeSinceStartup;
            frames.Clear(); simMs.Clear(); moving.Clear();
            boot.Session.SetSpeed(speedIdx);
        }

        void Summarise(string speed, int active)
        {
            frames.Sort();
            float sum = 0; foreach (var f in frames) sum += f;
            float avg = sum / Mathf.Max(1, frames.Count);
            float p99 = frames[Mathf.Clamp((int)(frames.Count * 0.99f), 0, frames.Count - 1)];
            float p50 = frames[frames.Count / 2];
            float worst = frames[frames.Count - 1];
            float sim = 0; foreach (var s in simMs) sim += s; sim /= Mathf.Max(1, simMs.Count);
            float movAvg = 0; int movMin = int.MaxValue; foreach (var m in moving) { movAvg += m; movMin = Mathf.Min(movMin, m); } movAvg /= Mathf.Max(1, moving.Count);
            report.AppendLine(FormattableString.Invariant($"[{speed}] {frames.Count} frames: avg {1f / avg:0.0} FPS ({avg * 1000:0.00} ms), median {p50 * 1000:0.00} ms, 99th pct {p99 * 1000:0.00} ms (1% low {1f / p99:0.0} FPS), worst {worst * 1000:0.0} ms; simulation {sim:0.00} ms/frame; active {active}/{total}; moving at any instant avg {movAvg:0} (min {movMin})."));
        }

        void Finish()
        {
            phase = -1;
            var sb = new StringBuilder();
            sb.AppendLine($"Benchmark — {total} vehicles ({trains} trains, {road} road vehicles) on shared signalled rail loops and a road grid");
            sb.AppendLine($"Machine: {SystemInfo.processorType} ({SystemInfo.processorCount} threads), {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), {SystemInfo.systemMemorySize} MB RAM");
            sb.AppendLine($"Resolution {Screen.width}×{Screen.height}, quality {GameSettings.QualityNames[GameSettings.Quality]}, vSync off, {(Application.isEditor ? "Unity Editor (Play Mode)" : "standalone player")}, Unity {Application.unityVersion}");
            sb.AppendLine("Camera: fixed overview of the whole network. Measurement: 30 s at 1× then 30 s at 4× after deployment.");
            sb.Append(report);
            string text = sb.ToString();
            Debug.Log(text);
            try
            {
                string path = outPath ?? Path.Combine(GameSession.SaveDir, $"benchmark_{total}.txt");
                File.WriteAllText(path, text);
                text += $"\nSaved to {path}";
            }
            catch (System.Exception e) { Debug.LogWarning(e); }
            LastReport = text;
            if (quit) { Application.Quit(); return; }
            boot.Ui.ShowBenchmarkReport(text);
        }
        public static string LastReport;
    }
}
