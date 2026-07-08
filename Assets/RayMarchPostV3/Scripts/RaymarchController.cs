using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[ExecuteAlways]
public sealed class RaymarchController : MonoBehaviour
{
    [Header("Material")]
    [SerializeField] private Material raymarchMaterial;

    [Header("Quality")]
    [SerializeField, Range(24, 160)] private int marchSteps = 80;
    [SerializeField, Range(2, 12)] private int fractalIterations = 6;
    [SerializeField, Range(0.5f, 1.2f)] private float renderScale = 1.0f;
    [SerializeField, Min(0.1f)] private float maxDistance = 30.0f;
    [SerializeField, Min(0.0001f)] private float hitEpsilon = 0.001f;
    [SerializeField, Min(0.0f)] private float adaptiveEpsilon = 0.00025f;

    [Header("Mandelbox")]
    [SerializeField] private Vector3 center = new Vector3(0.0f, 0.0f, 12.0f);
    [SerializeField, Min(0.01f)] private float uniformScale = 1.0f;
    [SerializeField, Min(0.1f)] private float mandelboxBounds = 4.0f;
    [SerializeField] private float scaleBox = -1.8f;
    [SerializeField, Min(0.01f)] private float foldingLimit = 1.0f;
    [SerializeField, Min(0.01f)] private float fixedRadius2 = 1.0f;
    [SerializeField, Min(0.001f)] private float minRadius2 = 0.25f;
    [SerializeField, Range(0.0f, 0.25f)] private float boxBreathe = 0.03f;
    [SerializeField] private float rotationDegrees;
    [SerializeField] private float rotationSpeed = 4.0f;

    [Header("Lighting And Palette")]
    [SerializeField] private Vector3 lightDirection = new Vector3(-0.45f, -0.7f, -0.55f);
    [SerializeField] private Color lightColor = new Color(0.85f, 0.95f, 1.0f, 1.0f);
    [SerializeField, Min(0.0f)] private float lightIntensity = 1.2f;
    [SerializeField] private Color paletteA = new Color(0.01f, 0.55f, 0.95f, 1.0f);
    [SerializeField] private Color paletteB = new Color(1.0f, 0.18f, 0.04f, 1.0f);
    [SerializeField, Min(0.0f)] private float glowIntensity = 0.35f;
    [SerializeField] private float exposure;
    [SerializeField, Range(-100.0f, 100.0f)] private float saturation = 12.0f;
    [SerializeField, Range(-180.0f, 180.0f)] private float hueShift;
    [SerializeField, Range(-1.0f, 1.0f)] private float paletteWarmth;

    [Header("Optional Effects (Off For VR Baseline)")]
    [SerializeField] private bool ambientOcclusion;
    [SerializeField] private bool shadows;
    [SerializeField] private bool reflections;
    [SerializeField] private bool sceneDepthComposition;

    private static readonly int MaxStepsId = Shader.PropertyToID("_MaxSteps");
    private static readonly int FractalIterationsId = Shader.PropertyToID("_FractalIterations");
    private static readonly int MaxDistanceId = Shader.PropertyToID("_MaxDistance");
    private static readonly int HitEpsilonId = Shader.PropertyToID("_HitEpsilon");
    private static readonly int AdaptiveEpsilonId = Shader.PropertyToID("_AdaptiveEpsilon");
    private static readonly int CenterId = Shader.PropertyToID("_FractalCenter");
    private static readonly int UniformScaleId = Shader.PropertyToID("_FractalScale");
    private static readonly int BoundsId = Shader.PropertyToID("_MandelboxBounds");
    private static readonly int ScaleBoxId = Shader.PropertyToID("_ScaleBox");
    private static readonly int FoldingLimitId = Shader.PropertyToID("_FoldingLimit");
    private static readonly int FixedRadius2Id = Shader.PropertyToID("_FixedRadius2");
    private static readonly int MinRadius2Id = Shader.PropertyToID("_MinRadius2");
    private static readonly int BoxBreatheId = Shader.PropertyToID("_BoxBreathe");
    private static readonly int RotationRadiansId = Shader.PropertyToID("_RotationRadians");
    private static readonly int FractalTimeId = Shader.PropertyToID("_FractalTime");
    private static readonly int LightDirectionId = Shader.PropertyToID("_LightDirection");
    private static readonly int LightColorId = Shader.PropertyToID("_LightColor");
    private static readonly int LightIntensityId = Shader.PropertyToID("_LightIntensity");
    private static readonly int PaletteAId = Shader.PropertyToID("_PaletteA");
    private static readonly int PaletteBId = Shader.PropertyToID("_PaletteB");
    private static readonly int GlowIntensityId = Shader.PropertyToID("_GlowIntensity");
    private static readonly int ExposureId = Shader.PropertyToID("_Exposure");
    private static readonly int SaturationId = Shader.PropertyToID("_Saturation");
    private static readonly int HueShiftId = Shader.PropertyToID("_HueShift");
    private static readonly int PaletteWarmthId = Shader.PropertyToID("_PaletteWarmth");

