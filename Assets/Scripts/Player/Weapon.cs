using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Spieler-Waffe: Schießen, Nachladen, Zielen (FOV), Streuung abhängig von
/// Bewegung und Anzeige über das dynamische Fadenkreuz.
/// </summary>
public class Weapon : MonoBehaviour
{
    // Beim Zielen wird die Bewegungsstreuung (Schuss und Fadenkreuz) halbiert.
    private const float AimingSpreadMultiplier = 0.5f;

    [Header("Weapon Settings")]
    [Min(0f)] public float damage = 10f;
    [Min(0.01f)] public float fireRate = 0.5f;
    [Min(1)] public int magazineSize = 30;
    [Min(0f)] public float reloadTime = 2f;
    public bool holdToShoot = true;

    [Header("Aim Settings")]
    public Camera playerCamera;
    public float normalFOV = 60f;
    public float aimingFOV = 40f;
    public float aimSpeed = 10f;

    [Header("Bullet Spread")]
    [Range(0f, 15f)] public float normalBulletSpread = 2f;
    [Range(0f, 15f)] public float aimingBulletSpread = 0.3f;

    [Header("Movement Accuracy")]
    [Range(0f, 15f)] public float standingSpread = 0f;
    [Range(0f, 15f)] public float walkingSpread = 2f;
    [Range(0f, 15f)] public float sprintingSpread = 5f;
    [Range(0f, 15f)] public float jumpingSpread = 7f;

    [Header("Crosshair Movement Spread")]
    public float standingCrosshairSpread = 5f;
    public float walkingCrosshairSpread = 10f;
    public float sprintingCrosshairSpread = 18f;
    public float jumpingCrosshairSpread = 25f;

    [Header("Movement Detection")]
    public KeyCode sprintKey = KeyCode.LeftShift;
    public float movementThreshold = 0.1f;

    [Header("Bullet Count")]
    [Min(1)] public int bulletsPerShot = 1;

    [Header("UI")]
    public TextMeshProUGUI ammoText;
    public DynamicCrosshair crosshair;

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

    private PlayerLife playerLife;
    private CMF.AdvancedWalkerController walkerController;
    private Transform owner;

    private float currentMovementSpread;
    private float currentCrosshairSpread;
    private int currentAmmo;

    private bool canShoot = true;
    private bool isReloading;
    private bool isAiming;
    private bool isSetupValid;

    private void Awake()
    {
        // Das Magazin wird nur einmal gefüllt. Würde OnEnable es füllen, ließe sich
        // durch Waffenwechsel jederzeit sofort "nachladen".
        currentAmmo = magazineSize;

        // Einmal cachen statt jeden Frame per GetComponentInParent zu suchen.
        playerLife = GetComponentInParent<PlayerLife>(true);
        walkerController = GetComponentInParent<CMF.AdvancedWalkerController>(true);
        owner = ShotUtility.ResolveOwner<PlayerLife>(this);
    }

    private void OnEnable()
    {
        // Beim Deaktivieren (Waffenwechsel) werden Coroutinen gestoppt. Ohne Reset
        // bliebe die Waffe nach einem Wechsel mitten im Nachladen für immer gesperrt.
        isReloading = false;
        canShoot = true;

        if (playerCamera == null)
            playerCamera = Camera.main;

        if (crosshair == null)
            crosshair = FindFirstObjectByType<DynamicCrosshair>();

        isSetupValid = ValidateSetup();

        UpdateAmmoText();

        if (playerCamera != null)
            playerCamera.fieldOfView = normalFOV;
    }

    private void Update()
    {
        // Bei Game Over läuft Update weiter (Time.timeScale = 0 stoppt nur die Zeit).
        if (playerLife != null && playerLife.IsDead)
            return;

        isAiming = Input.GetMouseButton(1);

        UpdateMovementAccuracy();
        UpdateFieldOfView();
        HandleShootAndReloadInput();
    }

    /// <summary>Prüft einmalig die nötigen Referenzen, statt bei jedem Schuss Fehler zu loggen.</summary>
    private bool ValidateSetup()
    {
        bool valid = true;

        if (playerCamera == null)
        {
            Debug.LogError("Weapon: Player Camera fehlt!", this);
            valid = false;
        }

        if (bulletSpawn == null)
        {
            Debug.LogError("Weapon: Bullet Spawn fehlt!", this);
            valid = false;
        }

        if (bulletPrefab == null)
        {
            Debug.LogError("Weapon: Bullet Prefab fehlt!", this);
            valid = false;
        }
        else if (bulletPrefab.GetComponent<Bullet>() == null)
        {
            Debug.LogError("Weapon: Das Bullet-Prefab besitzt kein Bullet-Script!", this);
            valid = false;
        }

        return valid;
    }

