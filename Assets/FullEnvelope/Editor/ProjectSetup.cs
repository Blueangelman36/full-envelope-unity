using System;
using System.IO;
using System.Linq;
using FullEnvelope.Game;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace FullEnvelope.EditorTools
{
    /// <summary>
    /// Makes every asset the project needs that isn't code, a shader or a model: the render pipeline's settings,
    /// materials, the block of cloud noise, the scene and the player settings. Safe to run again: it changes
    /// what is there. Menu: Full Envelope, Set up the project.
    /// </summary>
    public static class ProjectSetup
    {
        private const string Root = "Assets/FullEnvelope", Made = Root + "/Made", ScenePath = Root + "/Flight.unity";
        /// <summary>Never change it: a phone would take the next version for another app.</summary>
        private const string AppId = "io.github.blueangelman36.fullenvelope.unity";
        /// <summary>Raise by one for every release: the version's last figure, Android's version code and the release's tag.</summary>
        public const int Number = 2;

        [MenuItem("Full Envelope/Set up the project")]
        public static void Run()
        {
            Directory.CreateDirectory(Made);
            Directory.CreateDirectory(Root + "/Resources");
            AssetDatabase.Refresh();
            var kit = Keep(Root + "/Resources/RenderKit.asset", ScriptableObject.CreateInstance<RenderKit>);
            kit.airTables = Find("Hidden/FullEnvelope/AirTables");
            kit.clouds = Find("Hidden/FullEnvelope/Clouds");
            kit.terrain = Paint("Terrain", "FullEnvelope/Terrain");
            kit.sky = Paint("Sky", "FullEnvelope/Sky");
            kit.solid = Paint("Solid", "FullEnvelope/Solid");
            kit.glass = Paint("Glass", "FullEnvelope/Solid", m =>
            {
                m.SetFloat("_Src", (float)BlendMode.SrcAlpha); m.SetFloat("_Dst", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZW", 0); m.SetFloat("_Glass", 1);
                m.renderQueue = (int)RenderQueue.Transparent + 5;
                m.SetShaderPassEnabled("ShadowCaster", false);
                m.SetShaderPassEnabled("DepthOnly", false);
            });
            kit.tree = Paint("Tree", "FullEnvelope/Tree");
            kit.tarmac = Paint("Tarmac", "FullEnvelope/Tarmac");
            kit.flame = Paint("Flame", "FullEnvelope/Flame");
            kit.ribbonLit = Paint("Trails", "FullEnvelope/Ribbon", m => m.SetFloat("_Lit", 1));
            kit.ribbonLight = Paint("Tracers", "FullEnvelope/Ribbon", m => { m.SetFloat("_Lit", 0); m.SetFloat("_Bright", 9); });
            kit.cloudNoise = CloudNoise.Asset(Made + "/CloudNoise.asset");
            kit.look = Look();
            kit.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            kit.panel = Panel();
            EditorUtility.SetDirty(kit);
            Pipeline(kit);
            Scene();
            Player();
            AssetDatabase.SaveAssets();
            foreach (var path in Directory.GetFiles(Root + "/Shaders", "*.shader")) Report(AssetDatabase.LoadAssetAtPath<Shader>(path.Replace('\\', '/')));
            Debug.Log("SETUP done");
        }

        private static void Report(Shader s)
        {
            foreach (var m in ShaderUtil.GetShaderMessages(s)) Debug.Log($"SHADER {m.severity} {s.name} {Path.GetFileName(m.file)}:{m.line} {m.message} [{m.platform}]");
        }

        private static Shader Find(string name) => Shader.Find(name) ?? throw new Exception("No shader " + name);

        private static T Keep<T>(string path, Func<T> make) where T : UnityEngine.Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a != null) return a;
            a = make();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }

        private static Material Paint(string name, string shader, Action<Material> also = null)
        {
            var m = Keep($"{Made}/{name}.mat", () => new Material(Find(shader)));
            m.shader = Find(shader);
            also?.Invoke(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The HUD is drawn in pixels, over everything.</summary>
        private static PanelSettings Panel()
        {
            string theme = Made + "/Theme.tss";
            if (!File.Exists(theme)) { File.WriteAllText(theme, "@import url(\"unity-theme://default\");\n"); AssetDatabase.ImportAsset(theme); }
            var p = Keep(Made + "/Panel.asset", ScriptableObject.CreateInstance<PanelSettings>);
            p.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(theme);
            p.scaleMode = PanelScaleMode.ConstantPixelSize;
            p.scale = 1f;
            EditorUtility.SetDirty(p);
            return p;
        }

        private static VolumeProfile Look()
        {
            string path = Made + "/Look.asset";
            var p = Keep(path, ScriptableObject.CreateInstance<VolumeProfile>);
            T Part<T>() where T : VolumeComponent
            {
                if (p.TryGet(out T c)) return c;
                c = p.Add<T>();
                c.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(c, p);
                return c;
            }
            var tone = Part<Tonemapping>();
            tone.mode.Override(TonemappingMode.Neutral);
            var bloom = Part<Bloom>();
            bloom.threshold.Override(1.4f);
            bloom.intensity.Override(0.22f);
            bloom.scatter.Override(0.62f);
            bloom.highQualityFiltering.Override(false);
            var grade = Part<ColorAdjustments>();
            grade.postExposure.Override(0f);
            grade.contrast.Override(9f);
            grade.saturation.Override(4f);
            var edge = Part<Vignette>();
            edge.intensity.Override(0.14f);
            edge.smoothness.Override(0.5f);
            foreach (var c in p.components) EditorUtility.SetDirty(c);
            EditorUtility.SetDirty(p);
            return p;
        }

        private static void Set(SerializedObject o, string name, object v)
        {
            var p = o.FindProperty(name);
            if (p == null) { Debug.LogWarning("SETUP no setting called " + name + " in " + o.targetObject.name); return; }
            switch (v)
            {
                case bool b: p.boolValue = b; break;
                case int i: p.intValue = i; break;
                case float f: p.floatValue = f; break;
                case UnityEngine.Object u: p.objectReferenceValue = u; break;
            }
        }

        private static void Pipeline(RenderKit kit)
        {
            string dataPath = Made + "/Renderer.asset", urpPath = Made + "/Pipeline.asset";
            var data = Keep(dataPath, ScriptableObject.CreateInstance<UniversalRendererData>);
            data.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            data.renderingMode = RenderingMode.Forward;
            data.depthPrimingMode = DepthPrimingMode.Disabled;
            data.shadowTransparentReceive = false;
            var clouds = data.rendererFeatures.OfType<CloudsFeature>().FirstOrDefault();
            if (clouds == null)
            {
                clouds = ScriptableObject.CreateInstance<CloudsFeature>();
                clouds.name = "Clouds";
                AssetDatabase.AddObjectToAsset(clouds, data);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clouds, out _, out long id);
                var o = new SerializedObject(data);
                var list = o.FindProperty("m_RendererFeatures");
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = clouds;
                var ids = o.FindProperty("m_RendererFeatureMap");
                ids.arraySize++;
                ids.GetArrayElementAtIndex(ids.arraySize - 1).longValue = id;
                o.ApplyModifiedPropertiesWithoutUndo();
            }
            clouds.Use(kit.clouds);
            EditorUtility.SetDirty(clouds);
            EditorUtility.SetDirty(data);

            var urp = Keep(urpPath, () => UniversalRenderPipelineAsset.Create(data));
            var s = new SerializedObject(urp);
            Set(s, "m_RequireDepthTexture", true);
            Set(s, "m_RequireOpaqueTexture", false);
            Set(s, "m_SupportsHDR", true);
            Set(s, "m_MSAA", 4);
            Set(s, "m_MainLightRenderingMode", 1);
            Set(s, "m_MainLightShadowsSupported", true);
            Set(s, "m_MainLightShadowmapResolution", 2048);
            Set(s, "m_AdditionalLightsRenderingMode", 0);
            Set(s, "m_AdditionalLightShadowsSupported", false);
            Set(s, "m_ShadowDistance", 700f);
            Set(s, "m_ShadowCascadeCount", 4);
            Set(s, "m_SoftShadowsSupported", true);
            Set(s, "m_SoftShadowQuality", 2);
            Set(s, "m_UseSRPBatcher", true);
            Set(s, "m_ColorGradingMode", 1);
            s.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urp);
            GraphicsSettings.defaultRenderPipeline = urp;
            // One quality level: the app has its own setting.
            var quality = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            var levels = quality.FindProperty("m_QualitySettings");
            for (int i = 0; i < levels.arraySize; i++)
            {
                var l = levels.GetArrayElementAtIndex(i).FindPropertyRelative("customRenderPipeline");
                if (l != null) l.objectReferenceValue = urp;
            }
            quality.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Scene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Full Envelope").AddComponent<App>();
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        private static void Player()
        {
            PlayerSettings.companyName = "Blueangelman36";
            PlayerSettings.productName = "Full Envelope";
            PlayerSettings.bundleVersion = "0.1." + Number;
            PlayerSettings.Android.bundleVersionCode = Number;
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/FullEnvelope/Icon.png") }, IconKind.Any);
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.runInBackground = false;
            PlayerSettings.gcIncremental = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            var android = NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(android, AppId);
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.renderOutsideSafeArea = true;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
            var o = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            Set(o, "activeInputHandler", 1);
            o.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
