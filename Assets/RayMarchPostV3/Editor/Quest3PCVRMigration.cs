using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.WasapiAudio.Scripts.Unity;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.Meta;
using Unity.XR.CoreUtils.Editor;

[InitializeOnLoad]
public static class Quest3PCVRMigration
{
    private const string RootPath = "Assets/Quest3PCVR";
    private const string PipelinePath = RootPath + "/Quest3PCVRPipeline.asset";
    private const string RendererPath = RootPath + "/Quest3PCVRRenderer.asset";
    private const string RaymarchMaterialPath = RootPath + "/RaymarchQuestURP.mat";
    private const string ControllerMaterialPath = RootPath + "/ControllerVisual.mat";
    private const string SkyboxMaterialPath = RootPath + "/QuestSkybox.mat";
    private const string ScenePath = RootPath + "/Quest3PCVR.unity";
    private const string InputPath = "Assets/RayMarchPostV3/Input/QuestFlight.inputactions";

    static Quest3PCVRMigration()
    {
        EditorApplication.delayCall += AutoConfigureOnce;
    }

    [MenuItem("Tools/Quest 3/Rebuild PC VR Baseline")]
    public static void Rebuild()
    {
        Configure(true);
    }

    [MenuItem("Tools/Quest 3/Configure PC VR Settings")]
    public static void ConfigureSettingsOnly()
    {
        Configure(false);
    }

    [MenuItem("Tools/Quest 3/Validate PC VR Baseline")]
    public static void ValidatePCVR()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        MethodInfo getIssues = typeof(BuildValidator).GetMethod(
            "GetCurrentValidationIssues",
            BindingFlags.Static | BindingFlags.NonPublic);
        if (getIssues == null)
        {
            throw new MissingMethodException("XR BuildValidator.GetCurrentValidationIssues was not found.");
        }

        HashSet<BuildValidationRule> failures = new HashSet<BuildValidationRule>();
        getIssues.Invoke(null, new object[] { failures, BuildTargetGroup.Standalone });

        foreach (BuildValidationRule warning in failures.Where(rule => !rule.Error))
        {
            Debug.LogWarning("XR validation warning: " + warning.GetDisplayString());
        }

        string[] errors = failures
            .Where(rule => rule.Error)
            .Select(rule => rule.GetDisplayString())
            .ToArray();
        if (errors.Length > 0)
        {
            throw new InvalidOperationException("XR Project Validation failed:\n" + string.Join("\n", errors));
        }

