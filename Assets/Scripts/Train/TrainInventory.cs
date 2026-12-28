using CMF;
using System.Collections;
using UnityEngine;

public class TrainInventory : MonoBehaviour
{
    public int coal = 0;
    public float coalBurnTime = 5f;
    public float normalSpeed;
    public float boostSpeed;
    public float boostTimer;
    public CMFMovingPlatform CMFMovingPlatform;
    float speed;

    bool BoostMode = false;

    Coroutine burningCoroutine;

    private void Start()
    {
        CMFMovingPlatform = GetComponent<CMFMovingPlatform>();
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
        yield return new WaitForSeconds(boostTimer);

        BoostMode = false;

        if (coal > 0 && burningCoroutine == null)
        {
            burningCoroutine = StartCoroutine(BurnCoal());
        }
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.F))
        {
            StartBoost();
        }

        if(BoostMode)
        {
            speed = boostSpeed;
        } else
        {
            speed = normalSpeed;
        }

        CMFMovingPlatform.speed = speed;
    }
}
