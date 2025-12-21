using UnityEngine;

public class DisableFog : MonoBehaviour
{
    private bool previousFogState;

    void OnPreRender()
    {
        previousFogState = RenderSettings.fog;
        RenderSettings.fog = false;
    }

    void OnPostRender()
    {
        RenderSettings.fog = previousFogState;
    }
}