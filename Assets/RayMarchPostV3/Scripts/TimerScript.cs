using UnityEngine;

public sealed class TimerScript : MonoBehaviour
{
    [SerializeField] private RaymarchController raymarch;
    [SerializeField] private float hueDegreesPerSecond = 6.0f;

    private void Update()
    {
        if (raymarch != null)
        {
            raymarch.HueShift += hueDegreesPerSecond * Time.deltaTime;
        }
    }
}
