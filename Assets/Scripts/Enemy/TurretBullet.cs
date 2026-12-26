using UnityEngine;

public class TurretBullet : MonoBehaviour
{
    public float lifetime = 5f;

    float speed;
    int damage;
    Transform owner;

    public void Launch(float newSpeed, int newDamage, Transform newOwner)
    {
        speed = newSpeed;
        damage = newDamage;
        owner = newOwner;
        Destroy(gameObject, lifetime);
    }

    void Update()
    {
        float step = speed * Time.deltaTime;

        // Raycast statt OnCollision, damit schnelle Kugeln nicht durchfliegen
        RaycastHit[] hits = Physics.RaycastAll(transform.position, transform.forward, step,
                                               Physics.DefaultRaycastLayers,
                                               QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            Transform t = hit.transform;
            if (t == transform || (owner != null && hit.collider.transform.IsChildOf(owner))) continue;

            if (hit.collider.CompareTag("Player") || t.CompareTag("Player"))
                hit.collider.SendMessageUpwards("TakeDamage", damage, SendMessageOptions.DontRequireReceiver);

            Destroy(gameObject);
            return;
        }

        transform.position += transform.forward * step;
    }
}