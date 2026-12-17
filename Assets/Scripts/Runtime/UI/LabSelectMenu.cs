using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;

/// <summary>
/// Lab select menu: picks the VR rig or the desktop camera, then loads a lab when a button is pressed.
/// No login or session is needed.
/// </summary>
public class LabSelectMenu : MonoBehaviour
{
    [SerializeField] private GameObject xrRig;
    [SerializeField] private Camera xrCamera;
    [SerializeField] private GameObject desktopCamera;
    [SerializeField] private Canvas menuCanvas;

    private bool _loading;

    private void Awake()
    {
        bool isVR = XRGeneralSettings.Instance != null
                    && XRGeneralSettings.Instance.Manager != null
                    && XRGeneralSettings.Instance.Manager.activeLoader != null;

        if (xrRig != null) xrRig.SetActive(isVR);
        if (desktopCamera != null) desktopCamera.SetActive(!isVR);

        if (menuCanvas != null)
        {
            menuCanvas.worldCamera = isVR
                ? xrCamera
                : desktopCamera != null ? desktopCamera.GetComponent<Camera>() : null;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void LoadLab(string sceneName)
    {
        if (_loading || string.IsNullOrEmpty(sceneName)) return;

        _loading = true;
        SceneManager.LoadScene(sceneName);
    }
}