    private float lastAppliedRenderScale = -1.0f;

    public Material RaymarchMaterial => raymarchMaterial;
    public float HitEpsilon => hitEpsilon;
    public float ScaleBox { get => scaleBox; set => scaleBox = value; }
    public float MinRadius2 { get => minRadius2; set => minRadius2 = Mathf.Max(0.001f, value); }
    public float RotationDegrees { get => rotationDegrees; set => rotationDegrees = value; }
    public float LightIntensity { get => lightIntensity; set => lightIntensity = Mathf.Max(0.0f, value); }
    public float GlowIntensity { get => glowIntensity; set => glowIntensity = Mathf.Max(0.0f, value); }
    public float Exposure { get => exposure; set => exposure = value; }
    public float Saturation { get => saturation; set => saturation = Mathf.Clamp(value, -100.0f, 100.0f); }
    public float HueShift { get => hueShift; set => hueShift = Mathf.Repeat(value + 180.0f, 360.0f) - 180.0f; }
    public float PaletteWarmth { get => paletteWarmth; set => paletteWarmth = Mathf.Clamp(value, -1.0f, 1.0f); }

    private float FractalTime => Application.isPlaying ? Time.time : 0.0f;

    private void OnEnable()
    {
        ApplySettings();
    }

    private void Update()
    {
        ApplySettings();
    }

    private void OnValidate()
    {
        fractalIterations = Mathf.Clamp(fractalIterations, 2, 12);
        marchSteps = Mathf.Clamp(marchSteps, 24, 160);
        minRadius2 = Mathf.Max(0.001f, minRadius2);
        uniformScale = Mathf.Max(0.01f, uniformScale);
        ApplySettings();
    }

    public void SetQuality(float newRenderScale, int newMarchSteps, int newFractalIterations)
    {
        renderScale = Mathf.Clamp(newRenderScale, 0.5f, 1.2f);
        marchSteps = Mathf.Clamp(newMarchSteps, 24, 160);
        fractalIterations = Mathf.Clamp(newFractalIterations, 2, 12);
        ApplySettings();
    }

    public float EvaluateDistance(Vector3 worldPosition)
    {
        Vector3 p = (worldPosition - center) / uniformScale;
        p = RotateY(p, CurrentRotationRadians());

        float bound = (p.magnitude - mandelboxBounds) * uniformScale;
        if (bound > 0.0f)
        {
            return bound;
        }

        Vector3 offset = p;
        float derivative = 1.0f;
        float breathe = Mathf.Sin(FractalTime * 0.7f) * boxBreathe;

        for (int i = 0; i < fractalIterations; i++)
        {
            p = Clamp(p + Vector3.one * breathe, -foldingLimit, foldingLimit) * 2.0f - p;

            float radius2 = Vector3.Dot(p, p);
            if (radius2 < minRadius2)
            {
                float factor = fixedRadius2 / minRadius2;
                p *= factor;
                derivative *= factor;
            }
            else if (radius2 < fixedRadius2)
            {
                float factor = fixedRadius2 / Mathf.Max(radius2, 0.000001f);
                p *= factor;
                derivative *= factor;
            }

            p = scaleBox * p + offset;
            derivative = derivative * Mathf.Abs(scaleBox) + 1.0f;
        }

        return p.magnitude / Mathf.Abs(derivative) * uniformScale;
    }

