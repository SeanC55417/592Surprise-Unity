using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Management;
using TMPro;

public class LoadingScreen : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private GameObject loadingCanvas;
    [SerializeField] private Slider loadingSlider;
    [SerializeField] private TMP_Text loadingStatusText;
    [SerializeField] private float scale = 2f;

    [Header("Debug")]
    [SerializeField] private bool debugFakeLoad = false;
    [SerializeField] private float debugDelay = 5f;

    [Header("XR Canvas Settings")]
    [SerializeField] private float followCanvasDistance = 1.5f;
    [SerializeField] private float followCanvasVerticalOffset = -0.25f;
    [SerializeField] private bool lockToCamera = true;
    [SerializeField] private Vector3 lockedPositionOffset = Vector3.zero;

    [Header("Built-in Scenes")]
    [Tooltip("Scenes in Build Settings that should NOT be loaded through Addressables.")]
    [SerializeField] private List<string> builtInScenes = new List<string> { "LoadingScreen", "Menu" };

    [Header("Loading Progress Weights")]
    [Range(0f, 1f)] [SerializeField] private float sceneDownloadWeight = 0.35f;
    [Range(0f, 1f)] [SerializeField] private float sceneLoadWeight = 0.65f;

    [Header("Dynamic Status Display")]
    [SerializeField] private bool showDetailedStatus = true;
    [SerializeField] private bool includeSceneNameInStatus = true;
    [SerializeField] private bool showByteProgress = true;

    [Header("Runtime")]
    [SerializeField] private Transform cameraTransform;

    private bool _isLoadingScene;
    private bool _cancelRequested;

    private async void Start()
    {
        var camera = await CameraHelper.WaitForMainCameraAsync();

        if (camera != null)
        {
            Debug.Log("[LoadingScreen] Main camera found successfully.");
            SetCameraTransform(camera.transform);
        }
        else
        {
            Debug.LogWarning("[LoadingScreen] Failed to find main camera.");
        }

        SetupCanvasMode();
        HideLoadingUI();
    }

    public async void LoadScene(string sceneName)
    {
        if (_isLoadingScene)
        {
            Debug.LogWarning("[LoadingScreen] A scene load is already in progress.");
            return;
        }

        if (string.IsNullOrWhiteSpace(sceneName))
        {
            Debug.LogError("[LoadingScreen] LoadScene called with a null or empty scene name.");
            return;
        }

        // During a study run, a lab's own "go to the next lab" call goes to the study's next scene instead.
        sceneName = StudyManager.RedirectScene(sceneName);

        _isLoadingScene = true;
        _cancelRequested = false;

        try
        {
            if (sceneName == "Menu")
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            SetupCanvasMode();

            if (debugFakeLoad)
            {
                StartCoroutine(FakeLoadScene(sceneName));
                return;
            }

            await LoadBuiltInSceneAsync(sceneName);
        }
        catch (OperationCanceledException)
        {
            Debug.Log($"[LoadingScreen] Scene load cancelled for '{sceneName}'.");
            SetStatus($"Load cancelled{FormatSceneSuffix(sceneName)}");
            HideLoadingUI();
        }
        catch (Exception e)
        {
            Debug.LogError($"[LoadingScreen] Unexpected error while loading '{sceneName}': {e}");
            SetStatus($"Failed to load scene{FormatSceneSuffix(sceneName)}");
            HideLoadingUI();
        }
        finally
        {
            _isLoadingScene = false;
        }
    }

    public void CancelSceneLoad()
    {
        _cancelRequested = true;
    }

    private void OnDisable()
    {
        if (!_isLoadingScene)
            _cancelRequested = true;
    }

    private void OnDestroy()
    {
        if (!_isLoadingScene)
            _cancelRequested = true;
    }

    private void ThrowIfCancelled()
    {
        if (_cancelRequested)
            throw new OperationCanceledException("Scene load was cancelled.");
    }

    private async Task LoadBuiltInSceneAsync(string sceneName)
    {
        ShowLoadingUI();
        SetProgress(0f);
        SetStatus($"Loading built-in scene{FormatSceneSuffix(sceneName)}");

        try
        {
            Debug.Log($"[LoadingScreen] Loading built-in scene '{sceneName}'...");

            ThrowIfCancelled();
            await LoadBuiltInSceneCoroutineAsync(sceneName);
        }
        catch (Exception e) when (!(e is OperationCanceledException))
        {
            Debug.LogError($"[LoadingScreen] Failed to load built-in scene '{sceneName}': {e}");
            SetStatus($"Failed to load built-in scene{FormatSceneSuffix(sceneName)}");
            HideLoadingUI();
            throw;
        }
    }

    private async Task LoadBuiltInSceneCoroutineAsync(string sceneName)
    {
        AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName);

        if (operation == null)
        {
            Debug.LogError($"[LoadingScreen] SceneManager failed to start loading scene '{sceneName}'. Make sure it exists in Build Settings.");
            SetStatus($"Failed to start built-in scene load{FormatSceneSuffix(sceneName)}");
            HideLoadingUI();
            return;
        }

        operation.allowSceneActivation = false;

        while (!operation.isDone)
        {
            ThrowIfCancelled();

            float progress = Mathf.Clamp01(operation.progress / 0.9f);
            SetProgress(progress);

            if (operation.progress < 0.9f)
                SetStatus($"Loading built-in scene{FormatSceneSuffix(sceneName)} ({Mathf.RoundToInt(progress * 100f)}%)");
            else
                SetStatus($"Activating built-in scene{FormatSceneSuffix(sceneName)}");

            if (operation.progress >= 0.9f)
                operation.allowSceneActivation = true;

            await Task.Yield();
        }

        SetProgress(1f);
        SetStatus($"Scene loaded{FormatSceneSuffix(sceneName)}");
        HideLoadingUI();
    }

    private void ShowLoadingUI()
    {
        if (loadingCanvas != null)
            loadingCanvas.SetActive(true);
    }

    private void HideLoadingUI()
    {
        if (loadingCanvas != null)
            loadingCanvas.SetActive(false);
    }

    private void SetProgress(float value)
    {
        if (loadingSlider != null)
            loadingSlider.value = Mathf.Clamp01(value);
    }

    private void SetStatus(string message)
    {
#if UNITY_EDITOR
        // Editor-only: this runs every frame while loading and Debug.Log is costly in builds.
        if (showDetailedStatus)
            Debug.Log($"[LoadingScreen:UI] {message}");
#endif

        if (loadingStatusText != null && loadingStatusText.text != message)
            loadingStatusText.text = message;
    }

    private string FormatSceneSuffix(string sceneName)
    {
        if (!includeSceneNameInStatus || string.IsNullOrWhiteSpace(sceneName))
            return string.Empty;

        return $" '{sceneName}'";
    }

    private void NormalizeWeights()
    {
        float total = sceneDownloadWeight + sceneLoadWeight;

        if (total <= 0f)
        {
            sceneDownloadWeight = 0.35f;
            sceneLoadWeight = 0.65f;
            return;
        }

        sceneDownloadWeight /= total;
        sceneLoadWeight /= total;
    }

    private void SetupCanvasMode()
    {
        bool xrActive =
            XRGeneralSettings.Instance != null &&
            XRGeneralSettings.Instance.Manager != null &&
            XRGeneralSettings.Instance.Manager.activeLoader != null;

        if (xrActive && cameraTransform != null && loadingCanvas != null)
        {
            Debug.Log("[LoadingScreen] XR canvas setup");
            SetupCanvasForXR();
        }
    }

    private void SetupCanvasForXR()
    {
        if (loadingCanvas == null || cameraTransform == null)
            return;

        Canvas canvas = loadingCanvas.GetComponent<Canvas>();
        RectTransform rect = loadingCanvas.GetComponent<RectTransform>();

        if (canvas == null || rect == null)
            return;

        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        rect.sizeDelta = new Vector2(1920, 1620);
        loadingCanvas.transform.localScale = Vector3.one * 0.001f * scale;

        if (rect.pivot != new Vector2(0.5f, 0.5f))
        {
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            Debug.Log("[LoadingScreen] RectTransform pivot forced to center and anchoredPosition cleared.");
        }

        if (!lockToCamera)
            loadingCanvas.transform.SetPositionAndRotation(lockedPositionOffset, Quaternion.identity);
    }

    private void LateUpdate()
    {
        if (!lockToCamera || loadingCanvas == null || cameraTransform == null)
            return;

        Vector3 targetPosition =
            cameraTransform.position +
            cameraTransform.forward * followCanvasDistance +
            cameraTransform.up * followCanvasVerticalOffset;

        Quaternion targetRotation = Quaternion.LookRotation(cameraTransform.forward, cameraTransform.up);
        loadingCanvas.transform.SetPositionAndRotation(targetPosition, targetRotation);

        if (debugFakeLoad)
            Debug.DrawLine(cameraTransform.position, targetPosition, Color.cyan);
    }

    private IEnumerator FakeLoadScene(string sceneName)
    {
        ShowLoadingUI();
        SetStatus($"Debug fake load{FormatSceneSuffix(sceneName)}");

        float timer = 0f;

        while (timer < debugDelay)
        {
            if (_cancelRequested)
            {
                SetStatus($"Debug fake load cancelled{FormatSceneSuffix(sceneName)}");
                HideLoadingUI();
                yield break;
            }

            timer += Time.deltaTime;
            float progress = Mathf.Clamp01(timer / debugDelay);

            SetProgress(progress);
            SetStatus($"Debug fake load{FormatSceneSuffix(sceneName)} ({Mathf.RoundToInt(progress * 100f)}%)");

            yield return null;
        }

        SceneManager.LoadScene(sceneName);
        HideLoadingUI();
    }

    private string FormatBytes(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} B";
        if (bytes < 1024 * 1024)
            return $"{bytes / 1024f:0.0} KB";
        if (bytes < 1024 * 1024 * 1024)
            return $"{bytes / (1024f * 1024f):0.0} MB";

        return $"{bytes / (1024f * 1024f * 1024f):0.00} GB";
    }

    public void SetCameraTransform(Transform newCameraTransform)
    {
        cameraTransform = newCameraTransform;

        if (cameraTransform == null)
        {
            Debug.LogWarning("[LoadingScreen] Camera transform is null, using Camera.main instead.");
            cameraTransform = Camera.main != null ? Camera.main.transform : null;
        }
    }
}
