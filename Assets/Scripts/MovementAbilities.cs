using System;
using UnityEngine;

public enum MovementAbility { None, Swing, Grapple, Dash, Slide, Climb, Crouch, Wallrun }

// Sorgt dafuer, dass immer nur eine Faehigkeit gleichzeitig aktiv ist
public class MovementAbilities : MonoBehaviour
{
    public MovementAbility Active { get; private set; }

    private Action stopActive;

    // Stoppt die bisherige Faehigkeit und merkt sich die neue
    public void Begin(MovementAbility ability, Action stop)
    {
        if (Active != ability)
            stopActive?.Invoke();

        Active = ability;
        stopActive = stop;
    }

    // Jede Faehigkeit meldet sich beim Beenden ab
    public void End(MovementAbility ability)
    {
        if (Active != ability) return;

        Active = MovementAbility.None;
        stopActive = null;
    }
}