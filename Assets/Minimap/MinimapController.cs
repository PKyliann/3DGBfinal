using UnityEngine;
using UnityEngine.UI;

public class MinimapController : MonoBehaviour
{
    [Header("References")]
    public Terrain terrain;
    public Transform player;
    public Camera minimapCamera;
    public RectTransform minimapRect;
    public RectTransform playerDot;

    void Start()
    {
        if (terrain == null || player == null)
        {
            Debug.LogError("Terrain ou Player non assigné !");
            return;
        }

        // Positionner la caméra au centre du terrain
        Vector3 terrainCenter = terrain.transform.position + terrain.terrainData.size / 2f;

        minimapCamera.transform.position = new Vector3(
            terrainCenter.x,
            terrainCenter.y + 100f,
            terrainCenter.z
        );

        // Ajuster la taille orthographique
        minimapCamera.orthographicSize = terrain.terrainData.size.z / 2f;
    }

    void Update()
    {
        UpdatePlayerDotPosition();
    }

    void UpdatePlayerDotPosition()
    {
        Vector3 terrainPos = terrain.transform.position;
        Vector3 terrainSize = terrain.terrainData.size;

        // Normalisation position joueur (0 à 1)
        float normalizedX = (player.position.x - terrainPos.x) / terrainSize.x;
        float normalizedZ = (player.position.z - terrainPos.z) / terrainSize.z;

        // Convertir en position UI
        float uiX = (normalizedX - 0.5f) * minimapRect.sizeDelta.x;
        float uiY = (normalizedZ - 0.5f) * minimapRect.sizeDelta.y;

        playerDot.anchoredPosition = new Vector2(uiX, uiY);
    }
}
