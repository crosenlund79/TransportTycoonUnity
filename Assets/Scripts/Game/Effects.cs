using System.Collections.Generic;
using TT.Sim;
using UnityEngine;

namespace TT.Game
{
    /// <summary>Smoke, steam, exhaust, industrial chimneys, loading puffs and floating money text.</summary>
    public sealed class Effects : MonoBehaviour
    {
        public GameSession S;
        public ToolController T;
        ParticleSystem ps;
        ParticleSystem.EmitParams ep;
        readonly Dictionary<int, float> nextEmit = new Dictionary<int, float>();
        readonly Dictionary<int, int> lastDeliveryDay = new Dictionary<int, int>();
        readonly Plane[] planes = new Plane[6];
        float chimneyTimer;
        int lastWorldHash;

        void Start()
        {
            var go = new GameObject("Smoke");
            go.transform.SetParent(transform, false);
            ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 5000; main.startSpeed = 0; main.startLifetime = 3f; main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.gravityModifier = 0;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.35f), new Keyframe(0.3f, 0.75f), new Keyframe(1, 1.4f)));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0f, 0), new GradientAlphaKey(0.85f, 0.08f), new GradientAlphaKey(0.45f, 0.5f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.05f); vel.y = new ParticleSystem.MinMaxCurve(0.0f); vel.z = new ParticleSystem.MinMaxCurve(0.03f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.08f; noise.frequency = 0.6f; noise.quality = ParticleSystemNoiseQuality.Low;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = WorldView.SmokeMat; r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.maxParticleSize = 0.25f;
            ps.Play();
        }

        void Emit(Vector3 p, Vector3 vel, float size, float life, Color c)
        {
            ep.position = p; ep.velocity = vel; ep.startSize = size; ep.startLifetime = life; ep.startColor = c;
            ep.rotation = Random.Range(0f, 360f);
            ps.Emit(ep, 1);
        }

        bool InView(Vector3 p) { for (int i = 0; i < 6; i++) if (planes[i].GetDistanceToPoint(p) < -1f) return false; return true; }

        void LateUpdate()
        {
            var w = S.W;
            if (w == null || ps == null) return;
            int wh = w.GetHashCode();
            if (wh != lastWorldHash) { lastWorldHash = wh; ps.Clear(); nextEmit.Clear(); lastDeliveryDay.Clear(); }
            var cam = S.Rig.Cam;
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            float now = Time.time;
            float speedK = S.Paused ? 0f : 1f;
            float night = S.Sky.Night;
            float tint = Mathf.Lerp(1f, 0.38f, night);
            float camH = cam.transform.position.y;
            float density = GameSettings.Smoke * (camH > 70 ? 0.35f : camH > 35 ? 0.7f : 1f);
            if (density <= 0.01f || speedK == 0f) { UpdateDeliveries(w); return; }
            float simRate = GameSession.Speeds[S.SpeedIndex];

            // vehicle exhaust
            foreach (var ex in S.Vehicles.Exhausts)
            {
                if (!InView(ex.pos)) continue;
                float interval = ex.steam ? Mathf.Lerp(0.35f, 0.09f, ex.power) : Mathf.Lerp(0.9f, 0.3f, ex.power);
                interval /= Mathf.Sqrt(simRate) * density;
                if (nextEmit.TryGetValue(ex.vid, out float t) && now < t) continue;
                nextEmit[ex.vid] = now + interval * Random.Range(0.8f, 1.2f);
                if (ex.steam)
                    Emit(ex.pos, new Vector3(0, 0.35f, 0) - ex.fwd * 0.05f, Random.Range(0.12f, 0.18f), Random.Range(2.2f, 3.2f), new Color(0.92f * tint, 0.92f * tint, 0.94f * tint, 0.9f));
                else
                    Emit(ex.pos, new Vector3(0, 0.12f, 0) - ex.fwd * 0.05f, Random.Range(0.04f, 0.07f), Random.Range(0.9f, 1.4f), new Color(0.35f * tint, 0.35f * tint, 0.37f * tint, 0.55f));
            }

            // industrial chimneys
            chimneyTimer -= Time.deltaTime * Mathf.Sqrt(simRate) * density;
            if (chimneyTimer <= 0)
            {
                chimneyTimer = 0.12f;
                foreach (var ch in S.View.Chimneys)
                {
                    if (ch.industry < 0 || ch.industry >= w.Industries.Count) continue;
                    var ind = w.Industries[ch.industry];
                    if (!ind.Active && Random.value > 0.15f) continue;
                    if (!InView(ch.pos) || Random.value > 0.5f) continue;
                    bool cooling = ind.Type == IndustryType.PowerStation && ch.pos.y - S.SafeHeight(ch.pos.x, ch.pos.z) < 1.0f;
                    float g2 = cooling ? 0.95f : ind.Type == IndustryType.SteelMill ? 0.55f : 0.7f;
                    Emit(ch.pos + new Vector3(Random.Range(-0.03f, 0.03f), 0, Random.Range(-0.03f, 0.03f)), new Vector3(0.03f, cooling ? 0.22f : 0.3f, 0.02f), cooling ? Random.Range(0.3f, 0.45f) : Random.Range(0.14f, 0.22f), Random.Range(4f, 6f), new Color(g2 * tint, g2 * tint, g2 * tint * 1.02f, cooling ? 0.6f : 0.75f));
                }
            }

            // loading/unloading puffs in cargo colours
            foreach (var v in w.Vehicles)
            {
                if (v.CargoActivity <= 0 || v.State != VState.AtStation) continue;
                if (!S.Vehicles.Infos.TryGetValue(v.Id, out var info) || !InView(info.Pos)) continue;
                if (Random.value > 0.25f * density) continue;
                CargoType c = CargoType.Passengers;
                foreach (var h in v.Holds()) { if (h.capacity > 0) { c = h.cargo; break; } }
                Color cc = CargoInfo.Get(c).Color; cc.a = 0.9f;
                Vector3 p = info.Pos - info.Fwd * Random.Range(0f, info.Radius) + Vector3.up * 0.18f;
                Emit(p, new Vector3(Random.Range(-0.05f, 0.05f), 0.25f, Random.Range(-0.05f, 0.05f)), 0.05f, 0.8f, cc);
            }
            UpdateDeliveries(w);
        }

        void UpdateDeliveries(World w)
        {
            if (S.Benchmark) return;
            foreach (var v in w.Vehicles)
            {
                if (v.LastDeliveryDay < 0) continue;
                if (lastDeliveryDay.TryGetValue(v.Id, out int d) && d == v.LastDeliveryDay) continue;
                bool fresh = lastDeliveryDay.ContainsKey(v.Id) || w.Day - v.LastDeliveryDay <= 1;
                lastDeliveryDay[v.Id] = v.LastDeliveryDay;
                if (!fresh || v.LastDeliveryIncome == 0) continue;
                if (S.Vehicles.Infos.TryGetValue(v.Id, out var info)) FloatingMoney(v.LastDeliveryIncome, info.Pos + Vector3.up * 0.4f);
            }
        }

        public void FloatingMoney(long amount, Vector3 pos)
        {
            if (amount == 0 || Bootstrap.I == null || Bootstrap.I.Ui == null) return;
            Bootstrap.I.Ui.AddFloater((amount > 0 ? "+" : "−") + Money.Format(System.Math.Abs(amount)), amount > 0 ? new Color(0.5f, 1f, 0.5f) : new Color(1f, 0.55f, 0.45f), pos);
        }
    }
}
