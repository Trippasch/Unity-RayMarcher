using UnityEngine;

[RequireComponent(typeof(RaymarchController))]
public sealed class FractalAudioDriver : MonoBehaviour
{
    [SerializeField] private RaymarchController raymarch;

    [Header("Smoothing")]
    [SerializeField] private float fractalResponseSpeed = 10.0f;
    [SerializeField] private float colorResponseSpeed = 14.0f;

    [Header("Fractal")]
    [SerializeField] private float kickScaleAmount = 0.45f;
    [SerializeField] private float bassScaleAmount = 0.20f;
    [SerializeField] private float bassMinRadiusAmount = 0.12f;
    [SerializeField] private float onsetMinRadiusAmount = 0.08f;
    [SerializeField] private float kickBeatScaleAmount = 0.18f;
    [SerializeField] private float kickBeatMinRadiusAmount = 0.10f;
    [SerializeField] private float midRotationAmount = 10.0f;
    [SerializeField] private float highRotationAmount = 6.0f;
    [SerializeField] private float kickLightAmount = 1.2f;
    [SerializeField] private float energyLightAmount = 0.8f;
    [SerializeField] private float energyBeatLightAmount = 0.5f;

    [Header("Shader Glow")]
    [SerializeField] private float kickGlowAmount = 0.8f;
    [SerializeField] private float onsetGlowAmount = 0.55f;
    [SerializeField] private float highGlowAmount = 0.25f;
    [SerializeField] private float kickBeatGlowAmount = 0.65f;
    [SerializeField] private float snareBeatGlowAmount = 0.4f;

    [Header("Shader Color")]
    [SerializeField] private float energyExposureAmount = 0.9f;
    [SerializeField] private float onsetExposureAmount = 0.5f;
    [SerializeField] private float highSaturationAmount = 0.20f;
    [SerializeField] private float airSaturationAmount = 0.12f;
    [SerializeField] private float bassWarmthAmount = 0.22f;
    [SerializeField] private float highCoolAmount = 0.28f;
    [SerializeField] private float hueDriftSpeed = 36.0f;
    [SerializeField] private float hueDriftAmount = 18.0f;
    [SerializeField] private float snareBeatSaturationAmount = 0.10f;
    [SerializeField] private float snareBeatHueAmount = 8.0f;
    [SerializeField] private float energyBeatExposureAmount = 0.25f;

    [Header("Debug")]
    [SerializeField, Range(0.0f, 1.0f)] private float debugKick;
    [SerializeField, Range(0.0f, 1.0f)] private float debugBass;
    [SerializeField, Range(0.0f, 1.0f)] private float debugMid;
    [SerializeField, Range(0.0f, 1.0f)] private float debugHigh;
    [SerializeField, Range(0.0f, 1.0f)] private float debugAir;
    [SerializeField, Range(0.0f, 1.0f)] private float debugEnergy;
    [SerializeField, Range(0.0f, 1.0f)] private float debugOnset;
    [SerializeField, Range(0.0f, 1.0f)] private float debugKickBeat;
    [SerializeField, Range(0.0f, 1.0f)] private float debugSnareBeat;
    [SerializeField, Range(0.0f, 1.0f)] private float debugEnergyBeat;

    private float baseScaleBox;
    private float baseMinRadius2;
    private float baseRotation;
    private float baseLightIntensity;
    private float baseGlowIntensity;
    private float baseExposure;
    private float baseSaturation;
    private float baseWarmth;
    private float baseHueShift;
    private float huePhase;

    private void Reset()
    {
        raymarch = GetComponent<RaymarchController>();
    }

    private void Awake()
    {
        if (raymarch == null)
        {
            raymarch = GetComponent<RaymarchController>();
        }
    }

    private void Start()
    {
        if (raymarch == null)
        {
            enabled = false;
            return;
        }

        baseScaleBox = raymarch.ScaleBox;
        baseMinRadius2 = raymarch.MinRadius2;
        baseRotation = raymarch.RotationDegrees;
        baseLightIntensity = raymarch.LightIntensity;
        baseGlowIntensity = raymarch.GlowIntensity;
        baseExposure = raymarch.Exposure;
        baseSaturation = raymarch.Saturation;
        baseWarmth = raymarch.PaletteWarmth;
        baseHueShift = raymarch.HueShift;
    }