    private void HandleShootAndReloadInput()
    {
        if (isReloading)
            return;

        // Nachladen per Taste oder automatisch bei leerem Magazin.
        bool reloadRequested = Input.GetKeyDown(KeyCode.R) && currentAmmo < magazineSize;

        if (reloadRequested || currentAmmo <= 0)
        {
            StartCoroutine(Reload());
            return;
        }

        bool shootInput = holdToShoot
            ? Input.GetMouseButton(0)
            : Input.GetMouseButtonDown(0);

        if (shootInput && canShoot && isSetupValid)
            Shoot();
    }

    private void UpdateFieldOfView()
    {
        if (playerCamera == null)
            return;

        float targetFOV = isAiming ? aimingFOV : normalFOV;

        playerCamera.fieldOfView = Mathf.Lerp(
            playerCamera.fieldOfView,
            targetFOV,
            aimSpeed * Time.deltaTime);
    }

    /// <summary>
    /// Bestimmt Schuss- und Fadenkreuz-Streuung anhand des Bewegungszustands
    /// (Luft > Sprinten > Gehen > Stehen).
    /// </summary>
    private void UpdateMovementAccuracy()
    {
        if (walkerController == null)
            return;

        bool isGrounded = walkerController.IsGrounded();
        bool isMoving = walkerController.GetMovementVelocity().magnitude > movementThreshold;
        bool isSprinting = Input.GetKey(sprintKey);

        if (!isGrounded)
        {
            currentMovementSpread = jumpingSpread;
            currentCrosshairSpread = jumpingCrosshairSpread;
        }
        else if (isSprinting && isMoving)
        {
            currentMovementSpread = sprintingSpread;
            currentCrosshairSpread = sprintingCrosshairSpread;
        }
        else if (isMoving)
        {
            currentMovementSpread = walkingSpread;
            currentCrosshairSpread = walkingCrosshairSpread;
        }
        else
        {
            currentMovementSpread = standingSpread;
            currentCrosshairSpread = standingCrosshairSpread;
        }

        if (isAiming)
        {
            currentMovementSpread *= AimingSpreadMultiplier;
            currentCrosshairSpread *= AimingSpreadMultiplier;
        }

        if (crosshair != null)
            crosshair.SetSpread(currentCrosshairSpread);
    }

    private void Shoot()
    {
        currentAmmo--;
        UpdateAmmoText();

        if (audioSource != null && shootSound != null)
            audioSource.PlayOneShot(shootSound);

        if (muzzleFlash != null)
            muzzleFlash.Play();

        float totalSpread =
            (isAiming ? aimingBulletSpread : normalBulletSpread)
            + currentMovementSpread;

        for (int i = 0; i < bulletsPerShot; i++)
            FireBullet(totalSpread);

        canShoot = false;
        StartCoroutine(ShootCooldown());
    }

    /// <summary>
    /// Zielt von der Bildschirmmitte aus (Fadenkreuz) und lässt das Projektil
    /// von der Mündung zum getroffenen Punkt fliegen.
    /// </summary>
    private void FireBullet(float spreadAngle)
    {
        Transform cameraTransform = playerCamera.transform;
        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        Vector2 randomSpread = Random.insideUnitCircle *
                               Mathf.Tan(spreadAngle * Mathf.Deg2Rad);

        Vector3 direction = (
            ray.direction +
            cameraTransform.right * randomSpread.x +
            cameraTransform.up * randomSpread.y
        ).normalized;

        // Standard-Zielpunkt, falls nichts getroffen wird.
        Vector3 targetPoint = ray.origin + direction * rayDistance;

        // Eigener Körper und Allies werden ignoriert.
        if (ShotUtility.Raycast(ray.origin, direction, rayDistance, owner, Shooter.Player, out RaycastHit hit))
            targetPoint = hit.point;

        Vector3 bulletDirection = targetPoint - bulletSpawn.position;

        // Zielpunkt direkt an der Mündung: Blickrichtung der Kamera verwenden.
        if (bulletDirection.sqrMagnitude < 0.001f)
            bulletDirection = direction;

        GameObject bulletObject = Instantiate(
            bulletPrefab,
            bulletSpawn.position,
            Quaternion.LookRotation(bulletDirection));

        if (bulletObject.TryGetComponent(out Bullet bullet))
        {
            bullet.Initialize(targetPoint, damage, owner, Shooter.Player);
        }
        else
        {
            Debug.LogError("Weapon: Das Bullet-Prefab besitzt kein Bullet-Script!", this);
            Destroy(bulletObject);
        }
    }

    private void UpdateAmmoText()
    {
        if (ammoText != null)
            ammoText.text = currentAmmo + " / " + magazineSize;
    }

    private IEnumerator Reload()
    {
        isReloading = true;
        canShoot = false;

        if (audioSource != null && reloadSound != null)
            audioSource.PlayOneShot(reloadSound);

        yield return new WaitForSeconds(reloadTime);

        currentAmmo = magazineSize;
        UpdateAmmoText();

        isReloading = false;
        canShoot = true;
    }

    private IEnumerator ShootCooldown()
    {
        yield return new WaitForSeconds(fireRate);
        canShoot = true;
    }
}