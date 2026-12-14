using System.Collections;
using UnityEngine;

/// <summary>
/// Waffe eines Allies. Schießt auf das zugewiesene EnemyTarget.
/// </summary>
public class AllyWeapon : MonoBehaviour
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

    [Header("Runtime")]
    public bool allowShooting;

    private Transform target;
    private EnemyTarget enemyTarget;
    private int currentAmmo;
    private bool canShoot = true;
    private bool isReloading;
    private Coroutine fireCooldown;
    private Coroutine reloadRoutine;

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

    private void Update()
    {
        if (!IsTargetValid())
        {
            StopShooting();
            return;
        }

        if (allowShooting)
            Shoot();
    }

    private bool IsTargetValid()
    {
        if (target == null || !target.gameObject.activeInHierarchy)
            return false;

        return enemyTarget == null || !enemyTarget.isDead;
    }

    public void SetTarget(Transform newTarget)
    {
        if (target == newTarget)
            return;

        target = newTarget;
        enemyTarget = target != null
            ? target.GetComponent<EnemyTarget>()
            : null;

        if (target == null)
            StopShooting();
    }

    public void StopShooting()
    {
        allowShooting = false;
        target = null;
        enemyTarget = null;
    }

    public void Shoot()
    {
        if (!allowShooting || !IsTargetValid() || !canShoot || isReloading)
            return;

        if (currentAmmo <= 0)
        {
            reloadRoutine = StartCoroutine(Reload());
            return;
        }

        FireBullets();
    }

    private void FireBullets()
    {
        if (bulletSpawn == null || bulletPrefab == null || !IsTargetValid())
            return;

        Transform aimPoint = enemyTarget != null
            ? enemyTarget.GetAimPoint()
            : target;

        if (aimPoint == null)
            return;

        currentAmmo--;

        PlayShotEffects();

        for (int i = 0; i < bulletsPerShot; i++)
        {
            Vector3 direction = (aimPoint.position - bulletSpawn.position).normalized;
            Vector3 spreadDirection = ApplySpread(direction);

            Vector3 targetPoint = FindAimPoint(spreadDirection);

            GameObject bulletObject = Instantiate(
                bulletPrefab,
                bulletSpawn.position,
                Quaternion.LookRotation(targetPoint - bulletSpawn.position));

            Bullet bullet = bulletObject.GetComponent<Bullet>();
            if (bullet != null)
                bullet.Initialize(targetPoint, damage, transform.root);
        }

        canShoot = false;
        fireCooldown = StartCoroutine(FireCooldown());
    }

    private Vector3 ApplySpread(Vector3 direction)
    {
        Vector2 spread = Random.insideUnitCircle *
                         Mathf.Tan(normalBulletSpread * Mathf.Deg2Rad);

        return (direction +
                bulletSpawn.right * spread.x +
                bulletSpawn.up * spread.y).normalized;
    }

    /// <summary>
    /// Ermittelt den Punkt, bis zu dem das Projektil fliegen soll.
    /// Eigene Collider werden bei der Zielpunktsuche ignoriert.
    /// </summary>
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

    private void PlayShotEffects()
    {
        if (audioSource != null && shootSound != null)
            audioSource.PlayOneShot(shootSound);

        if (muzzleFlash != null)
            muzzleFlash.Play();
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
        reloadRoutine = null;
    }

    private IEnumerator FireCooldown()
    {
        yield return new WaitForSeconds(fireRate);
        canShoot = true;
        fireCooldown = null;
    }
}
