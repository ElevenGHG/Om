
using UnityEngine;

public class Knife : MonoBehaviour
{
    [Header("Knife Settings")]
    public float damage = 50f;

    [Header("Attack Range")]
    public GameObject detectionrange;

    [Header("Attack Sound")]
    public AudioClip attackSound;
    [Range(0f, 1f)]
    public float soundVolume = 1f;

    private AudioSource audioSource;

    private void Start()
    {
        audioSource = GetComponent<AudioSource>();

        // Falls noch kein AudioSource vorhanden ist,
        // automatisch einen hinzufügen.
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
        }

        audioSource.playOnAwake = false;
    }

    private void Update()
    {
        if (Input.GetMouseButtonDown(0))
        {
            Attack();
        }
    }

    private void Attack()
    {
        // Schlag-Sound abspielen.
        if (attackSound != null)
        {
            audioSource.PlayOneShot(attackSound, soundVolume);
        }

        if (detectionrange == null)
            return;

        Collider rangeCollider = detectionrange.GetComponent<Collider>();

        if (rangeCollider == null)
            return;

        Collider[] hitEnemies = Physics.OverlapBox(
            rangeCollider.bounds.center,
            rangeCollider.bounds.extents,
            detectionrange.transform.rotation
        );

        foreach (Collider enemyCollider in hitEnemies)
        {
            Enemy enemy = enemyCollider.GetComponentInParent<Enemy>();

            if (enemy != null)
            {
                enemy.TakeDamage(damage);
            }
        }
    }
}
