using UnityEngine;

/// <summary>
/// Waffe eines Gegners. Greift das gesetzte Ziel oder ersatzweise den Spieler an.
/// Munition, Nachladen und Projektile übernimmt AIWeaponBase.
/// </summary>
public class EnemyWeapon : AIWeaponBase
{
    // Zielhöhe über dem Pivot, falls kein eigener AimPoint gesetzt ist.
    private const float DefaultAimHeight = 1.2f;

    [Header("Target")]
    public Transform player;
    public Transform playerAimPoint;
    public Transform target;

    protected override Shooter ShooterType => Shooter.Enemy;

    protected override Transform ResolveOwner()
    {
        return ShotUtility.ResolveOwner<Enemy>(this);
    }

    /// <summary>Setzt das aktuelle Ziel (null = Standardziel Spieler).</summary>
    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
    }

    protected override bool TryGetAimPosition(out Vector3 aimPosition, out Transform aimTarget)
    {
        Transform currentTarget = target != null ? target : player;

        if (currentTarget == null)
        {
            aimPosition = default;
            aimTarget = null;
            return false;
        }

        aimPosition = GetTargetPosition(currentTarget);
        aimTarget = currentTarget;
        return true;
    }

    private Vector3 GetTargetPosition(Transform currentTarget)
    {
        // Allies haben einen eigenen AimPoint.
        if (currentTarget.TryGetComponent(out Ally ally))
            return ally.GetAimPoint().position;

        // Für den Spieler kann ein eigener AimPoint im Inspector gesetzt werden.
        if (currentTarget == player && playerAimPoint != null)
            return playerAimPoint.position;

        return currentTarget.position + Vector3.up * DefaultAimHeight;
    }
}