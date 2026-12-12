using UnityEngine;

public class DeathZone : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        PlayerLife playerLife = other.GetComponent<PlayerLife>();
        if (playerLife != null)
        {
            playerLife.TakeDamage(playerLife.CurrentHealth);
        }
    }
}
