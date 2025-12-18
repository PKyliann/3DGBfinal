using System;
using UnityEngine;
using UnityEngine.AI;

public class NPCHealth : MonoBehaviour, IDamageable
{
    [Header("Health Settings")]
    public float maxHealth = 50f;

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

        var follower = GetComponent<NPCFollower>();
        if (follower != null) follower.enabled = false;

        var agent = GetComponent<NavMeshAgent>();
        if (agent != null)
        {
            agent.isStopped = true;
            agent.enabled = false;
        }

        if (animator != null && !string.IsNullOrEmpty(aliveBoolParameter))
        {
            animator.SetBool(aliveBoolParameter, false);
        }

        OnDeath?.Invoke();
    }

    public void OnDeathAnimationFinished()
    {
        Destroy(gameObject);
    }

    private void RaiseHealthChanged()
    {
        float healthBeforeCallbacks = CurrentHealth;

        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);

        if (!_isDead && healthBeforeCallbacks <= 0f)
        {
            Die();
        }
    }
}
