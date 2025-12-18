using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(Collider))]
public class ProjectileImpact : MonoBehaviour
{
    [Header("Damage")]
    public float damage = 10f;
    public float radius = 3f;
    public LayerMask damageLayers = ~0;

    [Header("VFX")]
    public GameObject explosionVFX;
    public float vfxLifetime = 2f;

    private bool hasExploded = false;

    private void OnCollisionEnter(Collision collision)
    {
        if (hasExploded) return;
        hasExploded = true;

        Vector3 hitPoint = transform.position;
        if (collision.contacts != null && collision.contacts.Length > 0)
        {
            hitPoint = collision.contacts[0].point;
        }

        if (explosionVFX != null)
        {
            GameObject vfx = Instantiate(explosionVFX, hitPoint, Quaternion.identity);
            if (vfxLifetime > 0f)
            {
                Destroy(vfx, vfxLifetime);
            }
        }

        Collider[] hits = Physics.OverlapSphere(hitPoint, radius, damageLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            IDamageable damageable = hits[i].GetComponentInParent<IDamageable>();
            if (damageable != null)
            {
                damageable.TakeDamage(damage);
            }
        }

        Destroy(gameObject);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.3f);
        Gizmos.DrawWireSphere(transform.position, radius);
    }
}
