
using UnityEngine;
using System.Collections;

public class EnemyWeapon : MonoBehaviour
{
    [Header("Weapon Settings")]
    public float damage = 10f;
    public float fireRate = 0.5f;
    public int magazineSize = 30;
    public float reloadTime = 2f;

    [Header("Bullet Spread")]
    [Range(0f, 15f)]
    public float normalBulletSpread = 2f;

    [Header("Bullet Count")]
    [Min(1)]
    public int bulletsPerShot = 1;

    [Header("Bullet")]
    public Transform bulletSpawn;
    public GameObject bulletPrefab;
    public float rayDistance = 100f;

    [Header("Particles")]
    public ParticleSystem muzzleFlash;

    [Header("Sound")]
    public AudioSource audioSource;
    public AudioClip shootSound;
    public AudioClip reloadSound;

    [Header("Target")]
    public Transform player;
    public Transform playerAimPoint;

    bool canShoot = true;
    bool isReloading = false;

    int currentAmmo;

    private void OnEnable()
    {
        currentAmmo = magazineSize;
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

        shoot();
    }

    void shoot()
    {
        if (player == null || bulletSpawn == null || bulletPrefab == null)
            return;

        currentAmmo--;

        if (audioSource != null && shootSound != null)
            audioSource.PlayOneShot(shootSound);

        if (muzzleFlash != null)
            muzzleFlash.Play();

        for (int i = 0; i < bulletsPerShot; i++)
        {
            Vector3 targetPosition = playerAimPoint != null
                ? playerAimPoint.position
                : player.position + Vector3.up * 1.2f;

            Vector3 direction =
                (targetPosition - bulletSpawn.position).normalized;

            Vector2 randomSpread = Random.insideUnitCircle *
                Mathf.Tan(normalBulletSpread * Mathf.Deg2Rad);

            Vector3 spreadDirection = (
                direction +
                bulletSpawn.right * randomSpread.x +
                bulletSpawn.up * randomSpread.y
            ).normalized;

            Ray ray = new Ray(bulletSpawn.position, spreadDirection);

            Vector3 targetPoint =
                ray.origin + ray.direction * rayDistance;

            if (Physics.Raycast(ray, out RaycastHit hit, rayDistance))
            {
                targetPoint = hit.point;
            }

            GameObject newBullet = Instantiate(
                bulletPrefab,
                bulletSpawn.position,
                Quaternion.LookRotation(targetPoint - bulletSpawn.position)
            );

            Bullet bulletScript = newBullet.GetComponent<Bullet>();

            if (bulletScript != null)
            {
                bulletScript.Initialize(targetPoint, damage);
            }
        }

        canShoot = false;
        StartCoroutine(ShootGun());
    }

    IEnumerator Reload()
    {
        isReloading = true;
        canShoot = false;

        if (audioSource != null && reloadSound != null)
            audioSource.PlayOneShot(reloadSound);

        yield return new WaitForSeconds(reloadTime);

        currentAmmo = magazineSize;

        isReloading = false;
        canShoot = true;
    }

    IEnumerator ShootGun()
    {
        yield return new WaitForSeconds(fireRate);
        canShoot = true;
    }
}
