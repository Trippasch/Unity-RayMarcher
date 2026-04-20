using Assets.WasapiAudio.Scripts.Unity;
using UnityEngine;

public enum AudioSignalType
{
    Legacy,
    Kick,
    Bass,
    Mid,
    High,
    Air,
    Energy,
    Onset,
    Snare,
    KickBeat,
    SnareBeat,
    EnergyBeat
}

/// <summary>
/// Lightweight music analysis tuned for electronic tracks.
/// Exposes normalized band envelopes while keeping the legacy
/// spectrumValue output alive for the existing beat scripts.
/// </summary>
public class AudioSpectrum : MonoBehaviour
{
    [Header("Source")]
    [SerializeField] private WasapiAudioSource wasapiAudioSource;
    [SerializeField] private string wasapiObjectName = "Wasapi Loopback";

    [Header("Band Ranges")]
    [SerializeField] private Vector2Int kickRange = new Vector2Int(0, 1);
    [SerializeField] private Vector2Int bassRange = new Vector2Int(2, 5);
    [SerializeField] private Vector2Int midRange = new Vector2Int(6, 13);
    [SerializeField] private Vector2Int highRange = new Vector2Int(14, 23);
    [SerializeField] private Vector2Int airRange = new Vector2Int(24, 31);

    [Header("Envelope")]
    [SerializeField] private float attackSpeed = 24.0f;
    [SerializeField] private float releaseSpeed = 8.0f;
    [SerializeField] private float peakDecaySpeed = 0.35f;
    [SerializeField] private float minimumPeak = 0.0001f;

    [Header("Onset")]
    [SerializeField] private float onsetSensitivity = 2.5f;
    [SerializeField] private float onsetReleaseSpeed = 10.0f;

    [Header("Beat Detection")]
    [SerializeField] private float kickThresholdOffset = 0.18f;
    [SerializeField] private float snareThresholdOffset = 0.14f;
    [SerializeField] private float energyThresholdOffset = 0.10f;
    [SerializeField] private float thresholdAdaptSpeed = 2.5f;
    [SerializeField] private float beatPulseDecaySpeed = 8.0f;
    [SerializeField] private float kickBeatCooldown = 0.18f;
    [SerializeField] private float snareBeatCooldown = 0.14f;
    [SerializeField] private float energyBeatCooldown = 0.10f;

    [Header("Legacy Output")]
    [SerializeField] private float legacySpectrumScale = 100.0f;

    [Header("Debug")]
    [SerializeField, Range(0.0f, 1.0f)] private float debugKick;
    [SerializeField, Range(0.0f, 1.0f)] private float debugBass;
    [SerializeField, Range(0.0f, 1.0f)] private float debugMid;
    [SerializeField, Range(0.0f, 1.0f)] private float debugHigh;
    [SerializeField, Range(0.0f, 1.0f)] private float debugAir;
    [SerializeField, Range(0.0f, 1.0f)] private float debugEnergy;
    [SerializeField, Range(0.0f, 1.0f)] private float debugOnset;
    [SerializeField, Range(0.0f, 1.0f)] private float debugSnare;
    [SerializeField, Range(0.0f, 1.0f)] private float debugKickBeat;
    [SerializeField, Range(0.0f, 1.0f)] private float debugSnareBeat;
    [SerializeField, Range(0.0f, 1.0f)] private float debugEnergyBeat;
    [SerializeField, Range(0.0f, 1.0f)] private float debugKickThreshold;
    [SerializeField, Range(0.0f, 1.0f)] private float debugSnareThreshold;
    [SerializeField, Range(0.0f, 1.0f)] private float debugEnergyThreshold;

    private float[] m_audioSpectrum;

    private float kickPeak;
    private float bassPeak;
    private float midPeak;
    private float highPeak;
    private float airPeak;
    private float energyPeak;
    private float previousEnergy;
    private float previousKick;
    private float previousSnare;
    private float previousOnset;
    private float kickThreshold;
    private float snareThreshold;
    private float energyThreshold;
    private float kickThresholdBaseline;
    private float snareThresholdBaseline;
    private float energyThresholdBaseline;
    private float kickBeatTimer;
    private float snareBeatTimer;
    private float energyBeatTimer;

    // Legacy output used by the current AudioSyncer scripts.
    public static float spectrumValue { get; private set; }