    public Vector3 EstimateNormal(Vector3 worldPosition)
    {
        float e = Mathf.Max(hitEpsilon * 2.0f, 0.002f);
        Vector3 xyy = new Vector3(e, -e, -e);
        Vector3 yyx = new Vector3(-e, -e, e);
        Vector3 yxy = new Vector3(-e, e, -e);
        Vector3 xxx = new Vector3(e, e, e);
        Vector3 normal = xyy * EvaluateDistance(worldPosition + xyy)
            + yyx * EvaluateDistance(worldPosition + yyx)
            + yxy * EvaluateDistance(worldPosition + yxy)
            + xxx * EvaluateDistance(worldPosition + xxx);
        return normal.sqrMagnitude > 0.000001f ? normal.normalized : Vector3.up;
    }

    private void ApplySettings()
    {
        if (raymarchMaterial == null)
        {
            return;
        }

        raymarchMaterial.SetInt(MaxStepsId, marchSteps);
        raymarchMaterial.SetInt(FractalIterationsId, fractalIterations);
        raymarchMaterial.SetFloat(MaxDistanceId, maxDistance);
        raymarchMaterial.SetFloat(HitEpsilonId, hitEpsilon);
        raymarchMaterial.SetFloat(AdaptiveEpsilonId, adaptiveEpsilon);
        raymarchMaterial.SetVector(CenterId, center);
        raymarchMaterial.SetFloat(UniformScaleId, uniformScale);
        raymarchMaterial.SetFloat(BoundsId, mandelboxBounds);
        raymarchMaterial.SetFloat(ScaleBoxId, scaleBox);
        raymarchMaterial.SetFloat(FoldingLimitId, foldingLimit);
        raymarchMaterial.SetFloat(FixedRadius2Id, fixedRadius2);
        raymarchMaterial.SetFloat(MinRadius2Id, minRadius2);
        raymarchMaterial.SetFloat(BoxBreatheId, boxBreathe);
        raymarchMaterial.SetFloat(RotationRadiansId, CurrentRotationRadians());
        raymarchMaterial.SetFloat(FractalTimeId, FractalTime);
        raymarchMaterial.SetVector(LightDirectionId, lightDirection.normalized);
        raymarchMaterial.SetColor(LightColorId, lightColor);
        raymarchMaterial.SetFloat(LightIntensityId, lightIntensity);
        raymarchMaterial.SetColor(PaletteAId, paletteA);
        raymarchMaterial.SetColor(PaletteBId, paletteB);
        raymarchMaterial.SetFloat(GlowIntensityId, glowIntensity);
        raymarchMaterial.SetFloat(ExposureId, exposure);
        raymarchMaterial.SetFloat(SaturationId, saturation * 0.01f);
        raymarchMaterial.SetFloat(HueShiftId, hueShift / 360.0f);
        raymarchMaterial.SetFloat(PaletteWarmthId, paletteWarmth);

        SetKeyword("_RAYMARCH_AO", ambientOcclusion);
        SetKeyword("_RAYMARCH_SHADOWS", shadows);
        SetKeyword("_RAYMARCH_REFLECTIONS", reflections);
        SetKeyword("_RAYMARCH_SCENE_DEPTH", sceneDepthComposition);

        if (!Mathf.Approximately(lastAppliedRenderScale, renderScale)
            && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipelineAsset)
        {
            pipelineAsset.renderScale = renderScale;
            lastAppliedRenderScale = renderScale;
        }
    }

    private float CurrentRotationRadians()
    {
        return (rotationDegrees + FractalTime * rotationSpeed) * Mathf.Deg2Rad;
    }

    private void SetKeyword(string keyword, bool enabled)
    {
        if (enabled)
        {
            raymarchMaterial.EnableKeyword(keyword);
        }
        else
        {
            raymarchMaterial.DisableKeyword(keyword);
        }
    }

    private static Vector3 RotateY(Vector3 p, float angle)
    {
        float sine = Mathf.Sin(angle);
        float cosine = Mathf.Cos(angle);
        return new Vector3(cosine * p.x + sine * p.z, p.y, -sine * p.x + cosine * p.z);
    }

    private static Vector3 Clamp(Vector3 value, float min, float max)
    {
        return new Vector3(
            Mathf.Clamp(value.x, min, max),
            Mathf.Clamp(value.y, min, max),
            Mathf.Clamp(value.z, min, max));
    }
}
