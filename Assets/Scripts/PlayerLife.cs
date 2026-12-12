
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEditor;

public class PlayerLife : MonoBehaviour
{
    [Header("Hurt Sounds")]
    public AudioClip[] hitSounds;
    public AudioSource playerAudio;

    [Header("Health")]
    public float maxHealth = 100f;
    private float currentHealth;

    [Header("Health UI")]
    public TMP_Text healthText;

    [Header("Game Over UI")]
    public GameObject gameOverPanel;
    public TMP_Text gameOverText;

    public float CurrentHealth => currentHealth;
    public bool IsDead { get; private set; }

    private void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        currentHealth = maxHealth;
        IsDead = false;

        Time.timeScale = 1f;

        if (gameOverPanel != null)
            gameOverPanel.SetActive(false);

        UpdateHealthUI();
    }

    public void TakeDamage(float damage)
    {
        if (IsDead)
            return;

        // Zufälligen Hurt Sound abspielen
        if (playerAudio != null && hitSounds.Length > 0)
        {
            AudioClip randomHitSound =
                hitSounds[Random.Range(0, hitSounds.Length)];

            if (randomHitSound != null)
                playerAudio.PlayOneShot(randomHitSound);
        }

        currentHealth -= damage;
        currentHealth = Mathf.Clamp(currentHealth, 0f, maxHealth);

        UpdateHealthUI();

        Debug.Log("Player Health: " + currentHealth);

        if (currentHealth <= 0f)
        {
            Die();
        }
    }

    private void UpdateHealthUI()
    {
        if (healthText != null)
        {
            healthText.text = Mathf.CeilToInt(currentHealth)
                + " / " + Mathf.CeilToInt(maxHealth) + " HP";
        }
    }

    private void Die()
    {
        IsDead = true;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        Debug.Log("Player died!");

        if (gameOverPanel != null)
            gameOverPanel.SetActive(true);

        if (gameOverText != null)
            gameOverText.text = "GAME OVER";

        // Spiel pausieren
        Time.timeScale = 0f;
    }

    public void Restart()
    {
        Time.timeScale = 1f;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        SceneManager.LoadScene(
            SceneManager.GetActiveScene().buildIndex
        );
    }
}
