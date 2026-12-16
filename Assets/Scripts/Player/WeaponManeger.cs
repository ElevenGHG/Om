using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Waffenwechsel über die Zifferntasten 1 bis 9.
/// Die Reihenfolge entspricht der Liste im Inspector.
/// </summary>
public class WeaponManeger : MonoBehaviour
{
    // Mehr Slots gibt es nicht: KeyCode.Alpha1 + 9 wäre keine Zifferntaste mehr.
    private const int MaxWeaponSlots = 9;

    public List<GameObject> weapons;

    private void Update()
    {
        if (weapons == null)
            return;

        int slotCount = Mathf.Min(weapons.Count, MaxWeaponSlots);

        for (int i = 0; i < slotCount; i++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1 + i))
            {
                SelectWeapon(i);
                break;
            }
        }
    }

    private void SelectWeapon(int index)
    {
        if (weapons[index] == null)
            return;

        for (int i = 0; i < weapons.Count; i++)
        {
            if (weapons[i] == null)
                continue;

            bool shouldBeActive = i == index;

            // SetActive nur bei Änderung. Sonst würde die bereits aktive Waffe
            // aus- und wieder eingeschaltet und ihr Zustand (Nachladen etc.) zurückgesetzt.
            if (weapons[i].activeSelf != shouldBeActive)
                weapons[i].SetActive(shouldBeActive);
        }
    }
}