
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class Bullet : MonoBehaviour
{
    [Header("UI")]
    public Hitmarker hitmarker;

    [Header("Bullet Hole")]
    public GameObject impactPrefab;
    public float impactLifetime = 10f;

    [Header("Bullet Settings")]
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

            // Player getroffen
            PlayerLife playerLife =
                hit.collider.GetComponentInParent<PlayerLife>();

            if (playerLife != null)
            {
                playerLife.TakeDamage(damage);

                Destroy(gameObject);
                return;
            }

            // Enemy getroffen
            Enemy enemy =
                hit.collider.GetComponentInParent<Enemy>();

            if (enemy != null)
            {
                enemy.TakeDamage(damage);

                if (hitmarker != null)
                    hitmarker.ShowHitmarker();

                Destroy(gameObject);
                return;
            }

            // Andere Objekte: Bullet Hole erzeugen
            if (impactPrefab != null)
            {
                GameObject bulletHole = Instantiate(
                    impactPrefab,
                    hit.point + hit.normal * 0.001f,
                    Quaternion.LookRotation(-hit.normal)
                );

                Destroy(bulletHole, impactLifetime);
            }

            Destroy(gameObject);
            return;
        }

        rb.MovePosition(rb.position + direction * distance);
    }
}
