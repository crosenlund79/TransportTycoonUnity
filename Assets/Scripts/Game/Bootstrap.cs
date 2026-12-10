using TT.Game.UI;
using TT.Sim;
using UnityEngine;

namespace TT.Game
{
    /// <summary>Scene entry point: creates the runtime object graph. The scene holds only camera, sun, volume and this.</summary>
    [DefaultExecutionOrder(-100)]
    public sealed class Bootstrap : MonoBehaviour
    {
        public static Bootstrap I;
        public GameSession Session;
        public UiRoot Ui;
        public ToolController Tools;
        public Effects Fx;
        public AudioSystem Audio;
        public Camera Cam;
        public Light Sun;
        [Tooltip("Development: start a generated world immediately with this seed (0 = show main menu).")]
        public int DevAutoStartSeed;
        public bool Backdrop;

        void Awake()
        {
            I = this;
            // consistent number formatting (1,575 / 1.72) regardless of the Windows locale
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            GameSettings.Load();
            WorldView.LoadMaterials();
            if (Cam == null) Cam = Camera.main;
            if (Sun == null) Sun = FindFirstObjectByType<Light>();

            var root = new GameObject("Game");
            Session = root.AddComponent<GameSession>();
            Session.View = new GameObject("WorldView").AddComponent<WorldView>();
            Session.View.transform.SetParent(root.transform, false);
            Session.Vehicles = root.AddComponent<VehicleViews>();
            Session.Sky = root.AddComponent<DayNight>();
            Session.Sky.Sun = Sun;
            Session.Sun = Sun;
            Session.Rig = Cam.gameObject.GetComponent<CameraRig>();
            if (Session.Rig == null) Session.Rig = Cam.gameObject.AddComponent<CameraRig>();
            Session.Rig.Cam = Cam;

            root.AddComponent<SignalViews>().S = Session;
            Tools = root.AddComponent<ToolController>();
            Tools.S = Session;
            Fx = root.AddComponent<Effects>();
            Fx.S = Session; Fx.T = Tools;
            Audio = root.AddComponent<AudioSystem>();
            Audio.S = Session;
            var uiGo = new GameObject("UI");
            uiGo.transform.SetParent(root.transform, false);
            Ui = uiGo.AddComponent<UiRoot>();
            Ui.S = Session; Ui.T = Tools; Ui.Boot = this;
            Ui.ApplyRuntimeQualityHook = ApplyQuality;
            Tools.OnSpent = (cost, pos) => Fx.FloatingMoney(-cost, pos);
            ApplyQuality();
            GameSettings.ApplyDisplay();
            Session.Sky.Enabled = GameSettings.DayNightCycle;
            Session.Rig.EdgeScroll = GameSettings.EdgeScroll;
        }

        public void ApplyQuality()
        {
            GameSettings.ApplyQuality(Cam);
            Session.Sky.PointLightBudget = GameSettings.PointLights;
            if (Session.View.TreeDensity != GameSettings.TreeDensity)
            {
                Session.View.TreeDensity = GameSettings.TreeDensity;
                if (Session.W != null) Session.W.Map.MarkAllDirty();
            }
        }

        void Start()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-benchmark" && i + 1 < args.Length && int.TryParse(args[i + 1], out int n))
                {
                    string outPath = null;
                    for (int k = 0; k < args.Length - 1; k++) if (args[k] == "-benchmark-out") outPath = args[k + 1];
                    StartBenchmark(n, outPath, quitWhenDone: true);
                    return;
                }
            }
            if (DevAutoStartSeed != 0) StartNew(DevAutoStartSeed);
            else ShowMenuBackdrop();
        }

        /// <summary>Generated scenery behind the main menu, slowly orbiting.</summary>
        public void ShowMenuBackdrop()
        {
            var w = MapGen.Generate(1950);
            Backdrop = true;
            Session.Begin(w);
            Session.SetSpeed(1);
            var t = w.Towns[0];
            Session.Rig.SnapTo(new Vector3(t.CX + 0.5f, 0, t.CY + 0.5f), 34f);
        }

        void Update()
        {
            if (Backdrop && Session.W != null) Session.Rig.RotateBy(Time.unscaledDeltaTime * 2.5f);
            GameSettings.UpdateShadowDistance(Session.Rig.Distance);
        }

        public void StartNew(int seed)
        {
            Backdrop = false;
            var w = MapGen.Generate(seed);
            Session.Begin(w);
            Session.SetSpeed(1);
            FocusStart();
            Ui.OpenGuideHint();
        }

        public void FocusStart()
        {
            var w = Session.W;
            Vector3 focus = new Vector3(w.Map.W / 2f, 0, w.Map.H / 2f);
            if (w.Towns.Count > 0) { var t = w.Towns[0]; focus = new Vector3(t.CX + 0.5f, 0, t.CY + 0.5f); }
            Session.Rig.SnapTo(focus, 24f);
        }

        public void StartBenchmark(int vehicles, string outPath = null, bool quitWhenDone = false)
        {
            Backdrop = false;
            var sc = Benchmark.Build(vehicles, out int trains, out int road);
            Session.Begin(sc.W, benchmark: true, label: $"{vehicles} vehicles ({trains} trains, {road} road)");
            Session.Rig.SnapTo(new Vector3(Benchmark.Size / 2f, 0, Benchmark.Size / 2f), 105f);
            var runner = gameObject.GetComponent<BenchmarkRunner>();
            if (runner == null) runner = gameObject.AddComponent<BenchmarkRunner>();
            runner.Begin(this, vehicles, trains, road, outPath, quitWhenDone);
        }

        /// <summary>Loads one of the acceptance-test worlds into the live game (used for verification captures).</summary>
        public void StartScenario(string name, float warmupDays = 0)
        {
            Backdrop = false;
            Scenario sc = name switch
            {
                "bus" => Scenario.BusRoute(), "coal" => Scenario.CoalTrain(), "loop" => Scenario.PassingLoop(),
                "timber" => Scenario.TimberChain(), "steel" => Scenario.SteelSupply(true), _ => null
            };
            if (sc == null) return;
            if (warmupDays > 0) sc.RunDays(warmupDays);
            Session.Begin(sc.W);
            Session.SetSpeed(1);
            Session.Rig.SnapTo(new Vector3(sc.W.Map.W / 2f, 0, sc.W.Map.H / 2f), 40f);
        }

        void OnApplicationQuit() { GameSettings.Restore(); }
    }
}
