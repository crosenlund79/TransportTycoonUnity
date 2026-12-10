#if UNITY_EDITOR
using System.IO;
using TT.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

/// <summary>Creates the generated project assets (materials, post-processing, main scene). Idempotent.</summary>
public static class ProjectSetup
{
    const string MatDir = "Assets/Resources/Materials";
    const string ScenePath = "Assets/Scenes/Main.unity";
    const string ProfilePath = "Assets/Settings/MainVolumeProfile.asset";

    [MenuItem("Transport Tycoon/Rebuild Generated Assets")]
    public static string Run()
    {
        Directory.CreateDirectory(MatDir);
        Mat("World", "TT/Lit", m => { m.enableInstancing = true; });
        Mat("Terrain", "TT/Lit", m => { m.SetFloat("_Grid", 0f); m.SetColor("_GridColor", new Color(0.1f, 0.12f, 0.08f, 0.35f)); });
        Mat("Water", "TT/Water", null);
        Mat("Overlay", "TT/Overlay", m => { m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZTest", (float)CompareFunction.LessEqual); m.enableInstancing = true; });
        Mat("OverlayTop", "TT/Overlay", m => { m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZTest", (float)CompareFunction.Always); m.renderQueue = 3100; m.enableInstancing = true; });
        Mat("Beam", "TT/Overlay", m => { m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.One); m.SetFloat("_ZTest", (float)CompareFunction.LessEqual); m.SetFloat("_NightScaled", 1f); m.enableInstancing = true; });
        Mat("Smoke", "Universal Render Pipeline/Particles/Unlit", m =>
        {
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.renderQueue = 3000;
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", SmokeTexture());
        });

        BuildUi();
        var profile = BuildProfile();
        BuildScene(profile);
        AssetDatabase.SaveAssets();
        return "ok";
    }

    static void BuildUi()
    {
        Directory.CreateDirectory("Assets/Resources/UI");
        const string tssPath = "Assets/Resources/UI/Theme.tss";
        if (!File.Exists(tssPath)) { File.WriteAllText(tssPath, "@import url(\"unity-theme://default\");\n"); AssetDatabase.ImportAsset(tssPath); }
        var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(tssPath);
        const string psPath = "Assets/Resources/UI/Panel.asset";
        var ps = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(psPath);
        if (ps == null) { ps = ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>(); AssetDatabase.CreateAsset(ps, psPath); }
        ps.themeStyleSheet = theme;
        ps.scaleMode = UnityEngine.UIElements.PanelScaleMode.ScaleWithScreenSize;
        ps.referenceResolution = new Vector2Int(1920, 1080);
        ps.screenMatchMode = UnityEngine.UIElements.PanelScreenMatchMode.MatchWidthOrHeight;
        ps.match = 0.5f;
        ps.sortingOrder = 10;
        EditorUtility.SetDirty(ps);
    }

    static void Mat(string name, string shader, System.Action<Material> cfg)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var sh = Shader.Find(shader);
        if (sh == null) throw new System.Exception("Shader not found: " + shader);
        if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        cfg?.Invoke(m);
        EditorUtility.SetDirty(m);
    }

    static Texture2D SmokeTexture()
    {
        string path = "Assets/Resources/Materials/SmokePuff.asset";
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (tex != null) return tex;
        int n = 64;
        tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "SmokePuff", wrapMode = TextureWrapMode.Clamp };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float noise = Mathf.PerlinNoise(x * 0.15f, y * 0.15f) * 0.35f + 0.65f;
                float a = Mathf.Clamp01(1 - r) ; a = a * a * (3 - 2 * a) * noise;
                px[y * n + x] = new Color(1, 1, 1, a);
            }
        tex.SetPixels(px); tex.Apply(true);
        AssetDatabase.CreateAsset(tex, path);
        return tex;
    }

    static VolumeProfile BuildProfile()
    {
        var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
        if (p == null) { p = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(p, ProfilePath); }
        T Get<T>() where T : VolumeComponent
        {
            if (!p.TryGet<T>(out var c)) { c = p.Add<T>(true); AssetDatabase.AddObjectToAsset(c, p); }
            c.active = true;
            return c;
        }
        var bloom = Get<Bloom>(); bloom.threshold.Override(0.95f); bloom.intensity.Override(0.55f); bloom.scatter.Override(0.6f);
        var tone = Get<Tonemapping>(); tone.mode.Override(TonemappingMode.Neutral);
        var ca = Get<ColorAdjustments>(); ca.saturation.Override(14f); ca.contrast.Override(10f); ca.postExposure.Override(0f);
        var vig = Get<Vignette>(); vig.intensity.Override(0.16f); vig.smoothness.Override(0.4f);
        EditorUtility.SetDirty(p);
        return p;
    }

    static void BuildScene(VolumeProfile profile)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.62f, 0.77f, 0.92f);
        cam.fieldOfView = 40f;
        camGo.AddComponent<AudioListener>();
        var cd = camGo.AddComponent<UniversalAdditionalCameraData>();
        cd.renderPostProcessing = true;
        cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        cd.antialiasingQuality = AntialiasingQuality.Medium;
        camGo.transform.position = new Vector3(40, 30, 40);
        camGo.transform.rotation = Quaternion.Euler(50, 45, 0);

        var sunGo = new GameObject("Sun");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.shadows = LightShadows.Soft;
        sun.intensity = 1.2f;
        sun.color = new Color(1f, 0.96f, 0.88f);
        sunGo.transform.rotation = Quaternion.Euler(50, 60, 0);

        var volGo = new GameObject("Global Volume");
        var vol = volGo.AddComponent<Volume>();
        vol.isGlobal = true; vol.sharedProfile = profile;

        var boot = new GameObject("Bootstrap").AddComponent<Bootstrap>();
        boot.Cam = cam; boot.Sun = sun;

        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
    }
}
#endif
