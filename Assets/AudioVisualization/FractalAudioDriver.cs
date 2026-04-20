using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

[RequireComponent(typeof(PostProcessVolume))]
public class FractalAudioDriver : MonoBehaviour
{
    [Header("Smoothing")]
    [SerializeField] private float fractalResponseSpeed = 10.0f;
    [SerializeField] private float postFxResponseSpeed = 14.0f;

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

    [Header("Bloom")]
    [SerializeField] private float kickBloomAmount = 2.0f;
    [SerializeField] private float onsetBloomAmount = 1.2f;
    [SerializeField] private float highBloomAmount = 0.5f;
    [SerializeField] private float kickBeatBloomAmount = 1.5f;
    [SerializeField] private float snareBeatBloomAmount = 0.9f;

    [Header("Color")]
    [SerializeField] private float energyExposureAmount = 0.9f;
    [SerializeField] private float onsetExposureAmount = 0.5f;
    [SerializeField] private float highSaturationAmount = 20.0f;
    [SerializeField] private float airSaturationAmount = 12.0f;
    [SerializeField] private float bassTemperatureAmount = 12.0f;
    [SerializeField] private float highTemperatureAmount = 16.0f;
    [SerializeField] private float hueDriftSpeed = 36.0f;
    [SerializeField] private float hueDriftAmount = 18.0f;
    [SerializeField] private float snareBeatSaturationAmount = 10.0f;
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

    private PostProcessVolume volume;
    private RaymarchPostProcess raymarch;
    private Bloom bloom;
    private ColorGrading colorGrading;

    private float baseScaleBox;
    private float baseMinRadius2;
    private float baseDegreeRotate;
    private float baseLightIntensity;

    private float baseBloomIntensity;

    private float basePostExposure;
    private float baseSaturation;
    private float baseTemperature;
    private float baseHueShift;

    private float huePhase;

    private void Awake()
    {
        volume = GetComponent<PostProcessVolume>();

        PostProcessProfile profile = volume.profile != null ? volume.profile : volume.sharedProfile;
        if (profile == null)
        {
            enabled = false;
            return;
        }

        profile.TryGetSettings(out raymarch);
        profile.TryGetSettings(out bloom);
        profile.TryGetSettings(out colorGrading);
    }

    private void Start()
    {
        if (raymarch == null)
        {
            enabled = false;
            return;
        }

        baseScaleBox = raymarch.scaleBox.value;
        baseMinRadius2 = raymarch.minRadius2.value;
        baseDegreeRotate = raymarch.degreeRotate.value;
        baseLightIntensity = raymarch.lightIntensity.value;

        if (bloom != null)
        {
            baseBloomIntensity = bloom.intensity.value;
        }

        if (colorGrading != null)
        {
            basePostExposure = colorGrading.postExposure.value;
            baseSaturation = colorGrading.saturation.value;
            baseTemperature = colorGrading.temperature.value;
            baseHueShift = colorGrading.hueShift.value;
        }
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
        UpdateBloom(kick, high, onset, kickBeat, snareBeat);
        UpdateColor(bass, mid, high, air, energy, onset, snareBeat, energyBeat);
    }

    private void UpdateFractal(float kick, float bass, float mid, float high, float energy, float onset, float kickBeat, float energyBeat)
    {
        float targetScaleBox = baseScaleBox + (kick * kickScaleAmount) + (bass * bassScaleAmount) + (kickBeat * kickBeatScaleAmount);
        float targetMinRadius2 = baseMinRadius2 + (bass * bassMinRadiusAmount) + (onset * onsetMinRadiusAmount) + (kickBeat * kickBeatMinRadiusAmount);
        float targetDegreeRotate = baseDegreeRotate + (mid * midRotationAmount) + (high * highRotationAmount);
        float targetLightIntensity = baseLightIntensity + (kick * kickLightAmount) + (energy * energyLightAmount) + (energyBeat * energyBeatLightAmount);

        raymarch.scaleBox.value = Damp(raymarch.scaleBox.value, targetScaleBox, fractalResponseSpeed);
        raymarch.minRadius2.value = Damp(raymarch.minRadius2.value, targetMinRadius2, fractalResponseSpeed);
        raymarch.degreeRotate.value = Damp(raymarch.degreeRotate.value, targetDegreeRotate, fractalResponseSpeed);
        raymarch.lightIntensity.value = Damp(raymarch.lightIntensity.value, targetLightIntensity, fractalResponseSpeed);
    }

    private void UpdateBloom(float kick, float high, float onset, float kickBeat, float snareBeat)
    {
        if (bloom == null)
        {
            return;
        }

        float targetBloom = baseBloomIntensity + (kick * kickBloomAmount) + (onset * onsetBloomAmount) + (high * highBloomAmount) + (kickBeat * kickBeatBloomAmount) + (snareBeat * snareBeatBloomAmount);
        bloom.intensity.value = Damp(bloom.intensity.value, targetBloom, postFxResponseSpeed);
    }

    private void UpdateColor(float bass, float mid, float high, float air, float energy, float onset, float snareBeat, float energyBeat)
    {
        if (colorGrading == null)
        {
            return;
        }

        huePhase += Time.deltaTime * (0.35f + mid + (high * 0.5f)) * hueDriftSpeed;

        float targetPostExposure = basePostExposure + (energy * energyExposureAmount) + (onset * onsetExposureAmount) + (energyBeat * energyBeatExposureAmount);
        float targetSaturation = baseSaturation + (high * highSaturationAmount) + (air * airSaturationAmount) + (snareBeat * snareBeatSaturationAmount);
        float targetTemperature = baseTemperature + (bass * bassTemperatureAmount) - (high * highTemperatureAmount);
        float targetHueShift = baseHueShift + (Mathf.Sin(huePhase * Mathf.Deg2Rad) * hueDriftAmount * (0.25f + energy)) + (snareBeat * snareBeatHueAmount);

        colorGrading.postExposure.value = Damp(colorGrading.postExposure.value, targetPostExposure, postFxResponseSpeed);
        colorGrading.saturation.value = Damp(colorGrading.saturation.value, targetSaturation, postFxResponseSpeed);
        colorGrading.temperature.value = Damp(colorGrading.temperature.value, targetTemperature, postFxResponseSpeed);
        colorGrading.hueShift.value = Damp(colorGrading.hueShift.value, targetHueShift, postFxResponseSpeed);
    }

    private static float Damp(float current, float target, float speed)
    {
        float lerpFactor = 1.0f - Mathf.Exp(-speed * Time.deltaTime);
        return Mathf.Lerp(current, target, lerpFactor);
    }
}