    // Normalized envelopes for richer visual mapping.
    public static float Kick { get; private set; }
    public static float Bass { get; private set; }
    public static float Mid { get; private set; }
    public static float High { get; private set; }
    public static float Air { get; private set; }
    public static float Energy { get; private set; }
    public static float Onset { get; private set; }
    public static float Snare { get; private set; }
    public static float KickBeat { get; private set; }
    public static float SnareBeat { get; private set; }
    public static float EnergyBeat { get; private set; }

    public static float GetSignal(AudioSignalType signalType)
    {
        switch (signalType)
        {
            case AudioSignalType.Kick:
                return Kick;
            case AudioSignalType.Bass:
                return Bass;
            case AudioSignalType.Mid:
                return Mid;
            case AudioSignalType.High:
                return High;
            case AudioSignalType.Air:
                return Air;
            case AudioSignalType.Energy:
                return Energy;
            case AudioSignalType.Onset:
                return Onset;
            case AudioSignalType.Snare:
                return Snare;
            case AudioSignalType.KickBeat:
                return KickBeat;
            case AudioSignalType.SnareBeat:
                return SnareBeat;
            case AudioSignalType.EnergyBeat:
                return EnergyBeat;
            case AudioSignalType.Legacy:
            default:
                return spectrumValue;
        }
    }

    private void Awake()
    {
        if (wasapiAudioSource == null)
        {
            if (!string.IsNullOrWhiteSpace(wasapiObjectName))
            {
                GameObject wasapiObject = GameObject.Find(wasapiObjectName);
                if (wasapiObject != null)
                {
                    wasapiAudioSource = wasapiObject.GetComponent<WasapiAudioSource>();
                }
            }

            if (wasapiAudioSource == null)
            {
                wasapiAudioSource = Object.FindFirstObjectByType<WasapiAudioSource>();
            }
        }
    }

    private void Start()
    {
        m_audioSpectrum = new float[32];
        ResetPeaks();
    }

    private void Update()
    {
        if (wasapiAudioSource == null)
        {
            return;
        }

        float[] spectrum = wasapiAudioSource.GetSpectrumData();
        if (spectrum == null || spectrum.Length == 0)
        {
            return;
        }

        m_audioSpectrum = spectrum;

        float kickRaw = AverageRange(kickRange);
        float bassRaw = AverageRange(bassRange);
        float midRaw = AverageRange(midRange);
        float highRaw = AverageRange(highRange);
        float airRaw = AverageRange(airRange);

        float energyRaw =
            (kickRaw * 0.30f) +
            (bassRaw * 0.30f) +
            (midRaw * 0.20f) +
            (highRaw * 0.15f) +
            (airRaw * 0.05f);

        Kick = UpdateEnvelope(kickRaw, ref kickPeak, Kick);
        Bass = UpdateEnvelope(bassRaw, ref bassPeak, Bass);
        Mid = UpdateEnvelope(midRaw, ref midPeak, Mid);
        High = UpdateEnvelope(highRaw, ref highPeak, High);
        Air = UpdateEnvelope(airRaw, ref airPeak, Air);
        Energy = UpdateEnvelope(energyRaw, ref energyPeak, Energy);

        float energyRise = Mathf.Max(0.0f, Energy - previousEnergy);
        float onsetTarget = Mathf.Clamp01(energyRise * onsetSensitivity);
        Onset = Damp(Onset, onsetTarget, attackSpeed, onsetReleaseSpeed);
        Snare = Mathf.Clamp01((Mid * 0.6f) + (High * 0.4f) + (Onset * 0.35f));

        UpdateBeatDetectors();

        previousEnergy = Energy;
        previousKick = Kick;
        previousSnare = Snare;
        previousOnset = Onset;
        kickBeatTimer += Time.deltaTime;
        snareBeatTimer += Time.deltaTime;
        energyBeatTimer += Time.deltaTime;

        // Keep the old beat-driven scripts working, but feed them a cleaner kick envelope.
        spectrumValue = Kick * legacySpectrumScale;

        debugKick = Kick;
        debugBass = Bass;
        debugMid = Mid;
        debugHigh = High;
        debugAir = Air;
        debugEnergy = Energy;
        debugOnset = Onset;
        debugSnare = Snare;
        debugKickBeat = KickBeat;
        debugSnareBeat = SnareBeat;
        debugEnergyBeat = EnergyBeat;
        debugKickThreshold = kickThreshold;
        debugSnareThreshold = snareThreshold;
        debugEnergyThreshold = energyThreshold;
    }

