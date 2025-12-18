using UnityEngine;
using Ilumisoft.HealthSystem;

[RequireComponent(typeof(PlayerHealth))]
public class PlayerHealthAdapter : HealthComponent
{
    [SerializeField]
    private PlayerHealth playerHealth;

    private void Awake()
    {
        if (playerHealth == null)
        {
            playerHealth = GetComponent<PlayerHealth>();
        }

        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged += OnPlayerHealthChanged;
            playerHealth.OnDeath += OnPlayerDeath;
        }
    }

    private void OnDestroy()
    {
        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged -= OnPlayerHealthChanged;
            playerHealth.OnDeath -= OnPlayerDeath;
        }
    }

    private void OnPlayerHealthChanged(float current, float max)
    {
        OnHealthChanged?.Invoke(current);

        if (current <= 0)
        {
            OnHealthEmpty?.Invoke();
        }
    }

    private void OnPlayerDeath()
    {
        OnHealthEmpty?.Invoke();
    }

    public override float MaxHealth
    {
        get => playerHealth != null ? playerHealth.maxHealth : 0f;
        set
        {
            if (playerHealth != null)
            {
                playerHealth.maxHealth = value;
            }
        }
    }

    public override float CurrentHealth
    {
        get => playerHealth != null ? playerHealth.CurrentHealth : 0f;
        set
        {
            if (playerHealth != null)
            {
                playerHealth.Heal(value - playerHealth.CurrentHealth);
            }
        }
    }

    public override bool IsAlive => playerHealth != null && playerHealth.CurrentHealth > 0f;

    public override void AddHealth(float amount)
    {
        if (playerHealth != null)
        {
            playerHealth.Heal(amount);
        }
    }

    public override void ApplyDamage(float damage)
    {
        if (playerHealth != null)
        {
            playerHealth.TakeDamage(damage);
        }
    }

    public override void SetHealth(float health)
    {
        if (playerHealth == null) return;

        float clamped = Mathf.Clamp(health, 0f, playerHealth.maxHealth);
        float delta = clamped - playerHealth.CurrentHealth;

        if (Mathf.Approximately(delta, 0f))
            return;

        if (delta > 0)
        {
            playerHealth.Heal(delta);
        }
        else
        {
            playerHealth.TakeDamage(-delta);
        }
    }
}
