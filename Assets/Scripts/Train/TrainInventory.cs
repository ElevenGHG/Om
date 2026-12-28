
using System.Collections;
using UnityEngine;
using CMF;

public class TrainInventory : MonoBehaviour
{
    public int coal = 0;
    public float coalBurnTime = 5f;

    public bool BoostMode = false;

    private Coroutine burningCoroutine;
    private CMFMovingPlatform movingPlatform;

    void Start()
    {
        movingPlatform = GetComponent<CMFMovingPlatform>();
    }

    public void AddCoal(int amount)
    {
        coal += amount;

        if (burningCoroutine == null && !BoostMode)
        {
            burningCoroutine = StartCoroutine(BurnCoal());
        }
    }

    IEnumerator BurnCoal()
    {
        while (coal > 0 && !BoostMode)
        {
            yield return new WaitForSeconds(coalBurnTime);

            if (coal > 0 && !BoostMode)
            {
                coal -= 1;
            }
        }

        burningCoroutine = null;
    }

    public void MinusCoal(int amount)
    {
        coal = Mathf.Max(0, coal - amount);
    }

    public void StartBoost()
    {
        if (coal < 20 || BoostMode)
            return;

        coal -= 20;
        BoostMode = true;

        StartCoroutine(BoostTimer());
    }

    IEnumerator BoostTimer()
    {
        yield return new WaitForSeconds(20f);

        BoostMode = false;

        if (movingPlatform != null)
            movingPlatform.speed = 2f;

        if (coal > 0 && burningCoroutine == null)
        {
            burningCoroutine = StartCoroutine(BurnCoal());
        }
    }
}
