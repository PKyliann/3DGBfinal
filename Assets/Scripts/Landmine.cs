using UnityEngine;
using Unity.Netcode;

public class Landmine : MonoBehaviour
{
    [Header("Damage Settings")]
    public float damage = 500f;

    [Header("Effects")]
    public GameObject explosionVFX;
    public float vfxLifetime = 2f;
    public AudioClip explosionSound;
    [Range(0f, 1f)] public float explosionVolume = 1f;

    private bool hasExploded = false;

    private void OnTriggerEnter(Collider other)
    {
        if (hasExploded)
            return;

		var nm = NetworkManager.Singleton;
		if (nm != null && nm.IsListening && !nm.IsServer)
			return;

        hasExploded = true;

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable != null)
        {
            damageable.TakeDamage(damage);
        }

        if (explosionVFX != null)
        {
            GameObject vfx = Instantiate(explosionVFX, transform.position, Quaternion.identity);
            if (vfxLifetime > 0f)
            {
                Destroy(vfx, vfxLifetime);
            }
        }

        if (explosionSound != null)
        {
            AudioSource.PlayClipAtPoint(explosionSound, transform.position, explosionVolume);
        }

        Destroy(gameObject);
    }
}
