using System;
using UnityEngine;
using StarterAssets;

public class PlayerHealth : MonoBehaviour, IDamageable
{
    [Header("Health Settings")]
    public float maxHealth = 100f;

    [Header("Animation")]
    public Animator animator;
    public string aliveBoolParameter = "Alive";

    public float CurrentHealth { get; private set; }

    public event Action<float, float> OnHealthChanged;
    public event Action OnDeath;

    private bool _isDead = false;

    public bool IsDead => _isDead;

    private void Awake()
    {
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }

        CurrentHealth = maxHealth;
        RaiseHealthChanged();
    }

    public void TakeDamage(float amount)
    {
        if (_isDead) return;

        CurrentHealth = Mathf.Clamp(CurrentHealth - amount, 0f, maxHealth);
        RaiseHealthChanged();
    }

    public void Heal(float amount)
    {
        if (_isDead) return;

        CurrentHealth = Mathf.Clamp(CurrentHealth + amount, 0f, maxHealth);
        RaiseHealthChanged();
    }

    public float GetHealthNormalized()
    {
        if (maxHealth <= 0f) return 0f;
        return CurrentHealth / maxHealth;
    }

    private void Die()
    {
        if (_isDead) return;
        _isDead = true;

        var controller = GetComponent<ThirdPersonController>();
        if (controller != null) controller.enabled = false;

        var characterController = GetComponent<CharacterController>();
        if (characterController != null) characterController.enabled = false;

        var inputs = GetComponent<StarterAssetsInputs>();
        if (inputs != null) inputs.enabled = false;

        if (animator != null && !string.IsNullOrEmpty(aliveBoolParameter))
        {
            animator.SetBool(aliveBoolParameter, false);
        }

        OnDeath?.Invoke();
    }

    public void OnDeathAnimationFinished()
    {
        gameObject.SetActive(false);
    }

    private void RaiseHealthChanged()
    {
        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);

        if (!_isDead && CurrentHealth <= 0f)
        {
            Die();
        }
    }
}
