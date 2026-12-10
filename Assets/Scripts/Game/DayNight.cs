using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TT.Game
{
    /// <summary>
    /// Gradual day/night cycle. One full cycle lasts <see cref="DaysPerCycle"/> game days (decoupled from the
    /// calendar so that nights come round often enough to be seen). Drives sun, ambient, fog and the global
    /// shader factors for window/lamp emission, plus a small pool of real point lights near the camera.
    /// </summary>
    public sealed class DayNight : MonoBehaviour
    {
        public Light Sun;
        public float DaysPerCycle = 90f;
        public bool Enabled = true;
        public float Phase;            // 0..1, 0 = midnight, 0.5 = noon
        public float Night;            // 0 = day, 1 = full night
        public int PointLightBudget = 24;
        public float ForcePhase = -1f;  // >= 0 pins the time of day (settings / captures)

        static readonly int NightId = Shader.PropertyToID("_TT_Night");
        static readonly int WinId = Shader.PropertyToID("_TT_WindowColor");
        static readonly int LampId = Shader.PropertyToID("_TT_LampColor");

        readonly List<Light> pool = new List<Light>();
        readonly List<(float d, Vector3 p, Color c, float range)> cands = new List<(float, Vector3, Color, float)>();

        static readonly Gradient SunColor = Grad((0f, new Color(0.45f, 0.55f, 0.85f)), (0.22f, new Color(0.55f, 0.6f, 0.85f)), (0.27f, new Color(1f, 0.6f, 0.35f)), (0.35f, new Color(1f, 0.92f, 0.8f)), (0.5f, new Color(1f, 0.97f, 0.9f)), (0.65f, new Color(1f, 0.92f, 0.8f)), (0.73f, new Color(1f, 0.55f, 0.3f)), (0.78f, new Color(0.55f, 0.6f, 0.85f)), (1f, new Color(0.45f, 0.55f, 0.85f)));
        static readonly Gradient SkyColor = Grad((0f, new Color(0.07f, 0.09f, 0.17f)), (0.22f, new Color(0.1f, 0.12f, 0.22f)), (0.28f, new Color(0.85f, 0.6f, 0.5f)), (0.36f, new Color(0.62f, 0.77f, 0.92f)), (0.64f, new Color(0.62f, 0.77f, 0.92f)), (0.72f, new Color(0.9f, 0.55f, 0.4f)), (0.79f, new Color(0.12f, 0.13f, 0.24f)), (1f, new Color(0.07f, 0.09f, 0.17f)));

        static Gradient Grad(params (float t, Color c)[] keys)
        {
            var g = new Gradient();
            // Gradient supports max 8 keys
            int n = Mathf.Min(8, keys.Length);
            var ck = new GradientColorKey[n];
            for (int i = 0; i < n; i++)
            {
                int src = keys.Length <= 8 ? i : Mathf.RoundToInt(i * (keys.Length - 1) / (float)(n - 1));
                ck[i] = new GradientColorKey(keys[src].c, keys[src].t);
            }
            g.SetKeys(ck, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            return g;
        }

        public void SetTime(int day, float dayFraction)
        {
            if (ForcePhase >= 0) { Phase = ForcePhase; return; }
            if (!Enabled) { Phase = 0.42f; return; }
            float t = (day + dayFraction) / DaysPerCycle + 0.35f; // start the game in the morning
            Phase = t - Mathf.Floor(t);
        }

        public void Apply(Camera cam, IReadOnlyList<Vector3> lamps, VehicleViews vv)
        {
            // Sun elevation: sin wave, noon at 0.5
            float elev = Mathf.Sin((Phase - 0.25f) * Mathf.PI * 2f); // -1..1
            float day = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.12f, 0.22f, elev));
            Night = 1f - day;
            if (Sun != null)
            {
                float sunAngle = Mathf.Lerp(8f, 62f, Mathf.Clamp01(elev));
                float yaw = Phase * 360f + 60f;
                if (elev < 0f) { sunAngle = 48f; yaw = Phase * 360f + 240f; } // moon
                Sun.transform.rotation = Quaternion.Euler(sunAngle, yaw, 0);
                Color c = SunColor.Evaluate(Phase);
                Sun.color = c;
                Sun.intensity = Mathf.Lerp(0.32f, 1.45f, day);
                Sun.shadowStrength = Mathf.Lerp(0.45f, 0.85f, day);
            }
            Color sky = SkyColor.Evaluate(Phase);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(new Color(0.2f, 0.24f, 0.38f), new Color(0.48f, 0.54f, 0.64f), day);
            RenderSettings.ambientEquatorColor = Color.Lerp(new Color(0.16f, 0.18f, 0.28f), new Color(0.40f, 0.41f, 0.40f), day);
            RenderSettings.ambientGroundColor = Color.Lerp(new Color(0.08f, 0.08f, 0.12f), new Color(0.24f, 0.22f, 0.19f), day);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = sky;
            if (cam != null)
            {
                cam.backgroundColor = sky;
                float h = cam.transform.position.y;
                RenderSettings.fogStartDistance = 60f + h * 2.0f;
                RenderSettings.fogEndDistance = 160f + h * 4.5f;
            }
            Shader.SetGlobalFloat(NightId, Mathf.Clamp01(Night * 1.15f - 0.05f));
            Shader.SetGlobalColor(WinId, new Color(1.0f, 0.78f, 0.45f) * 1.6f);
            Shader.SetGlobalColor(LampId, new Color(1.0f, 0.85f, 0.6f) * 2.2f);
            UpdatePointLights(cam, lamps, vv);
        }

        void UpdatePointLights(Camera cam, IReadOnlyList<Vector3> lamps, VehicleViews vv)
        {
            int budget = Night > 0.25f ? PointLightBudget : 0;
            while (pool.Count < budget)
            {
                var go = new GameObject("NightLight");
                go.transform.SetParent(transform, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point; l.shadows = LightShadows.None; l.renderMode = LightRenderMode.ForcePixel;
                pool.Add(l);
            }
            cands.Clear();
            if (budget > 0 && cam != null)
            {
                Vector3 focus = cam.transform.position + cam.transform.forward * Mathf.Max(5f, cam.transform.position.y);
                float maxD = 18f + cam.transform.position.y * 0.6f;
                if (lamps != null)
                    foreach (var p in lamps)
                    {
                        float d = (p - focus).sqrMagnitude;
                        if (d < maxD * maxD) cands.Add((d, p + Vector3.up * 0.35f, new Color(1f, 0.82f, 0.55f) * 0.22f, 1.3f));
                    }
                if (vv != null)
                    foreach (var kv in vv.Infos)
                    {
                        Vector3 p = kv.Value.Pos + kv.Value.Fwd * 0.9f + Vector3.up * 0.45f; // well above the road: inverse-square falloff explodes near the surface
                        float d = (p - focus).sqrMagnitude * 0.6f; // prefer vehicles slightly
                        if (d < maxD * maxD) cands.Add((d, p, new Color(1f, 0.9f, 0.7f) * 0.16f, 1.0f));
                    }
                cands.Sort((a, b) => a.d.CompareTo(b.d));
            }
            float fade = Mathf.InverseLerp(0.25f, 0.6f, Night);
            for (int i = 0; i < pool.Count; i++)
            {
                var l = pool[i];
                if (i < budget && i < cands.Count)
                {
                    l.enabled = true;
                    l.transform.position = cands[i].p;
                    l.color = cands[i].c;
                    l.range = cands[i].range;
                    l.intensity = 1.6f * fade;
                }
                else l.enabled = false;
            }
        }
    }
}
