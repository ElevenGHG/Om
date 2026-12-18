using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Verwaltet Lebenspunkte, Treffer-Sounds, Lebensanzeige und Game Over des Spielers.
/// </summary>
public class PlayerLife : MonoBehaviour
{
    [Header("Hurt Sounds")]
    public AudioClip[] hitSounds;
    public AudioSource playerAudio;

    [Header("Health")]
    [Min(1f)] public float maxHealth = 100f;

    [Header("Health UI")]
    public HealthBar healthBar;

    [Header("Game Over UI")]
    public GameObject gameOverPanel;
    public TMP_Text gameOverText;

    private float currentHealth;

    public float CurrentHealth => currentHealth;
    public bool IsDead { get; private set; }

    private void Awake()
    {
        // Schon in Awake setzen, damit andere Scripts in ihrem Start() gültige Werte lesen.
        currentHealth = maxHealth;
        IsDead = false;
    }

    private void Start()
    {
        LockCursor();

        Time.timeScale = 1f;

        if (gameOverPanel != null)
            gameOverPanel.SetActive(false);

        healthBar.SetMaxHealth((int)maxHealth);
    }

    public void TakeDamage(float damage)
    {
        if (IsDead || damage <= 0f)
            return;

        PlayHurtSound();

        healthBar.SetHealth((int)(currentHealth - damage));

        currentHealth = Mathf.Clamp(currentHealth - damage, 0f, maxHealth);

        if (currentHealth <= 0f)
            Die();
    }

    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f)
            return;
        currentHealth = Mathf.Clamp(currentHealth + amount, 0f, maxHealth);
        healthBar.SetHealth((int)currentHealth);
    }

    private void PlayHurtSound()
    {
        if (playerAudio == null || hitSounds == null || hitSounds.Length == 0)
            return;

        AudioClip randomHitSound = hitSounds[Random.Range(0, hitSounds.Length)];

        if (randomHitSound != null)
            playerAudio.PlayOneShot(randomHitSound);
    }

    private void Die()
    {
        IsDead = true;

        // Maus freigeben, damit der Spieler im Game-Over-Menü klicken kann.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        Debug.Log("Player died!");

        if (gameOverPanel != null)
            gameOverPanel.SetActive(true);

        if (gameOverText != null)
            gameOverText.text = "GAME OVER";

        // Spiel pausieren.
        Time.timeScale = 0f;
    }

    /// <summary>Lädt die aktuelle Szene neu (z. B. per Button im Game-Over-Menü).</summary>
    public void Restart()
    {
        Time.timeScale = 1f;

        LockCursor();

        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    private static void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }
}