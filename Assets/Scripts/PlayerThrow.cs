using UnityEngine;

public class PlayerThrow : MonoBehaviour
{
    [Header("References")]
    public PlayerHealth playerHealth;

    [Header("Throw Settings")]
    public GameObject projectilePrefab;
    public Transform throwOrigin;
    public float maxThrowDistance = 20f;
    public float throwFlightTime = 0.75f;

    [Header("Animation")]
    public Animator animator;
    public string throwTriggerName = "Throw";

    private int _throwTriggerHash;
    [SerializeField]
    private float throwCooldown = 1f;
    private float _nextThrowTime = 0f;

    [Header("Audio")]
    public AudioClip throwSound;
    [Range(0f, 1f)] public float throwVolume = 1f;
    public AudioSource audioSource;

    private void Awake()
    {
        if (playerHealth == null)
        {
            playerHealth = GetComponent<PlayerHealth>();
            if (playerHealth == null)
            {
                playerHealth = GetComponentInParent<PlayerHealth>();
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
        if (playerHealth != null && playerHealth.IsDead)
            return;

        if (Input.GetMouseButtonDown(0))
        {
            StartThrow();
        }
    }

    private void StartThrow()
    {
        if (Time.time < _nextThrowTime)
            return;

        _nextThrowTime = Time.time + throwCooldown;
        PerformThrow();
    }

    public void PerformThrow()
    {
        if (projectilePrefab == null || throwOrigin == null)
            return;

        Camera cam = Camera.main;
        if (cam == null)
            return;

        Vector3 origin = throwOrigin.position;
        Vector3 targetPoint;

        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        if (Physics.Raycast(ray, out RaycastHit hit, maxThrowDistance))
        {
            targetPoint = hit.point;
        }
        else
        {
            targetPoint = cam.transform.position + cam.transform.forward * maxThrowDistance;
        }

        GameObject proj = Instantiate(projectilePrefab, origin, Quaternion.identity);

        if (proj.TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            Vector3 toTarget = targetPoint - origin;
            float t = Mathf.Max(0.01f, throwFlightTime);
            Vector3 gravity = Physics.gravity;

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
