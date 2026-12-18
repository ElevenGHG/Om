using UnityEngine;

/// <summary>
/// Waffe eines Allies. Schießt auf das vom Ally zugewiesene EnemyTarget.
/// Munition, Nachladen und Projektile übernimmt AIWeaponBase.
/// Der Ally entscheidet selbst, wann geschossen wird (Ally ruft TryShoot() auf).
/// </summary>
public class AllyWeapon : AIWeaponBase
{
    private EnemyTarget target;

    protected override Shooter ShooterType => Shooter.Ally;

    protected override Transform ResolveOwner()
    {
        return ShotUtility.ResolveOwner<Ally>(this);
    }

    /// <summary>Setzt das aktuelle Ziel (null = kein Ziel).</summary>
    public void SetTarget(EnemyTarget newTarget)
    {
        target = newTarget;
    }

    /// <summary>Entfernt das Ziel, z. B. bei neuem Befehl oder Tod des Allies.</summary>
    public void ClearTarget()
    {
        target = null;
    }

    protected override bool TryGetAimPosition(out Vector3 aimPosition, out Transform aimTarget)
    {
        // Ziel zerstört, deaktiviert oder tot: nicht schießen.
        if (target == null || !target.gameObject.activeInHierarchy || target.IsDead)
        {
            aimPosition = default;
            aimTarget = null;
            return false;
        }

        aimPosition = target.GetAimPoint().position;
        aimTarget = target.transform;
        return true;
    }
}