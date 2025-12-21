using UnityEngine;
using Unity.Netcode;

public class CollectibleOrb : MonoBehaviour
{
    [Header("Effect Settings")]
    public bool isHealing = true;
    public float amount = 25f;

    [Header("Visual & Audio")]
    public GameObject pickupVFX;
    public float vfxLifetime = 2f;
    public AudioClip pickupSound;
    [Range(0f, 1f)] public float pickupVolume = 1f;

    private bool _consumed = false;

    private void OnTriggerEnter(Collider other)
    {
        if (_consumed)
            return;

		var nm = NetworkManager.Singleton;
		if (nm != null && nm.IsListening && !nm.IsServer)
			return;

        if (!other.CompareTag("Player"))
            return;

        PlayerHealth playerHealth = other.GetComponentInParent<PlayerHealth>();
        if (playerHealth == null)
            return;

        _consumed = true;

        if (isHealing)
        {
            playerHealth.Heal(amount);
        }
        else
        {
            playerHealth.TakeDamage(amount);
        }

        if (pickupVFX != null)
        {
            GameObject vfx = Instantiate(pickupVFX, transform.position, Quaternion.identity);
            if (vfxLifetime > 0f)
            {
                Destroy(vfx, vfxLifetime);
            }
        }

        if (pickupSound != null)
        {
            AudioSource.PlayClipAtPoint(pickupSound, transform.position, pickupVolume);
        }

        Destroy(gameObject);
    }
}
