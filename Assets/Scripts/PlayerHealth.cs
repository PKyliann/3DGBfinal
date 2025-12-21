using System;
using UnityEngine;
using StarterAssets;
using Unity.Netcode;

public class PlayerHealth : NetworkBehaviour, IDamageable
{
    [Header("Health Settings")]
    public float maxHealth = 100f;

    [Header("Animation")]
    public Animator animator;
    public string aliveBoolParameter = "Alive";

    private readonly NetworkVariable<float> _currentHealth = new NetworkVariable<float>(0f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    public float CurrentHealth => NetworkManager.Singleton != null ? _currentHealth.Value : _localHealth;

    private float _localHealth;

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

        // Local init for non-networked play.
        _localHealth = maxHealth;
        if (NetworkManager.Singleton == null)
            RaiseHealthChanged();
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
            _currentHealth.Value = maxHealth;

        _currentHealth.OnValueChanged += OnNetHealthChanged;
        RaiseHealthChanged();
    }

    public override void OnNetworkDespawn()
    {
        _currentHealth.OnValueChanged -= OnNetHealthChanged;
    }

    private void OnNetHealthChanged(float prev, float cur)
    {
        RaiseHealthChanged();
    }

    public void TakeDamage(float amount)
    {
        if (_isDead) return;

        if (NetworkManager.Singleton != null)
        {
            if (IsServer)
            {
                _currentHealth.Value = Mathf.Clamp(_currentHealth.Value - amount, 0f, maxHealth);
                RaiseHealthChanged();
            }
            else
            {
                RequestDamageServerRpc(amount);
            }
            return;
        }

        _localHealth = Mathf.Clamp(_localHealth - amount, 0f, maxHealth);
        RaiseHealthChanged();
    }

    public void Heal(float amount)
    {
        if (_isDead) return;

        if (NetworkManager.Singleton != null)
        {
            if (IsServer)
            {
                _currentHealth.Value = Mathf.Clamp(_currentHealth.Value + amount, 0f, maxHealth);
                RaiseHealthChanged();
            }
            else
            {
                RequestHealServerRpc(amount);
            }
            return;
        }

        _localHealth = Mathf.Clamp(_localHealth + amount, 0f, maxHealth);
        RaiseHealthChanged();
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestDamageServerRpc(float amount)
    {
        if (_isDead) return;
        _currentHealth.Value = Mathf.Clamp(_currentHealth.Value - amount, 0f, maxHealth);
        RaiseHealthChanged();
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestHealServerRpc(float amount)
    {
        if (_isDead) return;
        _currentHealth.Value = Mathf.Clamp(_currentHealth.Value + amount, 0f, maxHealth);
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
        var cur = CurrentHealth;
        OnHealthChanged?.Invoke(cur, maxHealth);

        if (!_isDead && cur <= 0f)
        {
            Die();
        }
    }
}
