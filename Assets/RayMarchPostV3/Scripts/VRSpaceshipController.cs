using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public sealed class VRSpaceshipController : MonoBehaviour
{
    [Header("Quest Flight Actions")]
    [SerializeField] private InputActionAsset actions;
    [SerializeField] private string actionMapName = "Quest Flight";

    [Header("Linear Motion")]
    [SerializeField, Min(0.1f)] private float acceleration = 7.0f;
    [SerializeField, Min(0.1f)] private float maxSpeed = 14.0f;
    [SerializeField, Min(1.0f)] private float boostMultiplier = 1.8f;
    [SerializeField, Min(0.1f)] private float brakeStrength = 6.0f;
    [SerializeField, Min(0.0f)] private float passiveDrag = 0.08f;

    [Header("Comfort Rotation")]
    [SerializeField, Range(5.0f, 120.0f)] private float pitchSpeed = 42.0f;
    [SerializeField, Range(5.0f, 120.0f)] private float yawSpeed = 50.0f;
    [SerializeField, Range(5.0f, 90.0f)] private float rollSpeed = 32.0f;
    [SerializeField, Range(0.0f, 5.0f)] private float autoLevelSpeed = 0.8f;
    [SerializeField] private bool invertPitch = true;

    private Rigidbody body;
    private InputActionMap flightMap;
    private InputAction throttleAction;
    private InputAction rollAction;
    private InputAction yawAction;
    private InputAction pitchAction;
    private InputAction boostAction;
    private InputAction brakeAction;
    private float throttleInput;
    private float rollInput;
    private float yawInput;
    private float pitchInput;
    private float boostInput;
    private float brakeInput;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;

        flightMap = actions != null ? actions.FindActionMap(actionMapName, false) : null;
        throttleAction = flightMap?.FindAction("Throttle", false);
        rollAction = flightMap?.FindAction("Roll", false);
        yawAction = flightMap?.FindAction("Yaw", false);
        pitchAction = flightMap?.FindAction("Pitch", false);
        boostAction = flightMap?.FindAction("Boost", false);
        brakeAction = flightMap?.FindAction("Brake", false);
    }

    private void OnEnable()
    {
        flightMap?.Enable();
    }

    private void OnDisable()
    {
        flightMap?.Disable();
    }

    private void Update()
    {
        throttleInput = Read(throttleAction);
        rollInput = Read(rollAction);
        yawInput = Read(yawAction);
        pitchInput = Read(pitchAction) * (invertPitch ? -1.0f : 1.0f);
        boostInput = Mathf.Clamp01(Read(boostAction));
        brakeInput = Mathf.Clamp01(Read(brakeAction));
    }

    private void FixedUpdate()
    {
        float boost = Mathf.Lerp(1.0f, boostMultiplier, boostInput);
        body.AddForce(transform.forward * (throttleInput * acceleration * boost), ForceMode.Acceleration);

        float damping = passiveDrag + brakeInput * brakeStrength;
        body.linearVelocity *= Mathf.Exp(-damping * Time.fixedDeltaTime);
        body.linearVelocity = Vector3.ClampMagnitude(body.linearVelocity, maxSpeed * boost);

        Vector3 localDegrees = new Vector3(
            pitchInput * pitchSpeed,
            yawInput * yawSpeed,
            -rollInput * rollSpeed) * Time.fixedDeltaTime;
        Quaternion nextRotation = body.rotation * Quaternion.Euler(localDegrees);

        if (Mathf.Abs(rollInput) < 0.08f && autoLevelSpeed > 0.0f)
        {
            Vector3 forward = nextRotation * Vector3.forward;
            if (Mathf.Abs(Vector3.Dot(forward, Vector3.up)) < 0.98f)
            {
                Quaternion leveled = Quaternion.LookRotation(forward, Vector3.up);
                nextRotation = Quaternion.Slerp(nextRotation, leveled, autoLevelSpeed * Time.fixedDeltaTime);
            }
        }

        body.MoveRotation(nextRotation);
    }

    private static float Read(InputAction action)
    {
        return action != null ? action.ReadValue<float>() : 0.0f;
    }
}
