using UnityEngine;
using UnityEngine.SceneManagement;

public class RestartGame : MonoBehaviour
{
    [Tooltip("Nom de la scène restart")]
    public string sceneName = "SampleScene";

    public void Restart()
    {
        if (string.IsNullOrEmpty(sceneName))
        {
            Debug.LogWarning("RestartGame: aucun nom de scène défini.");
            return;
        }

        SceneManager.LoadScene(sceneName);
    }
}
