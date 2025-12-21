using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using StarterAssets;

public class PlayerHealth : MonoBehaviour, IDamageable
{
    [Header("Health Settings")]
    public float maxHealth = 100f;

    [Header("Animation")]
    public Animator animator;
    public string aliveBoolParameter = "Alive";

    [Header("Death Flow")]
    [Tooltip("Nom de la scène à charger après la mort du joueur.")]
    public string sceneAfterDeath;
    [Tooltip("Délai en secondes avant le changement de scène après la mort.")]
    public float sceneLoadDelay = 3f;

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

        StartDeathSceneTransition();
    }

    public void OnDeathAnimationFinished()
    {
        // L'animation de mort est terminée. On laisse le GameObject actif
        // pour permettre à la coroutine de changement de scène d'aller au bout.
        // Si tu veux masquer le corps, tu peux désactiver ici le mesh renderer,
        // le collider, etc., mais évite de faire gameObject.SetActive(false).
    }

    private void StartDeathSceneTransition()
    {
        if (string.IsNullOrEmpty(sceneAfterDeath))
        {
            return; // aucune scène configurée, on ne fait rien
        }

        // Lance la coroutine une seule fois
        StartCoroutine(LoadSceneAfterDelay());
    }

    private IEnumerator LoadSceneAfterDelay()
    {
        if (sceneLoadDelay > 0f)
        {
            yield return new WaitForSeconds(sceneLoadDelay);
        }

        SceneManager.LoadScene(sceneAfterDeath);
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
