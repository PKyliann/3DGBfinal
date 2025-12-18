using UnityEngine;
using UnityEngine.AI;

public class NPCFollower : MonoBehaviour
{
    [Header("Cible")]
    public Transform target;

    [Header("Détection")]
    public float detectionRadius = 10f;

    [Header("Patrouille")]
    public Transform[] patrolPoints;
    public float waypointTolerance = 0.5f;
    public float patrolWaitTime = 1f;

    private NavMeshAgent agent;
    private Animator animator;
    private static readonly int AnimIDSpeed = Animator.StringToHash("Speed");
    private static readonly int AnimIDGrounded = Animator.StringToHash("Grounded");
    private static readonly int AnimIDMotionSpeed = Animator.StringToHash("MotionSpeed");

    private int currentPatrolIndex = 0;
    private float patrolWaitTimer = 0f;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (!TryGetComponent(out animator))
        {
            animator = GetComponentInChildren<Animator>();
        }

        if (target == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null)
            {
                target = playerObj.transform;
            }
        }

        if (animator != null)
        {
            animator.SetBool(AnimIDGrounded, true);
        }
    }

    private void Update()
    {
        if (agent == null) return;

        bool hasTarget = target != null;

        if (hasTarget)
        {
            float distance = Vector3.Distance(transform.position, target.position);

            if (distance <= detectionRadius)
            {
                ChaseTarget();
            }
            else
            {
                Patrol();
            }
        }
        else
        {
            Patrol();
        }

        if (animator != null)
        {
            float speed = agent.velocity.magnitude;
            animator.SetFloat(AnimIDSpeed, speed);
            float motionSpeed = speed > 0.1f ? 1f : 0f;
            animator.SetFloat(AnimIDMotionSpeed, motionSpeed);
        }
    }

    private void Patrol()
    {
        if (patrolPoints == null || patrolPoints.Length == 0)
        {
            agent.isStopped = true;
            return;
        }

        agent.isStopped = false;

        if (!agent.pathPending && agent.remainingDistance <= waypointTolerance)
        {
            patrolWaitTimer += Time.deltaTime;

            if (patrolWaitTimer >= patrolWaitTime)
            {
                currentPatrolIndex = (currentPatrolIndex + 1) % patrolPoints.Length;
                agent.SetDestination(patrolPoints[currentPatrolIndex].position);
                patrolWaitTimer = 0f;
            }
        }
        else if (!agent.hasPath && patrolPoints.Length > 0)
        {
            agent.SetDestination(patrolPoints[currentPatrolIndex].position);
        }
    }

    private void ChaseTarget()
    {
        patrolWaitTimer = 0f;
        agent.isStopped = false;

        if (target != null)
        {
            agent.SetDestination(target.position);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRadius);
    }
}