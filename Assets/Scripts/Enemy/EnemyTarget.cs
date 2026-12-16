using UnityEngine;

/// <summary>
/// Stellt ein eindeutiges Zielobjekt für Ally-Befehle und Waffen bereit.
/// Dieses Script gehört auf das Hauptobjekt des Gegners.
/// </summary>
[DisallowMultipleComponent]
public class EnemyTarget : MonoBehaviour
{
    [Header("Target Settings")]
    [Tooltip("Punkt, auf den gezielt wird (z. B. Brust). Ohne Angabe wird der Pivot des Gegners verwendet.")]
    public Transform aimPoint;

    /// <summary>true, solange der Gegner tot ist (bis zum Respawn).</summary>
    public bool IsDead { get; private set; }

    /// <summary>Zielpunkt für Sichtprüfungen und Schüsse.</summary>
    public Transform GetAimPoint()
    {
        return aimPoint != null ? aimPoint : transform;
    }

    /// <summary>Wird vom Enemy beim Tod aufgerufen.</summary>
    public void MarkDead()
    {
        IsDead = true;
    }

    /// <summary>Wird beim Respawn aufgerufen.</summary>
    public void ResetTarget()
    {
        IsDead = false;
    }
}