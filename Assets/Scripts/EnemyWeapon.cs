using System.Collections;
using UnityEngine;

/// <summary>
/// Waffe eines Gegners. Greift das gesetzte Ziel oder ersatzweise den Spieler an.
/// </summary>
public class EnemyWeapon : MonoBehaviour
{
    [Header("Weapon Settings")]
    [Min(0f)] public float damage = 10f;
    [Min(0.01f)] public float fireRate = 0.5f;
    [Min(1)] public int magazineSize = 30;
    [Min(0f)] public float reloadTime = 2f;

    [Header("Bullet Spread")]
    [Range(0f, 15f)] public float normalBulletSpread = 2f;

    [Header("Bullet Count")]
    [Min(1)] public int bulletsPerShot = 1;

    [Header("Bullet")]
    public Transform bulletSpawn;
    public GameObject bulletPrefab;
    [Min(0.1f)] public float rayDistance = 100f;

    [Header("Particles")]
    public ParticleSystem muzzleFlash;

    [Header("Sound")]
    public AudioSource audioSource;
    public AudioClip shootSound;
    public AudioClip reloadSound;

    [Header("Target")]
    public Transform player;
    public Transform playerAimPoint;
    public Transform target;

    private int currentAmmo;
    private bool canShoot = true;
    private bool isReloading;

    private void Awake()
    {
        currentAmmo = magazineSize;
    }

    private void OnEnable()
    {
        currentAmmo = magazineSize;
        canShoot = true;
        isReloading = false;
    }

    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
    }

    public void Shoot()
    {
        if (!canShoot || isReloading)
            return;

        if (currentAmmo <= 0)
        {
            StartCoroutine(Reload());
            return;
        }

        FireBullets();
    }

    private void FireBullets()
    {
        Transform currentTarget = target != null ? target : player;

        if (currentTarget == null || bulletSpawn == null || bulletPrefab == null)
            return;

        currentAmmo--;

        if (audioSource != null && shootSound != null)
            audioSource.PlayOneShot(shootSound);

        if (muzzleFlash != null)
            muzzleFlash.Play();

        for (int i = 0; i < bulletsPerShot; i++)
        {
            Vector3 targetPosition = GetTargetPosition(currentTarget);
            Vector3 direction = (targetPosition - bulletSpawn.position).normalized;
            Vector3 spreadDirection = ApplySpread(direction);
            Vector3 impactPoint = FindAimPoint(spreadDirection);

            GameObject bulletObject = Instantiate(
                bulletPrefab,
                bulletSpawn.position,
                Quaternion.LookRotation(impactPoint - bulletSpawn.position));

            Bullet bullet = bulletObject.GetComponent<Bullet>();
            if (bullet != null)
                bullet.Initialize(impactPoint, damage, transform.root);
        }

        canShoot = false;
        StartCoroutine(FireCooldown());
    }

    private Vector3 GetTargetPosition(Transform currentTarget)
    {
        Ally ally = currentTarget.GetComponent<Ally>();
        if (ally != null)
            return ally.GetAimPoint().position;

        // Für den Spieler kann ein eigener AimPoint im Inspector gesetzt werden.
        if (currentTarget == player && playerAimPoint != null)
            return playerAimPoint.position;

        return currentTarget.position + Vector3.up * 1.2f;
    }

    private Vector3 ApplySpread(Vector3 direction)
    {
        Vector2 spread = Random.insideUnitCircle *
                         Mathf.Tan(normalBulletSpread * Mathf.Deg2Rad);

        return (direction +
                bulletSpawn.right * spread.x +
                bulletSpawn.up * spread.y).normalized;
    }

    private Vector3 FindAimPoint(Vector3 direction)
    {
        Vector3 fallback = bulletSpawn.position + direction * rayDistance;
        Ray ray = new Ray(bulletSpawn.position, direction);

        RaycastHit[] hits = Physics.RaycastAll(
            ray,
            rayDistance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            if (hit.transform.IsChildOf(transform.root))
                continue;

            return hit.point;
        }

        return fallback;
    }

    private IEnumerator Reload()
    {
        if (isReloading)
            yield break;

        isReloading = true;
        canShoot = false;

        if (audioSource != null && reloadSound != null)
            audioSource.PlayOneShot(reloadSound);

        yield return new WaitForSeconds(reloadTime);

        currentAmmo = magazineSize;
        isReloading = false;
        canShoot = true;
    }

    private IEnumerator FireCooldown()
    {
        yield return new WaitForSeconds(fireRate);
        canShoot = true;
    }
}
