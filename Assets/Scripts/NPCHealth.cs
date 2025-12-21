using System;
using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;

public class NPCHealth : MonoBehaviour, IDamageable
{
    [Header("Health Settings")]
    public float maxHealth = 50f;

    [Header("Animation")]
    public Animator animator;
    public string aliveBoolParameter = "Alive";

    [Header("Ragdoll")]
    [Tooltip("If the NPC has ragdoll rigidbodies on bones, this will enable them on death so the body falls naturally.")]
    public bool enableRagdollOnDeath = true;

    [Tooltip("Colliders to disable when ragdoll is enabled (typically the root capsule/character collider).")]
    public Collider[] collidersToDisableOnDeath;

    [Tooltip("Optional: destroy the NPC after it dies (ragdoll stays for this many seconds).")]
    public bool destroyAfterDeath = false;
    public float destroyDelaySeconds = 6f;

    public float CurrentHealth { get; private set; }

    public event Action<float, float> OnHealthChanged;
    public event Action OnDeath;

    private bool _isDead = false;
    private Rigidbody[] _ragdollBodies;
    private Collider[] _ragdollColliders;

    public bool IsDead => _isDead;

    private void Awake()
    {
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }

        CacheRagdollParts();
        SetRagdollEnabled(false);

        CurrentHealth = maxHealth;
        RaiseHealthChanged();
    }

    private void CacheRagdollParts()
    {
        // Common ragdoll setups put rigidbodies/colliders on the bone hierarchy under the animator.
        Transform root = animator != null ? animator.transform : transform;
        _ragdollBodies = root.GetComponentsInChildren<Rigidbody>(true);
        // IMPORTANT: only treat colliders attached to ragdoll rigidbodies as "ragdoll colliders".
        // Disabling all colliders under the NPC can accidentally disable the main capsule/hurtbox,
        // which would break damage from collisions/raycast hits.
        var ragdollColliderSet = new HashSet<Collider>();

        if (_ragdollBodies != null)
        {
            for (int i = 0; i < _ragdollBodies.Length; i++)
            {
                Rigidbody rb = _ragdollBodies[i];
                if (rb == null) continue;

                Collider[] cols = rb.GetComponents<Collider>();
                for (int c = 0; c < cols.Length; c++)
                {
                    if (cols[c] != null)
                    {
                        ragdollColliderSet.Add(cols[c]);
                    }
                }
            }
        }

        if (ragdollColliderSet.Count > 0)
        {
            _ragdollColliders = new Collider[ragdollColliderSet.Count];
            ragdollColliderSet.CopyTo(_ragdollColliders);
        }
        else
        {
            _ragdollColliders = Array.Empty<Collider>();
        }
    }

    private void SetRagdollEnabled(bool enabled)
    {
        if (_ragdollBodies != null)
        {
            for (int i = 0; i < _ragdollBodies.Length; i++)
            {
                Rigidbody rb = _ragdollBodies[i];
                if (rb == null) continue;

                rb.isKinematic = !enabled;
                rb.useGravity = enabled;
                rb.constraints = enabled ? RigidbodyConstraints.None : rb.constraints;

                if (enabled)
                {
                    rb.velocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    rb.WakeUp();
                }
            }
        }

        if (_ragdollColliders != null)
        {
            for (int i = 0; i < _ragdollColliders.Length; i++)
            {
                Collider col = _ragdollColliders[i];
                if (col == null) continue;
                col.enabled = enabled;
            }
        }

        if (collidersToDisableOnDeath != null)
        {
            for (int i = 0; i < collidersToDisableOnDeath.Length; i++)
            {
                Collider col = collidersToDisableOnDeath[i];
                if (col == null) continue;
                col.enabled = !enabled;
            }
        }

        if (animator != null)
        {
            // Disable animator when ragdoll is active so it doesn't fight physics.
            animator.enabled = !enabled;
        }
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

        if (enableRagdollOnDeath && _ragdollBodies != null && _ragdollBodies.Length > 0)
        {
            SetRagdollEnabled(true);
        }
        else
        {
            if (animator != null && !string.IsNullOrEmpty(aliveBoolParameter))
            {
                animator.SetBool(aliveBoolParameter, false);
            }
        }

        OnDeath?.Invoke();

        if (destroyAfterDeath)
        {
            Destroy(gameObject, Mathf.Max(0f, destroyDelaySeconds));
        }
    }

    public void OnDeathAnimationFinished()
    {
        // If you have an animation event wired to this, only destroy when explicitly requested.
        if (destroyAfterDeath && destroyDelaySeconds <= 0f)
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
