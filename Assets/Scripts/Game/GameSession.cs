using System;
using System.Diagnostics;
using System.IO;
using TT.Sim;
using UnityEngine;

namespace TT.Game
{
    /// <summary>
    /// Owns the running World and advances it in fixed ticks. Real-time mapping:
    /// 1 game day = SimConst.RealSecondsPerDay (2 s) at 1x; 30 ticks per day; speeds 1x/2x/4x/8x.
    /// </summary>
    public sealed class GameSession : MonoBehaviour
    {
        public static GameSession I;
        public World W;
        public WorldView View;
        public VehicleViews Vehicles;
        public DayNight Sky;
        public CameraRig Rig;
        public Light Sun;

        public static readonly int[] Speeds = { 0, 1, 2, 4, 8 };
        public int SpeedIndex = 1;
        public bool Paused => SpeedIndex == 0;
        int speedBeforePause = 1;
        double acc;
        public float Alpha;
        public int TicksLastFrame;
        public float SimMsLastFrame;
        public int MaxTicksPerFrame = 48;
        public bool Benchmark;
        public string BenchmarkLabel;

        public event Action WorldChanged;
        public event Action<string, int, int> Sound;

        public static string SaveDir => Application.persistentDataPath;
        public static string ManualSlot => Path.Combine(SaveDir, "manual.ttsave");
        public static string AutoSlot => Path.Combine(SaveDir, "autosave.ttsave");

        void Awake() { I = this; }

        public void SetSpeed(int idx)
        {
            idx = Mathf.Clamp(idx, 0, Speeds.Length - 1);
            if (idx == 0 && SpeedIndex != 0) speedBeforePause = SpeedIndex;
            SpeedIndex = idx;
        }
        public void TogglePause() => SetSpeed(Paused ? Mathf.Max(1, speedBeforePause) : 0);

        public void Begin(World w, bool benchmark = false, string label = null)
        {
            if (W != null) { W.SoundEvent -= OnSound; }
            W = w; World.Current = w;
            Benchmark = benchmark; BenchmarkLabel = label;
            W.SoundEvent += OnSound;
            acc = 0;
            View.Init(w);
            Vehicles.W = w;
            Rig.MapSize = new Vector2(w.Map.W, w.Map.H);
            Rig.GroundHeight = (x, z) => SafeHeight(x, z);
            WorldChanged?.Invoke();
        }

        void OnSound(string name, int x, int y) => Sound?.Invoke(name, x, y);

        public float SafeHeight(float x, float z)
        {
            if (W == null) return 0;
            x = Mathf.Clamp(x, 0, W.Map.W - 0.001f); z = Mathf.Clamp(z, 0, W.Map.H - 0.001f);
            return W.Map.SurfaceHeight(x, z);
        }

        public void End()
        {
            if (W != null) W.SoundEvent -= OnSound;
            W = null; World.Current = null; Vehicles.W = null;
        }

        public bool SaveTo(string path, out string error)
        {
            error = null;
            try { SaveLoad.Save(W, path); return true; }
            catch (Exception e) { error = e.Message; UnityEngine.Debug.LogWarning("Save failed: " + e); return false; }
        }

        readonly Stopwatch sw = new Stopwatch();

        void Update()
        {
            if (W == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.25f);
            int speed = Speeds[SpeedIndex];
            TicksLastFrame = 0;
            sw.Restart();
            if (speed > 0)
            {
                acc += dt * speed * SimConst.TicksPerDay / SimConst.RealSecondsPerDay;
                int n = (int)acc;
                if (n > MaxTicksPerFrame) { n = MaxTicksPerFrame; acc = n; }
                for (int i = 0; i < n; i++)
                {
                    W.Tick();
                    TicksLastFrame++;
                    // keep the frame responsive if the simulation gets expensive
                    if (sw.ElapsedMilliseconds > 40) { acc = n; break; }
                }
                acc -= TicksLastFrame;
                if (acc < 0) acc = 0;
                Alpha = (float)Math.Min(1.0, acc);
            }
            SimMsLastFrame = (float)sw.Elapsed.TotalMilliseconds;
            if (W.AutosaveRequested && !Benchmark)
            {
                W.AutosaveRequested = false;
                if (SaveTo(AutoSlot, out _)) W.Notify("Game autosaved.", NoticeKind.Info);
            }
            Vehicles.Alpha = Alpha;
        }

        void LateUpdate()
        {
            if (W == null) return;
            Sky.SetTime(W.Day, W.DayFraction + Alpha / SimConst.TicksPerDay);
            Sky.Apply(Rig.Cam, View.StreetLamps, Vehicles);
            Vehicles.Night = Sky.Night;
            if (Rig.FollowVehicle >= 0)
            {
                if (Vehicles.Infos.TryGetValue(Rig.FollowVehicle, out var info)) Rig.SetFollowTarget(info.Pos);
                else if (W.GetVehicle(Rig.FollowVehicle) == null) Rig.FollowVehicle = -1;
            }
        }
    }
}
