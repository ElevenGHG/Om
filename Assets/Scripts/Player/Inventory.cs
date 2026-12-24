using TMPro;
using UnityEngine;

public class Inventory : MonoBehaviour
{
    public int coal = 0;

    private TMP_Text ColleCount;

    public void AddCoal(int amount)
    {
        coal += amount;
        
        ColleCount.text = "Kohle: " + coal;
    }

    void Start()
    {
        ColleCount = GetComponentInChildren<TMP_Text>();
    }
    
    public void MinusCoal(int amount)
    {
        coal -= amount;
        
        ColleCount.text = "Kohle: " + coal;
    }



}



  