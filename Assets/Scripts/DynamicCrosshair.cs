
using UnityEngine;

public class DynamicCrosshair : MonoBehaviour
{
    public RectTransform top;
    public RectTransform bottom;
    public RectTransform left;
    public RectTransform right;

    public float currentSpread = 10f;
    public float targetSpread = 10f;

    public float smoothSpeed = 10f;

    void Update()
    {
        currentSpread = Mathf.Lerp(
            currentSpread,
            targetSpread,
            Time.deltaTime * smoothSpeed
        );

        top.anchoredPosition =
            new Vector2(0, currentSpread);

        bottom.anchoredPosition =
            new Vector2(0, -currentSpread);

        left.anchoredPosition =
            new Vector2(-currentSpread, 0);

        right.anchoredPosition =
            new Vector2(currentSpread, 0);
    }

    public void SetSpread(float spread)
    {
        targetSpread = spread;
    }
}
