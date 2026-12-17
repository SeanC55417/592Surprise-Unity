using UnityEngine;
using UnityEngine.SceneManagement;

// Loads the background garden scene additively behind the lab.
// The original project loaded it through Addressables; here it is a regular Build Settings scene.
public class LoadBkgGarden : MonoBehaviour
{
    private const string SceneName = "Bkg_Garden";

    private void Awake()
    {
        if (IsSceneAlreadyLoaded(SceneName))
        {
            Debug.Log($"[LoadBkgGarden] Scene '{SceneName}' is already loaded. Skipping.");
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(SceneName))
        {
            Debug.LogError($"[LoadBkgGarden] Scene '{SceneName}' is not in Build Settings.");
            return;
        }

        var operation = SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Additive);
        if (operation != null)
        {
            operation.completed += _ => Debug.Log($"[LoadBkgGarden] Scene '{SceneName}' loaded.");
        }
    }

    private bool IsSceneAlreadyLoaded(string sceneName)
    {
        Scene scene = SceneManager.GetSceneByName(sceneName);
        return scene.IsValid() && scene.isLoaded;
    }
}
