using UnityEngine;
using Unity.Netcode;

public class PlayerThrow : NetworkBehaviour
{
    [Header("References")]
    public PlayerHealth playerHealth;

    [Header("Throw Settings")]
    public GameObject projectilePrefab;
    public Transform throwOrigin;
    public float maxThrowDistance = 20f;
    public float throwFlightTime = 0.75f;

    [Header("Aim & Trajectory")]
    [Tooltip("Hold left click to preview the throw. Release to throw.")]
    public bool holdToAim = true;

    [Tooltip("Throw state name in the Animator (used to freeze the pose while aiming).")]
    public string throwStateName = "ThrowGrenade";

    [Tooltip("Optional: assign the same clip used in the throw state so we can freeze on an exact frame.")]
    public AnimationClip throwAnimationClip;

    [Tooltip("Pose frame to hold while aiming (requires Throw Animation Clip).")]
    public int aimHoldFrame = 55;

    [Tooltip("LineRenderer used to draw the trajectory preview. If null, one will be created at runtime.")]
    public LineRenderer trajectoryLine;

    [Range(8, 64)]
    public int trajectorySegments = 24;

    [Header("Animation")]
    public Animator animator;
    public string throwTriggerName = "Throw";

    [Tooltip("If enabled, the projectile is spawned only when an Animation Event calls AnimationEvent_PerformThrow (recommended for syncing).")]
    public bool useAnimationEventToThrow = false;

    private int _throwTriggerHash;
    [SerializeField]
    private float throwCooldown = 1f;
    private float _nextThrowTime = 0f;

    private bool _isAiming;
    private float _cachedAnimatorSpeed = 1f;
    private bool _poseFrozenAtHoldFrame;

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