    private float AverageRange(Vector2Int range)
    {
        if (m_audioSpectrum == null || m_audioSpectrum.Length == 0)
        {
            return 0.0f;
        }

        int start = Mathf.Clamp(Mathf.Min(range.x, range.y), 0, m_audioSpectrum.Length - 1);
        int end = Mathf.Clamp(Mathf.Max(range.x, range.y), 0, m_audioSpectrum.Length - 1);

        float sum = 0.0f;
        for (int i = start; i <= end; i++)
        {
            sum += m_audioSpectrum[i];
        }

        return sum / (end - start + 1);
    }

    private float UpdateEnvelope(float rawValue, ref float peak, float currentEnvelope)
    {
        peak = Mathf.Max(minimumPeak, peak - peakDecaySpeed * Time.deltaTime);
        peak = Mathf.Max(peak, rawValue);

        float normalized = Mathf.Clamp01(rawValue / peak);
        return Damp(currentEnvelope, normalized, attackSpeed, releaseSpeed);
    }

    private static float Damp(float current, float target, float riseSpeed, float fallSpeed)
    {
        float speed = target > current ? riseSpeed : fallSpeed;
        float lerpFactor = 1.0f - Mathf.Exp(-speed * Time.deltaTime);
        return Mathf.Lerp(current, target, lerpFactor);
    }

    private void UpdateBeatDetectors()
    {
        kickThreshold = UpdateAdaptiveThreshold(ref kickThresholdBaseline, Kick, kickThresholdOffset);
        snareThreshold = UpdateAdaptiveThreshold(ref snareThresholdBaseline, Snare, snareThresholdOffset);
        energyThreshold = UpdateAdaptiveThreshold(ref energyThresholdBaseline, Onset, energyThresholdOffset);

        if (kickBeatTimer >= kickBeatCooldown && previousKick <= kickThreshold && Kick > kickThreshold)
        {
            KickBeat = 1.0f;
            kickBeatTimer = 0.0f;
        }

        if (snareBeatTimer >= snareBeatCooldown && previousSnare <= snareThreshold && Snare > snareThreshold)
        {
            SnareBeat = 1.0f;
            snareBeatTimer = 0.0f;
        }

        if (energyBeatTimer >= energyBeatCooldown && previousOnset <= energyThreshold && Onset > energyThreshold)
        {
            EnergyBeat = 1.0f;
            energyBeatTimer = 0.0f;
        }

        float decay = beatPulseDecaySpeed * Time.deltaTime;
        KickBeat = Mathf.MoveTowards(KickBeat, 0.0f, decay);
        SnareBeat = Mathf.MoveTowards(SnareBeat, 0.0f, decay);
        EnergyBeat = Mathf.MoveTowards(EnergyBeat, 0.0f, decay);
    }

    private float UpdateAdaptiveThreshold(ref float baseline, float signal, float offset)
    {
        baseline = Mathf.Lerp(baseline, signal, 1.0f - Mathf.Exp(-thresholdAdaptSpeed * Time.deltaTime));
        return Mathf.Clamp01(baseline + offset);
    }

    private void ResetPeaks()
    {
        kickPeak = minimumPeak;
        bassPeak = minimumPeak;
        midPeak = minimumPeak;
        highPeak = minimumPeak;
        airPeak = minimumPeak;
        energyPeak = minimumPeak;
        previousEnergy = 0.0f;
        previousKick = 0.0f;
        previousSnare = 0.0f;
        previousOnset = 0.0f;
        kickThreshold = 0.0f;
        snareThreshold = 0.0f;
        energyThreshold = 0.0f;
        kickThresholdBaseline = 0.0f;
        snareThresholdBaseline = 0.0f;
        energyThresholdBaseline = 0.0f;
        kickBeatTimer = kickBeatCooldown;
        snareBeatTimer = snareBeatCooldown;
        energyBeatTimer = energyBeatCooldown;
        KickBeat = 0.0f;
        SnareBeat = 0.0f;
        EnergyBeat = 0.0f;
    }
}
