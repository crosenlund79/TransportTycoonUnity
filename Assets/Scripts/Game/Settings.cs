using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TT.Game
{
    /// <summary>Player settings persisted in PlayerPrefs and applied at runtime.</summary>
    public static class GameSettings
    {
        public static int Quality = 2;          // 0 Low, 1 Medium, 2 High
        public static bool Fullscreen = true;
        public static int Width, Height;
        public static float MasterVolume = 0.8f, EffectsVolume = 0.8f, AmbienceVolume = 0.6f;
        public static bool DayNightCycle = true;
        public static bool EdgeScroll;
        public static bool ShowOverlay;
        public static readonly string[] QualityNames = { "Low", "Medium", "High" };

        static UniversalRenderPipelineAsset runtimeAsset, originalAsset;
        static bool ssaoOriginal = true;
        public static float ShadowMin = 30, ShadowMax = 120;

        public static void Load()
        {
            Quality = PlayerPrefs.GetInt("tt.quality", 2);
            Fullscreen = PlayerPrefs.GetInt("tt.fullscreen", Screen.fullScreen ? 1 : 0) == 1;
            Width = PlayerPrefs.GetInt("tt.w", Screen.currentResolution.width);
            Height = PlayerPrefs.GetInt("tt.h", Screen.currentResolution.height);
            MasterVolume = PlayerPrefs.GetFloat("tt.master", 0.8f);
            EffectsVolume = PlayerPrefs.GetFloat("tt.fx", 0.8f);
            AmbienceVolume = PlayerPrefs.GetFloat("tt.amb", 0.6f);
            DayNightCycle = PlayerPrefs.GetInt("tt.daynight", 1) == 1;
            EdgeScroll = PlayerPrefs.GetInt("tt.edge", 0) == 1;
        }
        public static void Save()
        {
            PlayerPrefs.SetInt("tt.quality", Quality);
            PlayerPrefs.SetInt("tt.fullscreen", Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt("tt.w", Width); PlayerPrefs.SetInt("tt.h", Height);
            PlayerPrefs.SetFloat("tt.master", MasterVolume);
            PlayerPrefs.SetFloat("tt.fx", EffectsVolume);
            PlayerPrefs.SetFloat("tt.amb", AmbienceVolume);
            PlayerPrefs.SetInt("tt.daynight", DayNightCycle ? 1 : 0);
            PlayerPrefs.SetInt("tt.edge", EdgeScroll ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void ApplyDisplay()
        {
            if (Application.isEditor) return;
            foreach (var a in System.Environment.GetCommandLineArgs()) if (a == "-screen-width" || a == "-screen-fullscreen") return; // explicit command line wins
            if (Width > 0 && Height > 0) Screen.SetResolution(Width, Height, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
            else Screen.fullScreenMode = Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        }

        /// <summary>Applies the graphics preset to a runtime copy of the active URP asset.</summary>
        public static void ApplyQuality(Camera cam)
        {
            if (runtimeAsset == null)
            {
                originalAsset = QualitySettings.renderPipeline as UniversalRenderPipelineAsset ?? GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
                if (originalAsset != null)
                {
                    runtimeAsset = Object.Instantiate(originalAsset);
                    runtimeAsset.name = originalAsset.name + " (runtime)";
                    QualitySettings.renderPipeline = runtimeAsset;
                    ssaoOriginal = SetSsao(true, query: true);
                }
            }
            var a = runtimeAsset;
            var camData = cam != null ? cam.GetComponent<UniversalAdditionalCameraData>() : null;
            switch (Quality)
            {
                case 0:
                    if (a) { a.shadowDistance = 30; a.mainLightShadowmapResolution = 1024; a.msaaSampleCount = 1; a.renderScale = 1f; a.shadowCascadeCount = 1; }
                    if (camData) { camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing; }
                    SetSsao(false); ShadowMin = 25; ShadowMax = 45;
                    Models.TreeScale = 1f; TreeDensity = 0.55f; PointLights = 0; Smoke = 0.4f;
                    break;
                case 1:
                    if (a) { a.shadowDistance = 60; a.mainLightShadowmapResolution = 2048; a.msaaSampleCount = 1; a.renderScale = 1f; a.shadowCascadeCount = 2; }
                    if (camData) { camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; camData.antialiasingQuality = AntialiasingQuality.Low; }
                    SetSsao(false); ShadowMin = 30; ShadowMax = 80;
                    TreeDensity = 0.8f; PointLights = 12; Smoke = 0.7f;
                    break;
                default:
                    if (a) { a.shadowDistance = 90; a.mainLightShadowmapResolution = 4096; a.msaaSampleCount = 1; a.renderScale = 1f; a.shadowCascadeCount = 2; }
                    if (camData) { camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; camData.antialiasingQuality = AntialiasingQuality.High; }
                    SetSsao(true); ShadowMin = 35; ShadowMax = 140;
                    TreeDensity = 1f; PointLights = 24; Smoke = 1f;
                    break;
            }
        }
        public static float TreeDensity = 1f;
        public static int PointLights = 24;
        public static float Smoke = 1f;

        /// <summary>Scale shadow distance with camera height so close-ups stay crisp and overviews keep shadows.</summary>
        public static void UpdateShadowDistance(float camDistance)
        {
            if (runtimeAsset == null) return;
            runtimeAsset.shadowDistance = Mathf.Clamp(camDistance * 2.6f, ShadowMin, ShadowMax);
        }

        static bool SetSsao(bool on, bool query = false)
        {
            // Renderer features live on the renderer data asset; toggled for the session and restored on quit.
            var a = originalAsset;
            if (a == null) return false;
            bool was = false;
            try
            {
                var list = a.rendererDataList;
                for (int i = 0; i < list.Length; i++)
                {
                    var rd = list[i];
                    if (rd == null) continue;
                    foreach (var f in rd.rendererFeatures)
                        if (f != null && f.GetType().Name.Contains("ScreenSpaceAmbientOcclusion"))
                        {
                            was = f.isActive;
                            if (!query) f.SetActive(on);
                        }
                }
            }
            catch { }
            return was;
        }

        public static void Restore()
        {
            if (originalAsset != null) { SetSsao(ssaoOriginal); QualitySettings.renderPipeline = originalAsset; }
            runtimeAsset = null;
        }
    }
}
