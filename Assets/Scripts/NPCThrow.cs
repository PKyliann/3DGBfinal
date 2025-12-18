using UnityEngine;

public class NPCThrow : MonoBehaviour
{
    [Header("References")]
    public NPCHealth npcHealth;
    public Transform target;

    [Header("Throw Settings")]
    public GameObject projectilePrefab;
    public Transform throwOrigin;
    public float maxThrowDistance = 20f;
    public float throwFlightTime = 0.75f;
    public float fireCooldown = 2f;
    public float fireRange = 15f;

    [Header("Animation")]
    public Animator animator;
    public string throwTriggerName = "Throw";

    private int _throwTriggerHash;
    private float _nextFireTime = 0f;

    [Header("Audio")]
    public AudioClip throwSound;
    [Range(0f, 1f)] public float throwVolume = 1f;
    public AudioSource audioSource;

    private void Awake()
    {
        if (npcHealth == null)
        {
            npcHealth = GetComponent<NPCHealth>();
        }

        if (target == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null)
            {
                target = playerObj.transform;
            }
        }

        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }

        if (!string.IsNullOrEmpty(throwTriggerName))
        {
            _throwTriggerHash = Animator.StringToHash(throwTriggerName);
        }
    }

    private void Update()
    {
        if (npcHealth != null && npcHealth.IsDead)
            return;
        if (target == null || projectilePrefab == null || throwOrigin == null)
            return;

        float distance = Vector3.Distance(transform.position, target.position);
        if (distance > fireRange)
            return;

        if (Time.time < _nextFireTime)
            return;

        _nextFireTime = Time.time + fireCooldown;

        Vector3 lookDir = (target.position - transform.position);
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 0.001f)
        {
            transform.rotation = Quaternion.LookRotation(lookDir);
        }
        PerformThrow();
    }

    public void PerformThrow()
    {
        if (target == null || projectilePrefab == null || throwOrigin == null)
            return;

        Vector3 origin = throwOrigin.position;
        Vector3 targetPoint = target.position;

        targetPoint.y += 1.0f;

        Vector3 toTargetFlat = targetPoint - origin;
        if (toTargetFlat.magnitude > maxThrowDistance)
        {
            toTargetFlat = toTargetFlat.normalized * maxThrowDistance;
            targetPoint = origin + toTargetFlat;
        }

        GameObject proj = Object.Instantiate(projectilePrefab, origin, Quaternion.identity);

        if (proj.TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            float t = Mathf.Max(0.01f, throwFlightTime);
            Vector3 gravity = Physics.gravity;
            Vector3 toTarget = targetPoint - origin;

            Vector3 velocity = (toTarget - 0.5f * gravity * t * t) / t;
            rb.velocity = velocity;
        }

        if (throwSound != null)
        {
            if (audioSource != null)
            {
                audioSource.PlayOneShot(throwSound, throwVolume);
            }
            else
            {
                AudioSource.PlayClipAtPoint(throwSound, origin, throwVolume);
            }
        }
    }
}