        Debug.Log($"XR Project Validation passed with {failures.Count} warning(s) and no errors.");
    }

    private static void AutoConfigureOnce()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
        {
            return;
        }

        try
        {
            Configure(true);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Debug.LogWarning("Quest 3 PC-VR auto-configuration did not finish. Run Tools > Quest 3 > Rebuild PC VR Baseline after package import completes.");
        }
    }

    private static void Configure(bool rebuildScene)
    {
        EnsureFolder(RootPath);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        Material raymarchMaterial = CreateOrUpdateRaymarchMaterial();
        UniversalRendererData renderer = CreateOrUpdateRenderer(raymarchMaterial);
        UniversalRenderPipelineAsset pipeline = CreateOrUpdatePipeline(renderer);

        ConfigureRenderPipeline(pipeline);
        ConfigureWindowsPlayer();
        ConfigureOpenXR();

        if (rebuildScene)
        {
            CreateScene(raymarchMaterial);
            ConfigureBuildScenes();
        }

        AssetDatabase.SaveAssets();
        Debug.Log("Quest 3 PC-VR baseline configured: URP Forward, D3D11, OpenXR SPI, 90 Hz target, and minimal raymarch scene.");
    }

    private static Material CreateOrUpdateRaymarchMaterial()
    {
        Shader shader = Shader.Find("Raymarch/Quest URP Mandelbox");
        if (shader == null)
        {
            throw new InvalidOperationException("Raymarch/Quest URP Mandelbox shader was not imported.");
        }

        Material material = AssetDatabase.LoadAssetAtPath<Material>(RaymarchMaterialPath);
        if (material == null)
        {
            material = new Material(shader) { name = "Raymarch Quest URP" };
            AssetDatabase.CreateAsset(material, RaymarchMaterialPath);
        }
        else
        {
            material.shader = shader;
        }

        material.DisableKeyword("_RAYMARCH_AO");
        material.DisableKeyword("_RAYMARCH_SHADOWS");
        material.DisableKeyword("_RAYMARCH_REFLECTIONS");
        material.DisableKeyword("_RAYMARCH_SCENE_DEPTH");
        EditorUtility.SetDirty(material);
        return material;
    }

    private static UniversalRendererData CreateOrUpdateRenderer(Material raymarchMaterial)
    {
        UniversalRendererData renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
        if (renderer == null)
        {
            renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            renderer.name = "Quest 3 PC-VR Forward Renderer";
            AssetDatabase.CreateAsset(renderer, RendererPath);
        }

        renderer.renderingMode = RenderingMode.Forward;

        FullScreenPassRendererFeature feature = renderer.rendererFeatures
            .OfType<FullScreenPassRendererFeature>()
            .FirstOrDefault(existing => existing.name == "Raymarch Before Transparents");
        if (feature == null)
        {
            feature = ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
            feature.name = "Raymarch Before Transparents";
            renderer.rendererFeatures.Add(feature);
            AssetDatabase.AddObjectToAsset(feature, renderer);
        }

        feature.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingTransparents;
        feature.fetchColorBuffer = false;
        feature.requirements = ScriptableRenderPassInput.None;
        feature.passMaterial = raymarchMaterial;
        feature.passIndex = 0;
        feature.bindDepthStencilAttachment = false;
        feature.SetActive(true);
        feature.Create();

        renderer.SetDirty();
        EditorUtility.SetDirty(feature);
        EditorUtility.SetDirty(renderer);
        return renderer;
    }

    private static UniversalRenderPipelineAsset CreateOrUpdatePipeline(UniversalRendererData renderer)
    {
        UniversalRenderPipelineAsset pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
        if (pipeline == null)
        {
            pipeline = UniversalRenderPipelineAsset.Create(renderer);
            pipeline.name = "Quest 3 PC-VR Pipeline";
            AssetDatabase.CreateAsset(pipeline, PipelinePath);
        }

        pipeline.supportsHDR = false;
        pipeline.msaaSampleCount = 2;
        pipeline.renderScale = 1.0f;
        pipeline.supportsCameraDepthTexture = false;
        pipeline.supportsCameraOpaqueTexture = false;
        pipeline.shadowDistance = 0.0f;
        pipeline.mainLightShadowmapResolution = 256;
        pipeline.additionalLightsShadowmapResolution = 256;

        SerializedObject serializedPipeline = new SerializedObject(pipeline);
        serializedPipeline.FindProperty("m_MainLightShadowsSupported").boolValue = false;
        serializedPipeline.FindProperty("m_AdditionalLightShadowsSupported").boolValue = false;
        serializedPipeline.FindProperty("m_AdditionalLightsRenderingMode").intValue = (int)LightRenderingMode.Disabled;
        serializedPipeline.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(pipeline);
        return pipeline;
    }

    private static void ConfigureRenderPipeline(UniversalRenderPipelineAsset pipeline)
    {
        GraphicsSettings.defaultRenderPipeline = pipeline;

        int activeQuality = QualitySettings.GetQualityLevel();
        for (int quality = 0; quality < QualitySettings.names.Length; quality++)
        {
            QualitySettings.SetQualityLevel(quality, false);
            QualitySettings.renderPipeline = pipeline;
        }
        QualitySettings.SetQualityLevel(activeQuality, false);
    }

    private static void ConfigureWindowsPlayer()
    {
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(
            BuildTarget.StandaloneWindows64,
            new[] { GraphicsDeviceType.Direct3D11 });
        PlayerSettings.runInBackground = true;
    }

    private static void ConfigureOpenXR()
    {
        const BuildTargetGroup target = BuildTargetGroup.Standalone;
        XRGeneralSettingsPerBuildTarget perTarget = FindOrCreateXRSettings();
        if (!perTarget.HasManagerSettingsForBuildTarget(target))
        {
            perTarget.CreateDefaultManagerSettingsForBuildTarget(target);
        }

        XRGeneralSettings general = perTarget.SettingsForBuildTarget(target);
        general.InitManagerOnStart = true;

        const string loaderType = "UnityEngine.XR.OpenXR.OpenXRLoader";
        if (!XRPackageMetadataStore.IsLoaderAssigned(loaderType, target))
        {
            XRPackageMetadataStore.AssignLoader(general.Manager, loaderType, target);
        }

        OpenXRSettings settings = OpenXRSettings.GetSettingsForBuildTargetGroup(target);
        if (settings == null)
        {
            Debug.LogWarning("OpenXR settings are still being created. Run Configure PC VR Settings once package import completes.");
            return;
        }

        settings.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
        settings.depthSubmissionMode = OpenXRSettings.DepthSubmissionMode.None;
        EnableFeature<OculusTouchControllerProfile>(settings);
        EnableFeature<MetaQuestTouchPlusControllerProfile>(settings);
        EnableFeature<DisplayUtilitiesFeature>(settings);
        EditorUtility.SetDirty(settings);
    }

    private static XRGeneralSettingsPerBuildTarget FindOrCreateXRSettings()
    {
        string[] guids = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget");
        XRGeneralSettingsPerBuildTarget settings = guids.Length > 0
            ? AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(AssetDatabase.GUIDToAssetPath(guids[0]))
            : null;

        if (settings == null)
        {
            EnsureFolder("Assets/XR");
            settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(settings, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
        }

        EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, settings, true);
        return settings;
    }

    private static void EnableFeature<T>(OpenXRSettings settings) where T : UnityEngine.XR.OpenXR.Features.OpenXRFeature
    {
        T feature = settings.GetFeature<T>();
        if (feature != null)
        {
            feature.enabled = true;
            EditorUtility.SetDirty(feature);
        }
    }

    private static void CreateScene(Material raymarchMaterial)
    {
        InputActionAsset input = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputPath);
        if (input == null)
        {
            throw new InvalidOperationException("QuestFlight.inputactions was not imported.");
        }

        Scene previousActiveScene = SceneManager.GetActiveScene();
        bool replaceCurrentScene = previousActiveScene.path == ScenePath
            || (string.IsNullOrEmpty(previousActiveScene.path)
                && !previousActiveScene.isDirty
                && previousActiveScene.rootCount == 0);
        NewSceneMode mode = replaceCurrentScene ? NewSceneMode.Single : NewSceneMode.Additive;
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, mode);
        SceneManager.SetActiveScene(scene);

        GameObject environment = new GameObject("PC-VR Environment");
        environment.AddComponent<VRPerformanceSettings>();

        GameObject raymarchObject = new GameObject("Mandelbox Raymarch");
        RaymarchController raymarch = raymarchObject.AddComponent<RaymarchController>();
        SetObjectReference(raymarch, "raymarchMaterial", raymarchMaterial);
        FractalAudioDriver audioDriver = raymarchObject.AddComponent<FractalAudioDriver>();
        SetObjectReference(audioDriver, "raymarch", raymarch);

        GameObject audio = new GameObject("Wasapi Loopback");
        audio.AddComponent<WasapiAudioSource>();
        audio.AddComponent<AudioSpectrum>();

        GameObject ship = new GameObject("ShipRoot");
        Rigidbody body = ship.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.mass = 2.0f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        SphereCollider shipCollider = ship.AddComponent<SphereCollider>();
        shipCollider.radius = 0.65f;

        VRSpaceshipController flight = ship.AddComponent<VRSpaceshipController>();
        RayMarchCollider sdfCollider = ship.AddComponent<RayMarchCollider>();
        SetObjectReference(sdfCollider, "raymarch", raymarch);

        GameObject originObject = Child(ship, "XR Origin");
        XROrigin origin = originObject.AddComponent<XROrigin>();
        origin.Origin = originObject;
        origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
        origin.CameraYOffset = 0.0f;

        GameObject cameraOffset = Child(originObject, "Camera Offset");
        origin.CameraFloorOffsetObject = cameraOffset;

        GameObject cameraObject = Child(cameraOffset, "Main Camera");
        cameraObject.tag = "MainCamera";
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 100.0f;
        camera.clearFlags = CameraClearFlags.Skybox;
        camera.backgroundColor = new Color(0.002f, 0.006f, 0.015f, 1.0f);
        camera.allowHDR = false;
        camera.allowMSAA = true;
        cameraObject.AddComponent<AudioListener>();
        ConfigureTrackedPose(cameraObject, input, "Head Position", "Head Rotation");
        origin.Camera = camera;

        UniversalAdditionalCameraData cameraData = camera.GetUniversalAdditionalCameraData();
        cameraData.renderPostProcessing = false;
        cameraData.requiresDepthTexture = false;
        cameraData.requiresColorTexture = false;

        Material controllerMaterial = CreateControllerMaterial();
        CreateController(cameraOffset, "Left Controller", input, "Left Position", "Left Rotation", controllerMaterial);
        CreateController(cameraOffset, "Right Controller", input, "Right Position", "Right Rotation", controllerMaterial);
        RenderSettings.skybox = CreateSkyboxMaterial();
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.015f, 0.025f, 0.045f, 1.0f);

        // Asset creation above can reload scripted importers, so bind input last.
        input = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputPath);
        SetObjectReference(flight, "actions", input);
        EditorSceneManager.SaveScene(scene, ScenePath);
        if (mode == NewSceneMode.Additive)
        {
            EditorSceneManager.CloseScene(scene, true);
            if (previousActiveScene.IsValid())
            {
                SceneManager.SetActiveScene(previousActiveScene);
            }
        }
    }

    private static void ConfigureTrackedPose(GameObject target, InputActionAsset input, string positionName, string rotationName)
    {
        InputActionMap tracking = input.FindActionMap("XR Tracking", true);
        TrackedPoseDriver driver = target.AddComponent<TrackedPoseDriver>();
        driver.positionInput = new InputActionProperty(tracking.FindAction(positionName, true));
        driver.rotationInput = new InputActionProperty(tracking.FindAction(rotationName, true));
        driver.ignoreTrackingState = true;
        driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
    }

    private static void CreateController(
        GameObject parent,
        string name,
        InputActionAsset input,
        string positionName,
        string rotationName,
        Material material)
    {
        GameObject controller = Child(parent, name);
        ConfigureTrackedPose(controller, input, positionName, rotationName);

        GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
        visual.name = "Visual";
        visual.transform.SetParent(controller.transform, false);
        visual.transform.localPosition = new Vector3(0.0f, 0.0f, 0.045f);
        visual.transform.localScale = new Vector3(0.045f, 0.035f, 0.11f);
        UnityEngine.Object.DestroyImmediate(visual.GetComponent<BoxCollider>());
        visual.GetComponent<MeshRenderer>().sharedMaterial = material;
    }

    private static Material CreateControllerMaterial()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(ControllerMaterialPath);
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (material == null)
        {
            material = new Material(shader) { name = "Controller Visual" };
            AssetDatabase.CreateAsset(material, ControllerMaterialPath);
        }
        material.shader = shader;
        material.SetColor("_BaseColor", new Color(0.04f, 0.8f, 1.0f, 1.0f));
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Material CreateSkyboxMaterial()
    {
        Material skybox = AssetDatabase.LoadAssetAtPath<Material>(SkyboxMaterialPath);
        Shader shader = Shader.Find("Skybox/Procedural");
        if (skybox == null)
        {
            skybox = new Material(shader) { name = "Quest PC-VR Skybox" };
            AssetDatabase.CreateAsset(skybox, SkyboxMaterialPath);
        }
        skybox.shader = shader;
        skybox.SetFloat("_SunDisk", 0.0f);
        skybox.SetFloat("_AtmosphereThickness", 0.25f);
        skybox.SetColor("_SkyTint", new Color(0.015f, 0.04f, 0.09f, 1.0f));
        skybox.SetColor("_GroundColor", new Color(0.002f, 0.004f, 0.012f, 1.0f));
        skybox.SetFloat("_Exposure", 0.25f);
        EditorUtility.SetDirty(skybox);
        return skybox;
    }

    private static void ConfigureBuildScenes()
    {
        EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
        EditorBuildSettingsScene[] scenes = new EditorBuildSettingsScene[existing.Length + 1];
        scenes[0] = new EditorBuildSettingsScene(ScenePath, true);

        int index = 1;
        foreach (EditorBuildSettingsScene oldScene in existing)
        {
            if (oldScene.path == ScenePath)
            {
                continue;
            }
            scenes[index++] = new EditorBuildSettingsScene(oldScene.path, false);
        }

        EditorBuildSettings.scenes = scenes.Take(index).ToArray();
    }

    private static GameObject Child(GameObject parent, string name)
    {
        GameObject child = new GameObject(name);
        child.transform.SetParent(parent.transform, false);
        return child;
    }

    private static void SetObjectReference(UnityEngine.Object target, string propertyName, UnityEngine.Object value)
    {
        SerializedObject serialized = new SerializedObject(target);
        SerializedProperty property = serialized.FindProperty(propertyName);
        if (property == null)
        {
            throw new InvalidOperationException($"Serialized property {propertyName} was not found on {target.GetType().Name}.");
        }
        property.objectReferenceValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(target);
    }

    private static void EnsureFolder(string path)
    {
        string[] parts = path.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }
}
