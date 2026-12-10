using System.Collections.Generic;
using TT.Sim;
using UnityEngine;

namespace TT.Game
{
    /// <summary>
    /// All sounds are synthesised at startup (no audio assets). Looping engine sounds are assigned to a small
    /// pool of positional sources for the vehicles and industries nearest the listener; one-shots are rate
    /// limited per sound so that many simultaneous events never stack into noise.
    /// </summary>
    public sealed class AudioSystem : MonoBehaviour
    {
        public GameSession S;
        const int Rate = 44100;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
        readonly List<AudioSource> oneShots = new List<AudioSource>();
        readonly List<AudioSource> loops = new List<AudioSource>();
        readonly List<AudioSource> industryLoops = new List<AudioSource>();
        AudioSource ambience, nightAmbience, ui;
        Transform listener;
        readonly List<(float d, Vector3 p, int kind, float speed, int id)> cands = new List<(float, Vector3, int, float, int)>();
        readonly Dictionary<int, float> chuffPhase = new Dictionary<int, float>();
        System.Random rnd = new System.Random(5);

        void Start()
        {
            // move the listener off the camera to the ground focus so zoom does not mute the world
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None)) Destroy(l);
            var lg = new GameObject("Listener"); listener = lg.transform; lg.AddComponent<AudioListener>();
            Build();
            for (int i = 0; i < 10; i++) oneShots.Add(MakeSource("oneshot", false));
            for (int i = 0; i < 8; i++) loops.Add(MakeSource("vehicleLoop", true));
            for (int i = 0; i < 3; i++) industryLoops.Add(MakeSource("industryLoop", true));
            ambience = MakeSource("ambience", true, 0f); ambience.clip = clips["ambience"]; ambience.Play();
            nightAmbience = MakeSource("night", true, 0f); nightAmbience.clip = clips["crickets"]; nightAmbience.Play();
            ui = MakeSource("ui", false, 0f);
            S.Sound += OnSound;
        }

        AudioSource MakeSource(string name, bool loop, float spatial = 1f)
        {
            var go = new GameObject("Audio_" + name); go.transform.SetParent(transform, false);
            var a = go.AddComponent<AudioSource>();
            a.loop = loop; a.playOnAwake = false; a.spatialBlend = spatial; a.dopplerLevel = 0;
            a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 2f; a.maxDistance = 28f;
            return a;
        }

        public void PlayUi(string name, float vol = 0.5f)
        {
            if (!clips.TryGetValue(name, out var c)) return;
            ui.PlayOneShot(c, vol * GameSettings.EffectsVolume);
        }

        void OnSound(string name, int x, int y)
        {
            if (S.W == null || Bootstrap.I.Backdrop) return;
            if (name == "cash") { PlayAt("cash", new Vector3(x + 0.5f, S.SafeHeight(x + 0.5f, y + 0.5f), y + 0.5f), 0.55f, 0.25f); return; }
            if (name == "build" || name == "demolish" || name == "buy") { PlayUi(name, 0.7f); return; }
            PlayAt(name, new Vector3(x + 0.5f, S.SafeHeight(x + 0.5f, y + 0.5f), y + 0.5f), name == "road_depart" ? 0.3f : 0.6f, name == "road_depart" ? 0.4f : 0.9f);
        }

        void PlayAt(string name, Vector3 pos, float vol, float minInterval)
        {
            if (!clips.TryGetValue(name, out var c)) return;
            if ((pos - listener.position).sqrMagnitude > 32f * 32f) return;
            if (lastPlayed.TryGetValue(name, out float t) && Time.unscaledTime - t < minInterval) return;
            int same = 0; AudioSource free = null;
            foreach (var s in oneShots) { if (s.isPlaying) { if (s.clip == c) same++; } else if (free == null) free = s; }
            if (same >= 2 || free == null) return;
            lastPlayed[name] = Time.unscaledTime;
            free.transform.position = pos; free.clip = c; free.volume = vol * GameSettings.EffectsVolume; free.pitch = 0.95f + (float)rnd.NextDouble() * 0.1f; free.Play();
        }

        void LateUpdate()
        {
            AudioListener.volume = GameSettings.MasterVolume;
            if (S.W == null || listener == null) { foreach (var l in loops) l.volume = 0; return; }
            var rig = S.Rig;
            listener.position = new Vector3(rig.Focus.x, S.SafeHeight(rig.Focus.x, rig.Focus.z) + Mathf.Min(rig.Distance * 0.35f, 14f), rig.Focus.z);
            listener.rotation = Quaternion.Euler(0, rig.Cam.transform.eulerAngles.y, 0);
            bool paused = S.Paused;
            float zoomFade = Mathf.InverseLerp(70f, 20f, rig.Distance);   // world sounds fade out when zoomed far out
            float night = S.Sky.Night;
            float ambVol = GameSettings.AmbienceVolume * Mathf.Lerp(0.6f, 0.3f, Mathf.InverseLerp(10, 80, rig.Distance));
            ambience.volume = Mathf.MoveTowards(ambience.volume, ambVol * (1 - night * 0.7f), Time.unscaledDeltaTime);
            nightAmbience.volume = Mathf.MoveTowards(nightAmbience.volume, ambVol * night * 0.8f * zoomFade, Time.unscaledDeltaTime);

            // nearest vehicles get the loop sources
            cands.Clear();
            if (!paused)
                foreach (var kv in S.Vehicles.Infos)
                {
                    var v = S.W.GetVehicle(kv.Key); if (v == null) continue;
                    float d = (kv.Value.Pos - listener.position).sqrMagnitude;
                    if (d > 26f * 26f) continue;
                    int kind = v is Train t ? (t.Cars.Count > 0 && t.Cars[0].Def.Style == 0 ? 0 : 1) : 2;
                    cands.Add((d, kv.Value.Pos, kind, v.CurrentSpeed / Mathf.Max(0.1f, v.MaxSpeed), v.Id));
                }
            cands.Sort((a, b) => a.d.CompareTo(b.d));
            float fx = GameSettings.EffectsVolume * zoomFade;
            for (int i = 0; i < loops.Count; i++)
            {
                var src = loops[i];
                if (i < cands.Count)
                {
                    var c = cands[i];
                    string clipName = c.kind == 0 ? "steamloop" : c.kind == 1 ? "diesel" : "engine";
                    var clip = clips[clipName];
                    if (src.clip != clip) { src.clip = clip; src.time = (float)rnd.NextDouble() * clip.length * 0.9f; src.Play(); }
                    if (!src.isPlaying) src.Play();
                    src.transform.position = c.p;
                    float sp = Mathf.Clamp01(c.speed);
                    src.pitch = c.kind == 2 ? 0.75f + sp * 0.6f : c.kind == 1 ? 0.8f + sp * 0.45f : 0.7f + sp * 0.9f;
                    float target = (c.kind == 2 ? 0.18f : 0.32f) * (0.35f + 0.65f * sp) * fx;
                    src.volume = Mathf.MoveTowards(src.volume, target, Time.unscaledDeltaTime * 2f);
                    // rail clatter on top for trains, steam chuffs follow speed
                    if (c.kind != 2 && sp > 0.15f)
                    {
                        chuffPhase.TryGetValue(c.id, out float ph);
                        ph += Time.deltaTime * sp * GameSession.Speeds[S.SpeedIndex] * 2.2f;
                        if (ph >= 1f) { ph -= 1f; if (i < 3) PlayAt(c.kind == 0 ? "chuff" : "clack", c.p, (c.kind == 0 ? 0.35f : 0.22f) * zoomFade, 0.07f); }
                        chuffPhase[c.id] = ph;
                    }
                }
                else src.volume = Mathf.MoveTowards(src.volume, 0, Time.unscaledDeltaTime * 2f);
            }

            // industries hum when the camera is near
            var inds = new List<(float d, Industry ind)>();
            foreach (var ind in S.W.Industries)
            {
                var p = new Vector3(ind.CenterX + 0.5f, 0, ind.CenterY + 0.5f);
                float d = (new Vector3(listener.position.x, 0, listener.position.z) - p).sqrMagnitude;
                if (d < 22f * 22f && ind.Type != IndustryType.Forest) inds.Add((d, ind));
            }
            inds.Sort((a, b) => a.d.CompareTo(b.d));
            for (int i = 0; i < industryLoops.Count; i++)
            {
                var src = industryLoops[i];
                if (i < inds.Count && !paused)
                {
                    if (src.clip == null) { src.clip = clips["machinery"]; src.Play(); }
                    var ind = inds[i].ind;
                    src.transform.position = new Vector3(ind.CenterX + 0.5f, S.SafeHeight(ind.CenterX + 0.5f, ind.CenterY + 0.5f) + 0.5f, ind.CenterY + 0.5f);
                    src.pitch = ind.Type == IndustryType.SteelMill ? 0.8f : ind.Type == IndustryType.PowerStation ? 0.65f : 1f;
                    src.volume = Mathf.MoveTowards(src.volume, (ind.Active ? 0.22f : 0.06f) * fx, Time.unscaledDeltaTime);
                }
                else src.volume = Mathf.MoveTowards(src.volume, 0, Time.unscaledDeltaTime);
            }
        }

        // =============================================================== synthesis
        void Build()
        {
            var r = new System.Random(1234);
            float N() => (float)(r.NextDouble() * 2 - 1);
            clips["steamloop"] = Make("steamloop", 2f, (t, i) => Lowpass(N() * 0.25f, 0.08f) + 0.08f * Mathf.Sin(2 * Mathf.PI * 55 * t), crossfade: true);
            ResetLp();
            clips["diesel"] = Make("diesel", 2f, (t, i) =>
            {
                float f = 42f; float s = 0;
                for (int h = 1; h <= 6; h++) s += Mathf.Sin(2 * Mathf.PI * f * h * t + h) / h;
                return 0.35f * s * (0.8f + 0.2f * Mathf.Sin(2 * Mathf.PI * 7 * t)) + Lowpass(N(), 0.05f) * 0.15f;
            }, crossfade: true);
            ResetLp();
            clips["engine"] = Make("engine", 1f, (t, i) =>
            {
                float f = 60f; float s = 0;
                for (int h = 1; h <= 5; h++) s += Mathf.Sin(2 * Mathf.PI * f * h * t + h * 0.7f) / (h * 1.2f);
                return 0.3f * s * (0.85f + 0.15f * Mathf.Sin(2 * Mathf.PI * 15 * t)) + Lowpass(N(), 0.1f) * 0.08f;
            }, crossfade: true);
            ResetLp();
            clips["chuff"] = Make("chuff", 0.32f, (t, i) => Lowpass(N(), 0.25f) * Mathf.Exp(-t * 14f) * 0.9f);
            ResetLp();
            clips["clack"] = Make("clack", 0.3f, (t, i) =>
            {
                float a = t < 0.02f ? 1 : 0; float b = (t > 0.13f && t < 0.15f) ? 1 : 0;
                return Lowpass(N() * (a + b) * 0.9f, 0.5f) + (Mathf.Sin(2 * Mathf.PI * 900 * t) * (Mathf.Exp(-t * 60) + (t > 0.13f ? Mathf.Exp(-(t - 0.13f) * 60) : 0))) * 0.2f;
            });
            ResetLp();
            clips["whistle"] = Make("whistle", 1.3f, (t, i) =>
            {
                float env = Mathf.Clamp01(t * 12) * Mathf.Clamp01((1.3f - t) * 5);
                float f = 880 + 6 * Mathf.Sin(2 * Mathf.PI * 5 * t);
                return env * 0.3f * (Mathf.Sin(2 * Mathf.PI * f * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * f * 1.26f * t) + 0.2f * Mathf.Sin(2 * Mathf.PI * f * 2 * t)) + env * Lowpass(N(), 0.3f) * 0.08f;
            });
            ResetLp();
            clips["horn"] = Make("horn", 1.1f, (t, i) =>
            {
                float env = Mathf.Clamp01(t * 20) * Mathf.Clamp01((1.1f - t) * 6);
                float s = 0; foreach (float f in new[] { 311f, 392f, 466f }) s += Saw(f * t) * 0.33f;
                return env * 0.32f * s;
            });
            clips["road_depart"] = Make("road_depart", 0.5f, (t, i) => { float env = Mathf.Clamp01(t * 30) * Mathf.Clamp01((0.5f - t) * 8); return env * 0.25f * (Saw(420 * t) + Saw(523 * t)) * (t < 0.2f || t > 0.28f ? 1 : 0); });
            ResetLp();
            clips["machinery"] = Make("machinery", 3f, (t, i) =>
            {
                float hum = 0.18f * Mathf.Sin(2 * Mathf.PI * 50 * t) + 0.08f * Mathf.Sin(2 * Mathf.PI * 100 * t);
                float beat = (t * 1.333f) % 1f; float clank = beat < 0.05f ? Lowpass(N(), 0.6f) * (1 - beat / 0.05f) * 0.6f : 0;
                return hum + clank + Lowpass(N(), 0.03f) * 0.2f;
            }, crossfade: true);
            ResetLp();
            clips["build"] = Make("build", 0.45f, (t, i) =>
            {
                float k1 = Mathf.Exp(-t * 30), k2 = t > 0.18f ? Mathf.Exp(-(t - 0.18f) * 30) : 0;
                return (Lowpass(N(), 0.3f) * 0.7f + Mathf.Sin(2 * Mathf.PI * 120 * t) * 0.6f) * (k1 + k2);
            });
            ResetLp();
            clips["demolish"] = Make("demolish", 0.7f, (t, i) => Lowpass(N(), 0.2f + 0.3f * Mathf.Exp(-t * 6)) * Mathf.Exp(-t * 5) * 0.9f);
            clips["buy"] = Make("buy", 0.35f, (t, i) => 0.3f * (Mathf.Sin(2 * Mathf.PI * (t < 0.12f ? 660 : 880) * t)) * Mathf.Exp(-((t % 0.12f)) * 12));
            clips["cash"] = Make("cash", 0.5f, (t, i) => 0.25f * (Mathf.Sin(2 * Mathf.PI * 1318 * t) + 0.6f * Mathf.Sin(2 * Mathf.PI * 1760 * t)) * Mathf.Exp(-t * 7) * (t > 0.08f ? 1 : 0.6f));
            clips["click"] = Make("click", 0.05f, (t, i) => Mathf.Sin(2 * Mathf.PI * 1200 * t) * Mathf.Exp(-t * 120) * 0.4f);
            ResetLp();
            // countryside ambience: wind plus sparse bird chirps
            var birdR = new System.Random(77);
            var chirps = new List<(float t0, float f)>();
            for (int k = 0; k < 14; k++) chirps.Add(((float)birdR.NextDouble() * 9.5f, 2400f + (float)birdR.NextDouble() * 1800f));
            clips["ambience"] = Make("ambience", 10f, (t, i) =>
            {
                float wind = Lowpass(N(), 0.012f + 0.01f * Mathf.Sin(t * 0.7f)) * 1.6f;
                float b = 0;
                foreach (var c in chirps) { float dt = t - c.t0; if (dt > 0 && dt < 0.12f) b += Mathf.Sin(2 * Mathf.PI * (c.f + 900 * dt / 0.12f) * dt) * Mathf.Sin(Mathf.PI * dt / 0.12f) * 0.12f; }
                return wind * 0.35f + b;
            }, crossfade: true);
            clips["crickets"] = Make("crickets", 4f, (t, i) =>
            {
                float pulse = ((t * 18f) % 1f) < 0.35f ? 1 : 0; float group = Mathf.Sin(t * Mathf.PI * 0.9f) > 0 ? 1 : 0.2f;
                return Mathf.Sin(2 * Mathf.PI * 4300 * t) * pulse * group * 0.05f;
            }, crossfade: true);
        }

        float lp;
        void ResetLp() { lp = 0; }
        float Lowpass(float x, float a) { lp += (x - lp) * a; return lp; }
        static float Saw(float phase) => 2f * (phase - Mathf.Floor(phase + 0.5f));

        static AudioClip Make(string name, float seconds, System.Func<float, int, float> f, bool crossfade = false)
        {
            int n = (int)(seconds * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate, i), -1f, 1f);
            if (crossfade)
            {
                int fade = Rate / 4;
                for (int i = 0; i < fade; i++) { float k = i / (float)fade; data[i] = data[i] * k + data[n - fade + i] * (1 - k); }
                System.Array.Resize(ref data, n - fade);
                n -= fade;
            }
            else
            {
                // soften loop boundaries / clicks
                int e = Mathf.Min(200, n / 4);
                for (int i = 0; i < e; i++) { float k = i / (float)e; data[i] *= k; data[n - 1 - i] *= k; }
            }
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
