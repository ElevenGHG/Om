using UnityEngine;

/// <summary>
/// Fadenkreuz, dessen vier Balken sich je nach Streuung auseinander- und zusammenbewegen.
/// Die Streuung setzt die Waffe über SetSpread().
/// </summary>
public class DynamicCrosshair : MonoBehaviour
{
    [Header("Crosshair Parts")]
    public RectTransform top;
    public RectTransform bottom;
    public RectTransform left;
    public RectTransform right;

    [Header("Spread")]
    public float currentSpread = 10f;
    public float targetSpread = 10f;

    [Min(0f)] public float smoothSpeed = 10f;

    private void Update()
    {
        // Clamp01: Bei sehr großem deltaTime (Lag-Spike) darf der Lerp nicht über das Ziel hinausschießen.
        currentSpread = Mathf.Lerp(
            currentSpread,
            targetSpread,
            Mathf.Clamp01(Time.deltaTime * smoothSpeed));

        SetOffset(top, 0f, currentSpread);
        SetOffset(bottom, 0f, -currentSpread);
        SetOffset(left, -currentSpread, 0f);
        SetOffset(right, currentSpread, 0f);
    }

    /// <summary>Setzt die gewünschte Streuung. Das Fadenkreuz bewegt sich weich dorthin.</summary>
    public void SetSpread(float spread)
    {
        targetSpread = spread;
    }

    private static void SetOffset(RectTransform part, float x, float y)
    {
        if (part != null)
            part.anchoredPosition = new Vector2(x, y);
    }
}