using TMPro;
using UnityEngine;

public class Inventory : MonoBehaviour
{
    public int coal = 0;

    private TMP_Text ColleCount;

    void Start()
    {
        ColleCount = GetComponentInChildren<TMP_Text>();
        UpdateCoalText();
    }

    public void AddCoal(int amount)
    {
        coal += amount;
        UpdateCoalText();
    }

    public void MinusCoal(int amount)
    {
        coal -= amount;
        UpdateCoalText();
    }

    private void UpdateCoalText()
    {
        if (ColleCount != null)
            ColleCount.text = "Kohle: " + coal;
    }
}