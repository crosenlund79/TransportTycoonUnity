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
        public Camera Cam;
        public Light Sun;
        [Tooltip("Development: start a generated world immediately with this seed (0 = show main menu).")]
        public int DevAutoStartSeed;

        void Awake()
        {
            I = this;
            Application.targetFrameRate = -1;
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
            OnCreated?.Invoke(this);
        }

        public static System.Action<Bootstrap> OnCreated;

        void Start()
        {
            if (DevAutoStartSeed != 0) StartNew(DevAutoStartSeed);
        }

        public void StartNew(int seed)
        {
            var w = MapGen.Generate(seed);
            Session.Begin(w);
            FocusStart();
        }

        public void FocusStart()
        {
            var w = Session.W;
            Vector3 focus = new Vector3(w.Map.W / 2f, 0, w.Map.H / 2f);
            if (w.Towns.Count > 0) { var t = w.Towns[0]; focus = new Vector3(t.CX + 0.5f, 0, t.CY + 0.5f); }
            Session.Rig.SnapTo(focus, 22f);
        }
    }
}
