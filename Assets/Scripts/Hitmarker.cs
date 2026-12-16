using System.Collections;
using UnityEngine;

/// <summary>
/// Kurzes Aufblitzen und Ausblenden eines Treffer-Indikators im HUD.
/// </summary>
public class Hitmarker : MonoBehaviour
{
    [Header("References")]
    public CanvasGroup canvasGroup;

    [Header("Timing")]
    [Min(0f)] public float showDuration = 0.15f;
    [Min(0.01f)] public float fadeDuration = 0.15f;

    private Coroutine hitCoroutine;

    private void Awake()
    {
        // In Awake statt Start: Der Hitmarker ist unsichtbar, bevor ihn irgendein Script nutzt.
        if (canvasGroup != null)
            canvasGroup.alpha = 0f;
    }

    /// <summary>Zeigt den Hitmarker an. Ein laufender Effekt wird neu gestartet.</summary>
    public void ShowHitmarker()
    {
        if (canvasGroup == null || !isActiveAndEnabled)
            return;

        if (hitCoroutine != null)
            StopCoroutine(hitCoroutine);

        hitCoroutine = StartCoroutine(HitAnimation());
    }

    private IEnumerator HitAnimation()
    {
        canvasGroup.alpha = 1f;

        yield return new WaitForSeconds(showDuration);

        float timer = 0f;

        while (timer < fadeDuration)
        {
            timer += Time.deltaTime;
            canvasGroup.alpha = Mathf.Lerp(1f, 0f, timer / fadeDuration);
            yield return null;
        }

        canvasGroup.alpha = 0f;
        hitCoroutine = null;
    }
}