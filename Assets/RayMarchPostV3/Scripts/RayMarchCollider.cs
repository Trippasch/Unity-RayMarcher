using UnityEngine;

[RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
public sealed class RayMarchCollider : MonoBehaviour
{
    [SerializeField] private RaymarchController raymarch;
    [SerializeField, Range(6, 64)] private int sampleCount = 18;
    [SerializeField, Min(1.0f)] private float sampleRadiusMultiplier = 1.2f;
    [SerializeField, Min(0.0f)] private float contactPadding = 0.02f;
    [SerializeField, Min(0.0f)] private float separationAcceleration = 20.0f;
    [SerializeField, Range(0.0f, 1.0f)] private float normalVelocityDamping = 0.65f;

    private Rigidbody body;
    private float sphereRadius;
    private Vector3[] sampleDirections;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        sphereRadius = GetComponent<SphereCollider>().radius;
        sampleDirections = CreateSphereDirections(sampleCount);
    }

    private void FixedUpdate()
    {
        if (raymarch == null)
        {
            return;
        }

        float worldRadius = sphereRadius * MaxAbsComponent(transform.lossyScale) * sampleRadiusMultiplier;
        if (raymarch.EvaluateDistance(body.position) > worldRadius + contactPadding)
        {
            return;
        }

        Vector3 accumulatedNormal = Vector3.zero;
        float maximumPenetration = 0.0f;
        int contacts = 0;

        foreach (Vector3 localDirection in sampleDirections)
        {
            Vector3 direction = transform.TransformDirection(localDirection).normalized;
            Vector3 samplePosition = body.position + direction * worldRadius;
            float distance = raymarch.EvaluateDistance(samplePosition);
            float threshold = raymarch.HitEpsilon + contactPadding;
            if (distance > threshold)
            {
                continue;
            }

            accumulatedNormal += raymarch.EstimateNormal(samplePosition);
            maximumPenetration = Mathf.Max(maximumPenetration, threshold - distance);
            contacts++;
        }

        if (contacts == 0)
        {
            return;
        }

        Vector3 normal = accumulatedNormal.normalized;
        body.AddForce(normal * (separationAcceleration * (1.0f + maximumPenetration)), ForceMode.Acceleration);

        float velocityIntoSurface = Vector3.Dot(body.linearVelocity, normal);
        if (velocityIntoSurface < 0.0f)
        {
            body.linearVelocity -= normal * velocityIntoSurface * normalVelocityDamping;
        }
    }

    public float DistanceField(Vector3 worldPosition)
    {
        return raymarch != null ? raymarch.EvaluateDistance(worldPosition) : float.PositiveInfinity;
    }

    private static Vector3[] CreateSphereDirections(int count)
    {
        Vector3[] directions = new Vector3[count];
        float increment = Mathf.PI * (3.0f - Mathf.Sqrt(5.0f));
        float offset = 2.0f / count;

        for (int i = 0; i < count; i++)
        {
            float y = i * offset - 1.0f + offset * 0.5f;
            float radius = Mathf.Sqrt(1.0f - y * y);
            float angle = i * increment;
            directions[i] = new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
        }

        return directions;
    }

    private static float MaxAbsComponent(Vector3 value)
    {
        return Mathf.Max(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
    }
}
