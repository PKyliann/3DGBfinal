using UnityEngine;

public class NPCFootstepHandler : MonoBehaviour
{
    [Header("Footsteps")]
    public AudioClip[] footstepClips;
    [Range(0f, 1f)] public float footstepVolume = 0.5f;

    [Header("Landing")]
    public AudioClip landingClip;
    [Range(0f, 1f)] public float landingVolume = 0.5f;

    private void OnFootstep(AnimationEvent animationEvent)
    {
        if (animationEvent.animatorClipInfo.weight <= 0.5f)
            return;

        if (footstepClips == null || footstepClips.Length == 0)
            return;

        int index = Random.Range(0, footstepClips.Length);
        AudioClip clip = footstepClips[index];
        if (clip == null)
            return;

        AudioSource.PlayClipAtPoint(clip, transform.position, footstepVolume);
    }

    private void OnLand(AnimationEvent animationEvent)
    {
        if (animationEvent.animatorClipInfo.weight <= 0.5f)
            return;

        if (landingClip == null)
            return;

        AudioSource.PlayClipAtPoint(landingClip, transform.position, landingVolume);
    }
}