    private void Update()
    {
        float kick = AudioSpectrum.Kick;
        float bass = AudioSpectrum.Bass;
        float mid = AudioSpectrum.Mid;
        float high = AudioSpectrum.High;
        float air = AudioSpectrum.Air;
        float energy = AudioSpectrum.Energy;
        float onset = AudioSpectrum.Onset;
        float kickBeat = AudioSpectrum.KickBeat;
        float snareBeat = AudioSpectrum.SnareBeat;
        float energyBeat = AudioSpectrum.EnergyBeat;

        debugKick = kick;
        debugBass = bass;
        debugMid = mid;
        debugHigh = high;
        debugAir = air;
        debugEnergy = energy;
        debugOnset = onset;
        debugKickBeat = kickBeat;
        debugSnareBeat = snareBeat;
        debugEnergyBeat = energyBeat;

        UpdateFractal(kick, bass, mid, high, energy, onset, kickBeat, energyBeat);
        UpdateGlow(kick, high, onset, kickBeat, snareBeat);
        UpdateColor(bass, mid, high, air, energy, onset, snareBeat, energyBeat);
    }

    private void UpdateFractal(
        float kick,
        float bass,
        float mid,
        float high,
        float energy,
        float onset,
        float kickBeat,
        float energyBeat)
    {
        float targetScale = baseScaleBox + kick * kickScaleAmount + bass * bassScaleAmount + kickBeat * kickBeatScaleAmount;
        float targetRadius = baseMinRadius2 + bass * bassMinRadiusAmount + onset * onsetMinRadiusAmount + kickBeat * kickBeatMinRadiusAmount;
        float targetRotation = baseRotation + mid * midRotationAmount + high * highRotationAmount;
        float targetLight = baseLightIntensity + kick * kickLightAmount + energy * energyLightAmount + energyBeat * energyBeatLightAmount;

        raymarch.ScaleBox = Damp(raymarch.ScaleBox, targetScale, fractalResponseSpeed);
        raymarch.MinRadius2 = Damp(raymarch.MinRadius2, targetRadius, fractalResponseSpeed);
        raymarch.RotationDegrees = Damp(raymarch.RotationDegrees, targetRotation, fractalResponseSpeed);
        raymarch.LightIntensity = Damp(raymarch.LightIntensity, targetLight, fractalResponseSpeed);
    }

    private void UpdateGlow(float kick, float high, float onset, float kickBeat, float snareBeat)
    {
        float target = baseGlowIntensity
            + kick * kickGlowAmount
            + onset * onsetGlowAmount
            + high * highGlowAmount
            + kickBeat * kickBeatGlowAmount
            + snareBeat * snareBeatGlowAmount;
        raymarch.GlowIntensity = Damp(raymarch.GlowIntensity, target, colorResponseSpeed);
    }

    private void UpdateColor(
        float bass,
        float mid,
        float high,
        float air,
        float energy,
        float onset,
        float snareBeat,
        float energyBeat)
    {
        huePhase += Time.deltaTime * (0.35f + mid + high * 0.5f) * hueDriftSpeed;

        float targetExposure = baseExposure + energy * energyExposureAmount + onset * onsetExposureAmount + energyBeat * energyBeatExposureAmount;
        float targetSaturation = baseSaturation + high * highSaturationAmount + air * airSaturationAmount + snareBeat * snareBeatSaturationAmount;
        float targetWarmth = baseWarmth + bass * bassWarmthAmount - high * highCoolAmount;
        float targetHue = baseHueShift
            + Mathf.Sin(huePhase * Mathf.Deg2Rad) * hueDriftAmount * (0.25f + energy)
            + snareBeat * snareBeatHueAmount;

        raymarch.Exposure = Damp(raymarch.Exposure, targetExposure, colorResponseSpeed);
        raymarch.Saturation = Damp(raymarch.Saturation, targetSaturation, colorResponseSpeed);
        raymarch.PaletteWarmth = Damp(raymarch.PaletteWarmth, targetWarmth, colorResponseSpeed);
        raymarch.HueShift = Damp(raymarch.HueShift, targetHue, colorResponseSpeed);
    }

    private static float Damp(float current, float target, float speed)
    {
        float lerpFactor = 1.0f - Mathf.Exp(-speed * Time.deltaTime);
        return Mathf.Lerp(current, target, lerpFactor);
    }
}
