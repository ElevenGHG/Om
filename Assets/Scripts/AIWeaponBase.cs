using System.Collections;
using UnityEngine;

/// <summary>
/// Gemeinsame Basis für KI-Waffen (Ally und Enemy): Munition, Nachladen,
/// Feuerrate, Streuung und Projektil-Erzeugung.
/// Abgeleitete Klassen liefern nur den Zielpunkt, den Schützentyp und den Besitzer.
/// </summary>
public abstract class AIWeaponBase : MonoBehaviour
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

    private Transform owner;
    private int currentAmmo;
    private bool canShoot = true;
    private bool isReloading;

    /// <summary>Wer schießt? Bestimmt, wen die Projektile treffen dürfen.</summary>
    protected abstract Shooter ShooterType { get; }

    /// <summary>
    /// Liefert die Position, auf die gezielt werden soll, und das zugehörige Ziel-Objekt.
    /// false = kein gültiges Ziel.
    /// </summary>
    protected abstract bool TryGetAimPosition(out Vector3 aimPosition, out Transform aimTarget);

    /// <summary>Besitzer der Waffe. Dessen Collider werden von Projektilen ignoriert.</summary>
    protected virtual Transform ResolveOwner()
    {
        return transform.root;
    }

    protected virtual void Awake()
    {
        owner = ResolveOwner();
    }

    protected virtual void OnEnable()
    {
        // Frischer Zustand, z. B. nach dem Respawn eines Gegners.
        currentAmmo = magazineSize;
        canShoot = true;
        isReloading = false;
    }

    protected virtual void OnDisable()
    {
        // Coroutinen laufen auf deaktivierten Komponenten weiter. Daher explizit stoppen,
        // sonst verändern alte Nachlade-/Cooldown-Routinen den Zustand nach dem Respawn.
        StopAllCoroutines();
    }

    /// <summary>
    /// Versucht einen Schuss abzugeben. Beachtet Feuerrate, Munition und Nachladen.
    /// Bei leerem Magazin wird automatisch nachgeladen.
    /// </summary>
    /// <returns>true, wenn tatsächlich geschossen wurde.</returns>
    public bool TryShoot()
    {
        if (!canShoot || isReloading)
            return false;

        if (currentAmmo <= 0)
        {
            StartCoroutine(Reload());
            return false;
        }

        if (bulletSpawn == null || bulletPrefab == null)
            return false;

        if (!TryGetAimPosition(out Vector3 aimPosition, out Transform aimTarget))
            return false;

        // Nicht durch Wände schießen.
        if (!HasClearLineOfFire(aimPosition, aimTarget))
            return false;

        Fire(aimPosition);
        return true;
    }

    /// <summary>
    /// true, wenn von der Mündung aus eine freie Schusslinie zum aktuellen Ziel besteht.
    /// Prüft die echten Collider und ist damit unabhängig von den Sicht-Layer-Masks der KI.
    /// </summary>
    public bool HasClearShot()
    {
        if (bulletSpawn == null)
            return false;

        if (!TryGetAimPosition(out Vector3 aimPosition, out Transform aimTarget))
            return false;

        return HasClearLineOfFire(aimPosition, aimTarget);
    }

    private bool HasClearLineOfFire(Vector3 aimPosition, Transform aimTarget)
    {
        Vector3 origin = bulletSpawn.position;
        Vector3 toAim = aimPosition - origin;
        float distance = toAim.magnitude;

        if (distance <= 0.01f)
            return true;

        // Nächster Treffer auf der Schusslinie (Besitzer und Verbündete werden ignoriert).
        if (!ShotUtility.Raycast(origin, toAim / distance, distance, owner, ShooterType, out RaycastHit hit))
            return true;

        // Frei, wenn zuerst das Ziel selbst oder ein anderer Charakter getroffen wird.
        // Alles andere (Wand, Kiste, ...) blockiert den Schuss.
        Collider hitCollider = hit.collider;

        bool hitsTarget = aimTarget != null && hitCollider.transform.IsChildOf(aimTarget);

        return hitsTarget || ShotUtility.IsCharacter(hitCollider);
    }

    private void Fire(Vector3 aimPosition)
    {
        currentAmmo--;
        PlayShotEffects();

        Vector3 origin = bulletSpawn.position;
        Vector3 baseDirection = aimPosition - origin;

        // Schutz gegen Zielpunkt direkt an der Mündung (sonst Null-Vektor).
        if (baseDirection.sqrMagnitude < 0.0001f)
            baseDirection = bulletSpawn.forward;

        baseDirection.Normalize();

        for (int i = 0; i < bulletsPerShot; i++)
            SpawnBullet(origin, ApplySpread(baseDirection));

        canShoot = false;
        StartCoroutine(FireCooldown());
    }

    private void SpawnBullet(Vector3 origin, Vector3 direction)
    {
        // Das Projektil fliegt bis zum ersten Treffer. Besitzer und Verbündete werden ignoriert.
        Vector3 impactPoint = origin + direction * rayDistance;

        if (ShotUtility.Raycast(origin, direction, rayDistance, owner, ShooterType, out RaycastHit hit))
            impactPoint = hit.point;

        Vector3 flightDirection = impactPoint - origin;
        Quaternion rotation = flightDirection.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(flightDirection)
            : Quaternion.LookRotation(direction);

        GameObject bulletObject = Instantiate(bulletPrefab, origin, rotation);

        if (bulletObject.TryGetComponent(out Bullet bullet))
        {
            bullet.Initialize(impactPoint, damage, owner, ShooterType);
        }
        else
        {
            Debug.LogError($"{name}: Das Bullet-Prefab besitzt kein Bullet-Script!", this);
            Destroy(bulletObject);
        }
    }

    /// <summary>
    /// Streut die Richtung in einem Kegel um die Zielrichtung.
    /// Die Abweichung wird relativ zur Schussrichtung berechnet (nicht zur Waffen-Ausrichtung).
    /// </summary>
    private Vector3 ApplySpread(Vector3 direction)
    {
        Vector2 spread = Random.insideUnitCircle *
                         Mathf.Tan(normalBulletSpread * Mathf.Deg2Rad);

        Quaternion aimRotation = Quaternion.LookRotation(direction);
        return (direction + aimRotation * new Vector3(spread.x, spread.y, 0f)).normalized;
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