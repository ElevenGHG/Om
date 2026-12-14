
using System.Collections;
using TMPro;
using UnityEngine;

public class Weapon : MonoBehaviour
{
    [Header("Weapon Settings")]
    public float damage = 10f;
    public float fireRate = 0.5f;
    public int magazineSize = 30;
    public float reloadTime = 2f;
    public bool holdToShoot = true;

    [Header("Aim Settings")]
    public Camera playerCamera;
    public float normalFOV = 60f;
    public float aimingFOV = 40f;
    public float aimSpeed = 10f;
    public float crosshairSpread = 5f;
    public float crosshairAimingSpread = 1f;

    [Header("Bullet Spread")]
    [Range(0f, 15f)]
    public float normalBulletSpread = 2f;
    [Range(0f, 15f)]
    public float aimingBulletSpread = 0.3f;

    [Header("Movement Accuracy")]
    [Range(0f, 15f)]
    public float standingSpread = 0f;

    [Range(0f, 15f)]
    public float walkingSpread = 2f;

    [Range(0f, 15f)]
    public float sprintingSpread = 5f;

    [Range(0f, 15f)]
    public float jumpingSpread = 7f;

    [Header("Crosshair Movement Spread")]
    public float standingCrosshairSpread = 5f;
    public float walkingCrosshairSpread = 10f;
    public float sprintingCrosshairSpread = 18f;
    public float jumpingCrosshairSpread = 25f;

    [Header("Movement Detection")]
    public KeyCode sprintKey = KeyCode.LeftShift;
    public float movementThreshold = 0.1f;

    private float currentMovementSpread;
    private float currentCrosshairSpread;

    [Header("Bullet Count")]
    [Min(1)]
    public int bulletsPerShot = 1;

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

    private void OnEnable()
    {
        currentAmmo = magazineSize;

        // Player Camera automatisch finden
        if (playerCamera == null)
            playerCamera = Camera.main;

        // Crosshair automatisch finden
        if (crosshair == null)
            crosshair = FindFirstObjectByType<DynamicCrosshair>();

        updateAmmoText();

        if (playerCamera != null)
            playerCamera.fieldOfView = normalFOV;
    }

    private void Update()
    {
        isAiming = Input.GetMouseButton(1);

        UpdateMovementAccuracy();

        if (playerCamera != null)
        {
            float targetFOV = isAiming ? aimingFOV : normalFOV;

            playerCamera.fieldOfView = Mathf.Lerp(
                playerCamera.fieldOfView,
                targetFOV,
                aimSpeed * Time.deltaTime
            );
        }

        bool shootInput = holdToShoot ? Input.GetMouseButton(0) : Input.GetMouseButtonDown(0);

        if (shootInput && currentAmmo > 0 && canShoot && !isReloading)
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

    void UpdateMovementAccuracy()
    {
        CMF.AdvancedWalkerController controller =
            GetComponentInParent<CMF.AdvancedWalkerController>();

        if (controller == null)
            return;

        bool isGrounded = controller.IsGrounded();
        bool isMoving = controller.GetMovementVelocity().magnitude > movementThreshold;
        bool isSprinting = Input.GetKey(sprintKey);

        float targetBulletSpread;
        float targetCrosshairSpread;

        if (!isGrounded)
        {
            targetBulletSpread = jumpingSpread;
            targetCrosshairSpread = jumpingCrosshairSpread;
        }
        else if (isSprinting && isMoving)
        {
            targetBulletSpread = sprintingSpread;
            targetCrosshairSpread = sprintingCrosshairSpread;
        }
        else if (isMoving)
        {
            targetBulletSpread = walkingSpread;
            targetCrosshairSpread = walkingCrosshairSpread;
        }
        else
        {
            targetBulletSpread = standingSpread;
            targetCrosshairSpread = standingCrosshairSpread;
        }

        currentMovementSpread = targetBulletSpread;
        currentCrosshairSpread = targetCrosshairSpread;

        if (isAiming)
        {
            currentMovementSpread *= 0.5f;
            currentCrosshairSpread *= 0.5f;
        }

        if (crosshair != null)
            crosshair.SetSpread(currentCrosshairSpread);
    }


    void shoot()
    {
        if (playerCamera == null || bulletSpawn == null || bulletPrefab == null)
        {
            Debug.LogError("Weapon: Camera, BulletSpawn oder BulletPrefab fehlt!");
            return;
        }

        currentAmmo--;
        updateAmmoText();

        if (audioSource != null && shootSound != null)
            audioSource.PlayOneShot(shootSound);

        if (muzzleFlash != null)
            muzzleFlash.Play();

        // Spieler als Besitzer ermitteln.
        Transform playerOwner = transform.root;

        for (int i = 0; i < bulletsPerShot; i++)
        {
            Ray ray = playerCamera.ViewportPointToRay(
                new Vector3(0.5f, 0.5f, 0f)
            );

            // Spread berechnen.
            float currentSpread =
                (isAiming ? aimingBulletSpread : normalBulletSpread)
                + currentMovementSpread;

            Vector2 randomSpread = Random.insideUnitCircle *
                Mathf.Tan(currentSpread * Mathf.Deg2Rad);

            Vector3 spreadDirection = (
                ray.direction +
                playerCamera.transform.right * randomSpread.x +
                playerCamera.transform.up * randomSpread.y
            ).normalized;

            ray.direction = spreadDirection;

            // Standard-Zielpunkt.
            Vector3 targetPoint = ray.origin + ray.direction * rayDistance;

            // Alle Treffer suchen, damit der eigene Spieler ignoriert wird.
            RaycastHit[] hits = Physics.RaycastAll(
                ray,
                rayDistance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore
            );

            System.Array.Sort(
                hits,
                (a, b) => a.distance.CompareTo(b.distance)
            );

            foreach (RaycastHit hit in hits)
            {
                if (hit.transform.root == playerOwner)
                    continue;

                targetPoint = hit.point;
                break;
            }

            // Projektil erzeugen.
            Vector3 bulletDirection = targetPoint - bulletSpawn.position;

            if (bulletDirection.sqrMagnitude < 0.001f)
                bulletDirection = ray.direction;

            GameObject newBullet = Instantiate(
                bulletPrefab,
                bulletSpawn.position,
                Quaternion.LookRotation(bulletDirection)
            );

            Bullet bulletScript = newBullet.GetComponent<Bullet>();

            if (bulletScript != null)
            {
                bulletScript.Initialize(
                    targetPoint,
                    damage,
                    playerOwner
                );
            }
            else
            {
                Debug.LogError("Bullet-Prefab besitzt kein Bullet-Script!");
                Destroy(newBullet);
            }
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

        if (audioSource != null && reloadSound != null)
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
