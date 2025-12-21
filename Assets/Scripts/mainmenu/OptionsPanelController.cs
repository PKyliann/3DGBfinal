using UnityEngine;
using UnityEngine.Audio;

public class OptionsPanelController : MonoBehaviour
{
    [Header("Audio")]
    [Tooltip("Mixer optionnel pour contrôler le volume global (ex: exposed parameter 'MasterVolume'). Si non renseigné, utilise AudioListener.volume.")]
    [SerializeField] private AudioMixer masterMixer;
    [SerializeField] private string masterVolumeParameter = "MasterVolume"; // en dB

    /// <summary>
    /// Appelé par un Slider (0-1) pour régler le volume master.
    /// Modification instantanée, aucune sauvegarde.
    /// </summary>
    public void SetMasterVolume(float value)
    {
        // value attendu entre 0 et 1
        value = Mathf.Clamp01(value);

        if (masterMixer != null && !string.IsNullOrEmpty(masterVolumeParameter))
        {
            // Conversion linéaire -> dB (~ -80dB à 0dB)
            float dB = value > 0.0001f ? Mathf.Lerp(-80f, 0f, value) : -80f;
            masterMixer.SetFloat(masterVolumeParameter, dB);
        }
        else
        {
            AudioListener.volume = value;
        }
    }

    /// <summary>
    /// Appelé par un Toggle pour activer/désactiver le plein écran.
    /// </summary>
    public void SetFullscreen(bool isFullscreen)
    {
        Screen.fullScreen = isFullscreen;
    }
}
