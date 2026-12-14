
using UnityEngine;

/// <summary>
/// Projektil mit kontinuierlicher SphereCast-Trefferprüfung.
/// Ignoriert den Besitzer inklusive aller Child-Collider.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Bullet : MonoBehaviour
{
    [Header("UI")]
    public Hitmarker hitmarker;

    [Header("Bullet Hole")]
    public GameObject impactPrefab;
    [Min(0f)] public float impactLifetime = 10f;

    [Header("Bullet Settings")]
    [Min(0.1f)] public float speed = 60f;
    [Min(0.1f)] public float lifeTime = 5f;
    [Min(0.001f)] public float hitRadius = 0.08f;

    private float damage;
    private Vector3 targetPoint;
    private Rigidbody rb;
    private Transform owner;
    private bool initialized;
    private bool hasHit;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();

        rb.useGravity = false;
        rb.isKinematic = true;
        rb.collisionDetectionMode =
            CollisionDetectionMode.ContinuousSpeculative;

        if (hitmarker == null)
            hitmarker = FindFirstObjectByType<Hitmarker>();
    }

    /// <summary>
    /// Initialisiert das Projektil mit Ziel, Schaden und Besitzer.
    /// </summary>
    public void Initialize(
        Vector3 target,
        float bulletDamage,
        Transform bulletOwner = null)
    {
        targetPoint = target;
        damage = bulletDamage;
        owner = bulletOwner;
        initialized = true;

        Destroy(gameObject, lifeTime);
    }

    private void FixedUpdate()
    {
        if (!initialized || hasHit)
            return;

        Vector3 toTarget = targetPoint - rb.position;
        float remainingDistance = toTarget.magnitude;

        if (remainingDistance <= hitRadius)
        {
            Destroy(gameObject);
            return;
        }

        Vector3 direction = toTarget / remainingDistance;

        float travelDistance = Mathf.Min(
            speed * Time.fixedDeltaTime,
            remainingDistance
        );

        RaycastHit[] hits = Physics.SphereCastAll(
            rb.position,
            hitRadius,
            direction,
            travelDistance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore
        );

        System.Array.Sort(
            hits,
            (a, b) => a.distance.CompareTo(b.distance)
        );

        foreach (RaycastHit hit in hits)
        {
            // Besitzer und dessen Child-Objekte ignorieren.
            if (owner != null && hit.collider.transform.root == owner.root)
            {
                continue;
            }

            HandleHit(hit);
            return;
        }

        rb.MovePosition(rb.position + direction * travelDistance);
    }

    private void HandleHit(RaycastHit hit)
    {
        hasHit = true;

        PlayerLife playerLife =
            hit.collider.GetComponentInParent<PlayerLife>();

        if (playerLife != null)
        {
            playerLife.TakeDamage(damage);
            Destroy(gameObject);
            return;
        }

        AllyLife allyLife =
            hit.collider.GetComponentInParent<AllyLife>();

        if (allyLife != null)
        {
            allyLife.TakeDamage(damage);
            Destroy(gameObject);
            return;
        }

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

        // Einschlag-Effekt bei Wänden und anderen Objekten.
        if (impactPrefab != null)
        {
            GameObject impact = Instantiate(
                impactPrefab,
                hit.point + hit.normal * 0.001f,
                Quaternion.LookRotation(-hit.normal)
            );

            Destroy(impact, impactLifetime);
        }

        Destroy(gameObject);
    }
}
