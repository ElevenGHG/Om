using UnityEngine;
using System.Collections.Generic;

public class WeaponManeger : MonoBehaviour
{
    public List<GameObject> weapons;

    void Update()
    {
        for (int i = 0; i < weapons.Count; i++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1 + i))
            {
                // Deactivate all objects
                foreach (GameObject obj in weapons)
                {
                    obj.SetActive(false);
                }

                // Activate selected object
                weapons[i].SetActive(true);
            }
        }
    }
}
