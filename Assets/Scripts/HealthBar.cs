using UnityEngine;
using UnityEngine.UI;

public class HealthBar : MonoBehaviour
{
    // Reference to the Slider component that represents the health bar
    public Slider slider;

    public Gradient gradient;

    public Image fill;

    public bool enemyHealthBar = false;

    // Sets the maximum health value for the health bar and initializes the current health to that value
    public void SetMaxHealth(int health)
    {
        slider.maxValue = health;
        slider.value = health;

        fill.color = gradient.Evaluate(1f); // Set the initial color of the health bar to full health color
    }

    // Updates the current health value of the health bar
    public void SetHealth(int health)
    {
        if(!gameObject.activeInHierarchy)
        {
            gameObject.SetActive(true); // Show the health bar if it's currently hidden
        }

        slider.value = health;

        fill.color = gradient.Evaluate(slider.normalizedValue); // Update the color of the health bar based on the current health percentage
    }

    // Sets the visibility of the health bar UI element
    public void SetVisibility(bool visible)
    {
        gameObject.SetActive(visible);
    }

    private void Update()
    {
        if(enemyHealthBar && slider.value == slider.maxValue)
        {
            gameObject.SetActive(false); // Hide the health bar if it's an enemy health bar and the health is full
        }
    }
}
