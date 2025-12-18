using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class RotatingKey : MonoBehaviour
{
    public float rotationSpeed = 90f;

    [Header("Touch Settings")]
    public AudioClip touchSound;
    [Range(0f, 1f)]
    public float touchVolume = 1f;

    [Header("Move Settings")]
    public Transform objectToMove;
    public float moveHeight = 3f;
    public float moveDuration = 1f;

    private AudioSource audioSource;
    private bool hasActivated = false;
    private Renderer[] keyRenderers;

    void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        keyRenderers = GetComponentsInChildren<Renderer>();
    }

    void Update()
    {
        transform.Rotate(Vector3.up * rotationSpeed * Time.deltaTime, Space.World);
    }

    void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player") || hasActivated)
            return;

        hasActivated = true;

        HideKeyVisuals();

        if (touchSound != null)
        {
            if (audioSource != null)
            {
                audioSource.PlayOneShot(touchSound, touchVolume);
            }
            else
            {
                AudioSource.PlayClipAtPoint(touchSound, transform.position, touchVolume);
            }
        }

        if (objectToMove != null)
        {
            StartCoroutine(MoveObjectUp());
        }
        else
        {
            gameObject.SetActive(false);
        }
    }

    IEnumerator MoveObjectUp()
    {
        Vector3 startPos = objectToMove.position;
        Vector3 endPos = startPos + Vector3.up * moveHeight;
        float elapsed = 0f;

        while (elapsed < moveDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / moveDuration);
            objectToMove.position = Vector3.Lerp(startPos, endPos, t);
            yield return null;
        }

        objectToMove.position = endPos;
        gameObject.SetActive(false);
    }

    void HideKeyVisuals()
    {
        if (keyRenderers == null)
            return;

        for (int i = 0; i < keyRenderers.Length; i++)
        {
            if (keyRenderers[i] != null)
            {
                keyRenderers[i].enabled = false;
            }
        }
    }
}
