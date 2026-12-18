using UnityEngine;

/// <summary>
/// Wer hat den Schuss abgegeben? Davon hängt ab, wer getroffen werden darf
/// und ob ein Hitmarker angezeigt wird.
/// </summary>
public enum Shooter
{
    Player,
    Ally,
    Enemy
}

/// <summary>
/// Gemeinsame Hilfsfunktionen für Schüsse: Besitzer-Ermittlung,
/// Friendly-Fire-Regeln und Raycasts, die den Schützen selbst ignorieren.
/// </summary>
public static class ShotUtility
{
    /// <summary>
    /// false: Spieler und Allies verletzen sich nicht gegenseitig und
    /// Gegner treffen sich nicht untereinander (Projektile fliegen durch Verbündete).
    /// Auf true setzen, um Friendly Fire zu erlauben.
    /// </summary>
    public static readonly bool FriendlyFire = false;

    // Wiederverwendeter Puffer, damit pro Schuss keine Arrays allokiert werden.
    private static readonly RaycastHit[] raycastBuffer = new RaycastHit[32];

    /// <summary>
    /// Ermittelt das Objekt, dem eine Waffe gehört. Dessen gesamte Hierarchie zählt als
    /// "eigener Körper" und wird von Projektilen ignoriert.
    /// Normalfall: Das Root-Objekt. Dort können Collider und Komponenten an verschiedenen
    /// Stellen liegen (z. B. Capsule am Root, PlayerLife an einem Kind-Objekt).
    /// Ausnahme: Liegen mehrere Charaktere unter einem gemeinsamen Ordner-Objekt, würde das Root
    /// alle Geschwister ignorieren. Dann zählt nur das Objekt mit der Komponente vom Typ T.
    /// </summary>
    public static Transform ResolveOwner<T>(Component component) where T : Component
    {
        Transform root = component.transform.root;
        T nearest = component.GetComponentInParent<T>(true);

        if (nearest == null)
            return root;

        return CountCharacters(root) > 1 ? nearest.transform : root;
    }

    /// <summary>Anzahl der Spieler, Allies und Gegner unterhalb eines Objekts.</summary>
    private static int CountCharacters(Transform root)
    {
        return root.GetComponentsInChildren<PlayerLife>(true).Length
             + root.GetComponentsInChildren<Ally>(true).Length
             + root.GetComponentsInChildren<Enemy>(true).Length;
    }

    /// <summary>
    /// Gibt true zurück, wenn der Collider zum selben Team wie der Schütze gehört
    /// und deshalb nicht getroffen werden soll.
    /// </summary>
    public static bool IsFriendly(Collider collider, Shooter shooter)
    {
        if (FriendlyFire || collider == null)
            return false;

        // Gegner dürfen nur Spieler und Allies treffen.
        if (shooter == Shooter.Enemy)
            return collider.GetComponentInParent<Enemy>() != null;

        // Spieler und Allies dürfen nur Gegner treffen.
        return collider.GetComponentInParent<PlayerLife>() != null
            || collider.GetComponentInParent<AllyLife>() != null;
    }

    /// <summary>true, wenn der Collider zu einem Spieler, Ally oder Gegner gehört.</summary>
    public static bool IsCharacter(Collider collider)
    {
        return collider.GetComponentInParent<PlayerLife>() != null
            || collider.GetComponentInParent<AllyLife>() != null
            || collider.GetComponentInParent<Enemy>() != null;
    }

    /// <summary>
    /// Raycast, der den Besitzer (inkl. Child-Collider) und befreundete Ziele ignoriert.
    /// Liefert den nächstgelegenen gültigen Treffer.
    /// </summary>
    public static bool Raycast(
        Vector3 origin,
        Vector3 direction,
        float distance,
        Transform owner,
        Shooter shooter,
        out RaycastHit nearestHit,
        int layerMask = Physics.DefaultRaycastLayers)
    {
        int count = Physics.RaycastNonAlloc(
            origin,
            direction,
            raycastBuffer,
            distance,
            layerMask,
            QueryTriggerInteraction.Ignore);

        nearestHit = default;
        float nearestDistance = float.PositiveInfinity;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            RaycastHit candidate = raycastBuffer[i];

            // Günstige Prüfung zuerst, teure Komponenten-Suche zuletzt.
            if (candidate.distance >= nearestDistance)
                continue;

            Collider candidateCollider = candidate.collider;

            if (owner != null && candidateCollider.transform.IsChildOf(owner))
                continue;

            if (IsFriendly(candidateCollider, shooter))
                continue;

            nearestDistance = candidate.distance;
            nearestHit = candidate;
            found = true;
        }

        return found;
    }
}