using UnityEngine;

/// <summary>
/// Stellt ein eindeutiges Zielobjekt für Ally-Befehle und Waffen bereit.
/// Dieses Script gehört auf das Hauptobjekt des Gegners.
/// </summary>
[DisallowMultipleComponent]
public class EnemyTarget : MonoBehaviour
{
    [Header("Target Settings")]
    public Transform aimPoint;

    public bool isDead { get; private set; }

    public Transform GetAimPoint()
    {
        return aimPoint != null ? aimPoint : transform;
    }

    public void MarkDead()
    {
        isDead = true;
    }

    /// <summary>Wird beim Respawn aufgerufen.</summary>
    public void ResetTarget()
    {
        isDead = false;
    }
}
