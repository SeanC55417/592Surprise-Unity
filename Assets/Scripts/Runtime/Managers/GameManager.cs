using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("References")]
    [SerializeField] private LoadingScreen loadingScreen;

    [HideInInspector] public Transform playerTransform;
    [SerializeField] private Transform playerTransformStandard;
    [SerializeField] private Transform playerTransformVR;

    [Header("Settings")]
    public bool IsVR { get; private set; }
    public bool CapFrameRate = false;
    public int TargetFrameRate = 70;

    private void Awake()
    {
        CheckVR();

        // One GameManager per scene; the newest scene's wins. It is not kept across loads: its player and loading
        // screen references belong to its own scene, and a kept copy made the next lab destroy its own GameManager.
        if (Instance != null && Instance != this && Instance.gameObject.scene == gameObject.scene)
        {
            Debug.Log($"{name} duplicate detected, removing this GameManager component.");
            Destroy(this);
            return;
        }

        Instance = this;
        Debug.Log($"{this.name} has been set to Instance (Singleton)");
    }

    private void Start()
    {
        if (CapFrameRate)
        {
            Application.targetFrameRate = TargetFrameRate;
        }

        TryResolveLoadingScreen();

        playerTransform = IsVR ? playerTransformVR : playerTransformStandard;

        if (playerTransform == null)
        {
            Debug.LogError("Player transform references not set on GameManager!");
        }
    }

    private void CheckVR()
    {
        IsVR = XRGeneralSettings.Instance?.Manager?.activeLoader != null;

        if (IsVR)
        {
            Debug.Log("XR Device Detected!");
        }
        else
        {
            Debug.Log("Application is not running in VR.");
        }
    }

    public void LoadScene(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName))
        {
            Debug.LogError("Scene name is empty!");
            return;
        }

        if (loadingScreen == null)
            TryResolveLoadingScreen();

        if (loadingScreen != null)
        {
            loadingScreen.LoadScene(sceneName);
        }
        else
        {
            Debug.LogError("LoadingScreen not available to load scene!");
            // As fallback, just load directly (optional):
            SceneManager.LoadScene(sceneName);
        }
    }

    private bool TryResolveLoadingScreen()
    {
        loadingScreen = FindFirstObjectByType<LoadingScreen>(FindObjectsInactive.Include);

        if (loadingScreen == null)
        {
            Debug.LogWarning("LoadingScreen reference not found in the active scene.");
            return false;
        }

        return true;
    }

    public void ResetScene()
    {
        Scene currentScene = SceneManager.GetActiveScene();
        LoadScene(currentScene.name);
    }

    public void QuitGame()
    {
        Debug.Log("Quit game requested");
        Application.Quit();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
