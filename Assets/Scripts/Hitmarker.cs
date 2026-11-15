
using UnityEngine;
using System.Collections;

public class Hitmarker : MonoBehaviour
{
    public CanvasGroup canvasGroup;

    public float showDuration = 0.15f;
    public float fadeDuration = 0.15f;

    private Coroutine hitCoroutine;

    void Start()
    {
        canvasGroup.alpha = 0f;
    }

    public void ShowHitmarker()
    {
        if (hitCoroutine != null)
            StopCoroutine(hitCoroutine);

        hitCoroutine = StartCoroutine(HitAnimation());
    }

    IEnumerator HitAnimation()
    {
        canvasGroup.alpha = 1f;

        yield return new WaitForSeconds(showDuration);

        float timer = 0f;

        while (timer < fadeDuration)
        {
            timer += Time.deltaTime;

            canvasGroup.alpha =
                Mathf.Lerp(1f, 0f, timer / fadeDuration);

            yield return null;
        }

        canvasGroup.alpha = 0f;
        hitCoroutine = null;
    }
}
