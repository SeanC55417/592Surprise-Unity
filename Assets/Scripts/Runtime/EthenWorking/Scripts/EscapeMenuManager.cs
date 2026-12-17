using UnityEngine;
using UnityEngine.SceneManagement;

public class EscapeMenuManager : MonoBehaviour
{

    public void LoadMainMenu()
    {
        Debug.Log("Loading Main Menu");
        SceneManager.LoadScene("Menu");
    }


    public void RestartLevel()
    {
        Debug.Log("Restarting Scene");
        var curScene = SceneManager.GetActiveScene();
        SceneManager.LoadScene(curScene.name);
    }
}
