using UnityEngine;

public class InGameSettingsController : MonoBehaviour
{
    [Header("Panels")] 
    [SerializeField] private GameObject settingsPanel;

    [Header("Pause")]
    [Tooltip("Met le jeu en pause (Time.timeScale = 0) quand le menu est ouvert.")]
    [SerializeField] private bool pauseGameWhenOpen = true;

    private bool isOpen;

    private void Start()
    {
        if (settingsPanel != null)
            settingsPanel.SetActive(false);
        isOpen = false;
    }

    private void Update()
    {
        // Touche Echap pour ouvrir/fermer les paramètres en jeu
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            ToggleSettings();
        }
    }

    public void ToggleSettings()
    {
        if (isOpen)
            CloseSettings();
        else
            OpenSettings();
    }

    public void OpenSettings()
    {
        isOpen = true;
        if (settingsPanel != null)
            settingsPanel.SetActive(true);

        if (pauseGameWhenOpen)
            Time.timeScale = 0f;
    }

    public void CloseSettings()
    {
        isOpen = false;
        if (settingsPanel != null)
            settingsPanel.SetActive(false);

        if (pauseGameWhenOpen)
            Time.timeScale = 1f;
    }
}
