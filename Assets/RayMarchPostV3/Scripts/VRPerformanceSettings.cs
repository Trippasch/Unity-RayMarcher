using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR.Features.Meta;

public sealed class VRPerformanceSettings : MonoBehaviour
{
    [SerializeField, Range(72.0f, 120.0f)] private float targetRefreshRate = 90.0f;
    [SerializeField] private bool matchPhysicsRate = true;

    private void Start()
    {
        Application.targetFrameRate = Mathf.RoundToInt(targetRefreshRate);
        QualitySettings.vSyncCount = 0;

        if (matchPhysicsRate)
        {
            Time.fixedDeltaTime = 1.0f / targetRefreshRate;
        }

        List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
        SubsystemManager.GetSubsystems(displays);
        foreach (XRDisplaySubsystem display in displays)
        {
            if (display.running)
            {
                display.TryRequestDisplayRefreshRate(targetRefreshRate);
            }
        }
    }
}
