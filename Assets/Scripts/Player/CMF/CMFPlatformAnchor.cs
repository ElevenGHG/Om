using UnityEngine;

/// <summary>
/// Hält einen Punkt an einem (möglicherweise bewegten oder rotierenden) Objekt fest.
///
/// Benutzt von CMFGrappling und CMFSwinging: Trifft das Seil eine bewegte Plattform, wandert der
/// Ankerpunkt mit der Plattform mit. Funktioniert mit jedem Objekt, das sich bewegt
/// (CMFMovingPlatform, Animator, eigene Scripts, Physik), denn es merkt sich nur die Position
/// relativ zum getroffenen Collider-Transform.
/// </summary>
public struct CMFPlatformAnchor
{
    private Transform target;
    private Vector3 localPoint;
    private Vector3 fallbackWorldPoint;

    /// <summary>Erstellt einen Anker. Ohne Collider (null) bleibt der Punkt fest in der Welt.</summary>
    public static CMFPlatformAnchor Create(Collider collider, Vector3 worldPoint)
    {
        CMFPlatformAnchor anchor = new CMFPlatformAnchor();
        anchor.fallbackWorldPoint = worldPoint;

        if (collider != null)
        {
            anchor.target = collider.transform;
            anchor.localPoint = collider.transform.InverseTransformPoint(worldPoint);
        }

        return anchor;
    }

    /// <summary>Aktuelle Weltposition des Ankerpunkts.</summary>
    public Vector3 WorldPoint
    {
        get { return target != null ? target.TransformPoint(localPoint) : fallbackWorldPoint; }
    }
}