
using System.Collections;
using UnityEngine;
using TMPro;

public class Weapon : MonoBehaviour
{
    [Header("Weapon Settings")]
    public float damage = 10f;
    public float fireRate = 0.5f;
    public int magazineSize = 30;
    public float reloadTime = 2f;

    [Header("Aim Settings")]
    public Camera playerCamera;
    public float normalFOV = 60f;
    public float aimingFOV = 40f;
    public float aimSpeed = 10f;

    [Header("UI")]
    public TextMeshProUGUI ammoText;
    public DynamicCrosshair crosshair;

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

    bool canShoot = true;
    bool isReloading = false;
    bool isAiming = false;

    int currentAmmo;

    private void Start()
    {
        currentAmmo = magazineSize;
        updateAmmoText();

        if (playerCamera == null)
            playerCamera = Camera.main;

        if (playerCamera != null)
            playerCamera.fieldOfView = normalFOV;
    }

    private void Update()
    {
        isAiming = Input.GetMouseButton(1);

        if (playerCamera != null)
        {
            float targetFOV = isAiming ? aimingFOV : normalFOV;

            crosshair.SetSpread(isAiming ? 15f : 25f);

            playerCamera.fieldOfView = Mathf.Lerp(
                playerCamera.fieldOfView,
                targetFOV,
                aimSpeed * Time.deltaTime
            );
        }

        if (Input.GetMouseButton(0) &&
            currentAmmo > 0 &&
            canShoot &&
            !isReloading)
        {
            shoot();
        }

        else if (Input.GetKeyDown(KeyCode.R) &&
                 currentAmmo < magazineSize &&
                 !isReloading)
        {
            StartCoroutine(Reload());
        }

        else if (currentAmmo <= 0 && !isReloading)
        {
            StartCoroutine(Reload());
        }
    }

    void shoot()
    {
        currentAmmo--;
        updateAmmoText();

        audioSource.PlayOneShot(shootSound);

        if (muzzleFlash != null)
            muzzleFlash.Play();

        // Raycast von der Kamera durch das Crosshair
        Ray ray = playerCamera.ViewportPointToRay(
            new Vector3(0.5f, 0.5f, 0f)
        );

        Vector3 targetPoint = ray.origin + ray.direction * rayDistance;

        if (Physics.Raycast(ray, out RaycastHit hit, rayDistance))
        {
            targetPoint = hit.point;
        }

        // Bullet am Waffenlauf erzeugen
        GameObject newBullet = Instantiate(
            bulletPrefab,
            bulletSpawn.position,
            Quaternion.LookRotation(targetPoint - bulletSpawn.position)
        );

        // Zielpunkt und Schaden übergeben
        Bullet bulletScript = newBullet.GetComponent<Bullet>();

        if (bulletScript != null)
        {
            bulletScript.Initialize(targetPoint, damage);
        }

        canShoot = false;
        StartCoroutine(ShootGun());
    }

    void updateAmmoText()
    {
        if (ammoText != null)
            ammoText.text = currentAmmo + " / " + magazineSize;
    }

    IEnumerator Reload()
    {
        isReloading = true;
        canShoot = false;

        audioSource.PlayOneShot(reloadSound);

        yield return new WaitForSeconds(reloadTime);

        currentAmmo = magazineSize;
        updateAmmoText();

        isReloading = false;
        canShoot = true;
    }

    IEnumerator ShootGun()
    {
        yield return new WaitForSeconds(fireRate);
        canShoot = true;
    }
}