        RebuildThrowTriggerHash();
    }

    private void OnValidate()
    {
        RebuildThrowTriggerHash();
    }

    private void RebuildThrowTriggerHash()
    {
        _throwTriggerHash = !string.IsNullOrEmpty(throwTriggerName)
            ? Animator.StringToHash(throwTriggerName)
            : 0;
    }

    private void Update()
    {
        // In multiplayer, only the owning client should read input and request throws.
        if (NetworkManager.Singleton != null && (!IsSpawned || !IsOwner))
            return;

        // Avoid processing input while this window isn't focused.
        if (NetworkManager.Singleton != null && !Application.isFocused)
            return;

        if (playerHealth != null && playerHealth.IsDead)
            return;

        if (holdToAim)
        {
            if (Input.GetMouseButtonDown(0))
            {
                BeginAim();
            }

            if (_isAiming)
            {
                UpdateAimAnimationHold();
                UpdateTrajectoryPreview();

                if (Input.GetMouseButtonUp(0))
                {
                    ReleaseAimAndThrow();
                }
            }
        }
        else
        {
            if (Input.GetMouseButtonDown(0))
            {
                StartThrow();
            }
        }
    }

    private void StartThrow()
    {
        if (Time.time < _nextThrowTime)
            return;

        _nextThrowTime = Time.time + throwCooldown;

        if (animator != null && _throwTriggerHash != 0)
        {
            animator.SetTrigger(_throwTriggerHash);

            if (NetworkManager.Singleton != null && IsOwner)
            {
                var sync = GetComponent<CozyMenu.CozyNetAnimatorSync>();
                if (sync == null) sync = GetComponentInChildren<CozyMenu.CozyNetAnimatorSync>(true);
                if (sync != null) sync.NotifyThrowTriggered();
            }
        }

        if (!useAnimationEventToThrow)
        {
            PerformThrow();
        }
    }

    private void BeginAim()
    {
        if (_isAiming)
            return;

        if (Time.time < _nextThrowTime)
            return;

        _isAiming = true;
        _poseFrozenAtHoldFrame = false;
        EnsureTrajectoryLine();
        SetTrajectoryVisible(true);

        // Start playing the throw animation from the beginning.
        if (animator != null)
        {
            _cachedAnimatorSpeed = animator.speed;
            animator.speed = _cachedAnimatorSpeed;

            if (_throwTriggerHash != 0)
            {
                animator.SetTrigger(_throwTriggerHash);

                if (NetworkManager.Singleton != null && IsOwner)
                {
                    var sync = GetComponent<CozyMenu.CozyNetAnimatorSync>();
                    if (sync == null) sync = GetComponentInChildren<CozyMenu.CozyNetAnimatorSync>(true);
                    if (sync != null) sync.NotifyThrowTriggered();
                }
            }
        }
    }

    private void ReleaseAimAndThrow()
    {
        if (!_isAiming)
            return;

        _isAiming = false;
        SetTrajectoryVisible(false);

        // Resume animation from the held pose (do NOT retrigger/restart the state).
        if (animator != null)
        {
            animator.speed = _cachedAnimatorSpeed;
        }

        // Start cooldown now.
        if (Time.time < _nextThrowTime)
            return;
        _nextThrowTime = Time.time + throwCooldown;

        // Spawn projectile immediately unless you're using the animation event timing.
        if (!useAnimationEventToThrow)
        {
            PerformThrow();
        }
    }

    private float GetAimHoldNormalizedTime()
    {
        if (throwAnimationClip == null)
            return 0f;

        float totalFrames = Mathf.Max(1f, throwAnimationClip.length * throwAnimationClip.frameRate);
        float frame = Mathf.Clamp(aimHoldFrame, 0, Mathf.CeilToInt(totalFrames));
        return Mathf.Clamp01(frame / totalFrames);
    }

    private void UpdateAimAnimationHold()
    {
        if (_poseFrozenAtHoldFrame)
            return;

        if (animator == null || string.IsNullOrEmpty(throwStateName) || throwAnimationClip == null)
            return;

        float holdNormalizedTime = GetAimHoldNormalizedTime();
        if (holdNormalizedTime <= 0f)
            return;

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(0);

        bool inThrowState = state.IsName(throwStateName);
        bool transitioningToThrow = animator.IsInTransition(0) && next.IsName(throwStateName);

        if (!inThrowState && !transitioningToThrow)
            return;

        float normalizedTime = transitioningToThrow ? next.normalizedTime : state.normalizedTime;

        if (normalizedTime >= holdNormalizedTime)
        {
            _poseFrozenAtHoldFrame = true;
            _cachedAnimatorSpeed = animator.speed;

            // Snap exactly to the desired pose and freeze.
            animator.Play(throwStateName, 0, holdNormalizedTime);
            animator.Update(0f);
            animator.speed = 0f;
        }
    }

    private void EnsureTrajectoryLine()
    {
        if (trajectoryLine != null)
            return;

        GameObject go = new GameObject("TrajectoryLine");
        go.transform.SetParent(transform, false);

        trajectoryLine = go.AddComponent<LineRenderer>();
        trajectoryLine.enabled = false;
        trajectoryLine.positionCount = 0;
        trajectoryLine.useWorldSpace = true;
        trajectoryLine.widthMultiplier = 0.03f;

        // Use a default material so it renders without extra setup.
        Shader shader = Shader.Find("Sprites/Default");
        if (shader != null)
        {
            trajectoryLine.material = new Material(shader);
        }
    }

    private void SetTrajectoryVisible(bool visible)
    {
        if (trajectoryLine != null)
        {
            trajectoryLine.enabled = visible;
        }
    }

    private void UpdateTrajectoryPreview()
    {
        if (trajectoryLine == null || throwOrigin == null)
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

        float t = Mathf.Max(0.01f, throwFlightTime);
        Vector3 toTarget = targetPoint - origin;
        Vector3 gravity = Physics.gravity;
        Vector3 velocity = (toTarget - 0.5f * gravity * t * t) / t;

        int points = Mathf.Max(2, trajectorySegments + 1);
        trajectoryLine.positionCount = points;

        for (int i = 0; i < points; i++)
        {
            float tt = (i / (float)(points - 1)) * t;
            Vector3 p = origin + velocity * tt + 0.5f * gravity * tt * tt;
            trajectoryLine.SetPosition(i, p);
        }
    }

    // Call this from an Animation Event (on the throw clip) to sync the spawn timing.
    public void AnimationEvent_PerformThrow()
    {
        if (!useAnimationEventToThrow)
            return;

        // In multiplayer the throw clip can play on non-owners too (remote animation).
        // Only the owning client is allowed to request a projectile spawn.
        if (NetworkManager.Singleton != null && !IsOwner)
            return;

        PerformThrow();
    }

    public void PerformThrow()
    {
        if (NetworkManager.Singleton != null && !IsOwner)
            return;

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

        // Multiplayer: ask the server to spawn the projectile so everyone sees the same throw timing.
        if (NetworkManager.Singleton != null)
        {
            RequestThrowServerRpc(origin, targetPoint);
        }
        else
        {
            SpawnLocalProjectile(origin, targetPoint);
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

    [ServerRpc(RequireOwnership = false)]
    private void RequestThrowServerRpc(Vector3 origin, Vector3 targetPoint, ServerRpcParams rpcParams = default)
    {
        // Validate sender is the owner (prevents other clients from spoofing throws).
        if (rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        // Server spawns the projectile and applies initial velocity.
        SpawnNetworkProjectile(origin, targetPoint);
    }

    private void SpawnNetworkProjectile(Vector3 origin, Vector3 targetPoint)
    {
        if (!IsServer)
            return;

        if (projectilePrefab == null)
            return;

        var prefabNo = projectilePrefab.GetComponent<NetworkObject>();
        if (prefabNo == null)
        {
            Debug.LogWarning("[CozyNetcode] Projectile prefab is missing NetworkObject. Grenade will not be synchronized.");
            // Fallback: host-only local spawn so at least host can play.
            SpawnLocalProjectile(origin, targetPoint);
            return;
        }

        var proj = Instantiate(projectilePrefab, origin, Quaternion.identity);
        var no = proj.GetComponent<NetworkObject>();
        if (no != null)
            no.Spawn(true);

        ApplyInitialVelocity(proj, origin, targetPoint);
    }

    private void SpawnLocalProjectile(Vector3 origin, Vector3 targetPoint)
    {
        GameObject proj = Instantiate(projectilePrefab, origin, Quaternion.identity);
        ApplyInitialVelocity(proj, origin, targetPoint);
    }

    private void ApplyInitialVelocity(GameObject proj, Vector3 origin, Vector3 targetPoint)
    {
        if (proj == null) return;

        if (proj.TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            Vector3 toTarget = targetPoint - origin;
            float t = Mathf.Max(0.01f, throwFlightTime);
            Vector3 gravity = Physics.gravity;
            Vector3 velocity = (toTarget - 0.5f * gravity * t * t) / t;
            rb.velocity = velocity;
        }
    }
}
