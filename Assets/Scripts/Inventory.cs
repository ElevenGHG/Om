
using UnityEngine;

public class Inventory : MonoBehaviour
{
    public int coal = 0;

    public void AddCoal(int amount)
    {
        coal += amount;
        Debug.Log("Kohle: " + coal);
    }
}
  