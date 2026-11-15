
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class Bullet : MonoBehaviour
{
    [Header("UI")]
    public Hitmarker hitmarker;

    public float speed = 60f;
    public float lifeTime = 5f;
    public float hitRadius = 0.08f;

    private float damage;
    private Vector3 targetPoint;
    private Rigidbody rb;
    private bool initialized;
    private bool hasHit;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();

        rb.useGravity = false;
        rb.isKinematic = true;
        rb.collisionDetectionMode =
            CollisionDetectionMode.ContinuousSpeculative;

        hitmarker = FindFirstObjectByType<Hitmarker>();
    }

    public void Initialize(Vector3 target, float bulletDamage)
    {
        targetPoint = target;
        damage = bulletDamage;
        initialized = true;

        Destroy(gameObject, lifeTime);
    }



    private void FixedUpdate()
    {
        if (!initialized || hasHit)
            return;

        Vector3 direction = targetPoint - rb.position;

        float remainingDistance = direction.magnitude;

        // Zielpunkt erreicht
        if (remainingDistance <= hitRadius)
        {
            Destroy(gameObject);
            return;
        }

        direction.Normalize();

        float distance = Mathf.Min(
            speed * Time.fixedDeltaTime,
            remainingDistance
        );

        if (Physics.SphereCast(
            rb.position,
            hitRadius,
            direction,
            out RaycastHit hit,
            distance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore))
        {
            hasHit = true;

            Enemy enemy = hit.collider.GetComponentInParent<Enemy>();

            if (enemy != null)
            {
                enemy.TakeDamage(damage);
                hitmarker.ShowHitmarker();
            }

            Destroy(gameObject);
            return;
        }

        rb.MovePosition(rb.position + direction * distance);
    }
}
