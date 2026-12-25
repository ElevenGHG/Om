using UnityEngine;

public class TrainInventory : MonoBehaviour
{
    public int coal = 0;

    public void AddCoal(int amount)
    {
        coal += amount;
    }

    public void MinusCoal(int amount)
    {
        coal -= amount;
    }
}