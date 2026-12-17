using UnityEngine;
using UnityEngine.Events;
using System.Collections;
using TMPro;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using UnityEngine.Rendering;

public class UIManager : MonoBehaviour
{
    public static UIManager Instance { get; private set; }
    private GameObject mainPanel;
    private TextMeshProUGUI mainText;

    [SerializeField] bool DebugMode = true;

    private void Awake()
    {
        // Each lab scene brings its own UIManager on its "Managers" root, which also holds that scene's
        // SceneSequenceManager. The newest scene's one wins. (It used to be DontDestroyOnLoad, so the second lab
        // loaded in a run destroyed its own Managers root, sequence included.)
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        if (DebugMode) return;

        mainPanel = GameObject.FindWithTag("MainPanel");
        if (mainPanel == null)
            Debug.Log("MainPanel not found in scene!");

        mainText = GameObject.FindWithTag("MainText").GetComponent<TextMeshProUGUI>();;
        if (mainText == null)
            Debug.Log("MainText not found in scene!");
    }

    public void UpdateMainText(string message)
    {
        if (mainText)
            mainText.text = message;
        else
            Debug.LogError("HUD text not found!");
    }

    // Alternate method opposed to setting button in scene, to convert all existing button to VR compatible
    public void ConvertAllSceneButtons()  
    {
        if (!GameManager.Instance.IsVR) return;
    
        foreach (Button button in FindObjectsByType<Button>(FindObjectsSortMode.None))
        {
            if (!button.gameObject.GetComponent<XRPokeFollowAffordance>())
            {
                button.gameObject.AddComponent<XRPokeFollowAffordance>();
            }
        }
        
    }

    public void AddUIClickFunctions(GameObject uiObject, params UnityAction[] calls)
    {
        if (uiObject == null)
        {
            Debug.LogError("UI Object is null in AddUIClickFunctions");
            return;
        }
        
        if (calls == null || calls.Length == 0)
        {
            Debug.LogError("No functions provided for AddUIClickFunctions");
            return;
        }

        AddOrAdjustBoxCollider(uiObject);  // Collider needed for UI interactions

        var uiButton = uiObject.GetComponent<Button>() ?? uiObject.AddComponent<Button>();
        foreach (var call in calls)
            uiButton.onClick.AddListener(call);
    
        if (GameManager.Instance.IsVR && !uiObject.TryGetComponent<XRPokeFollowAffordance>(out _))
        {
            uiObject.AddComponent<XRPokeFollowAffordance>();
        }
    }

    public void RemoveAllUIClickFunctions(GameObject uiObject)
    {
        if (uiObject == null)
        {
            Debug.LogError("UI Object is null in RemoveAllUIClickFunctions");
            return;
        }
        
        uiObject.GetComponent<Button>()?.onClick.RemoveAllListeners();
        
    }

    public void UIClickSetInteractable(GameObject uiObject, bool isEnabled)
    {
        if (uiObject == null)
        {
            Debug.LogError("UI Object is null in UIClickSetInteractable");
            return;
        }
    
        uiObject.GetComponent<Button>().interactable = isEnabled;
    }

    private void AddOrAdjustBoxCollider(GameObject uiObject)
    {
        if (uiObject.GetComponent<BoxCollider>() != null) return;

        if (uiObject.TryGetComponent(out RectTransform rectTransform)) // Set collider by transform dimensions
        {
            BoxCollider boxCollider = uiObject.AddComponent<BoxCollider>();
            boxCollider.size = rectTransform.rect.size;
            boxCollider.center = Vector3.zero;
        }
    }

#region Main UI Panel
    [SerializeField] protected float panelScaleDuration = 0.5f;

    public void MovePanel(Transform newLocation)
    {
        HidePanel();
        ShowPanel(newLocation);
    }

    private void HidePanel()
    {
        StartCoroutine(ScaleOverTime(mainPanel, Vector3.zero, panelScaleDuration));
    }

    private void ShowPanel(Transform newTransform)
    {
        if (newTransform == null) return;

        mainPanel.transform.SetLocalPositionAndRotation(newTransform.localPosition, newTransform.rotation);

        // Use original transform scale instead of forcing Vector3.one
        StartCoroutine(ScaleOverTime(mainPanel, newTransform.localScale, panelScaleDuration));
    }

    private IEnumerator ScaleOverTime(GameObject obj, Vector3 targetScale, float duration)
    {
        Vector3 initialScale = obj.transform.localScale;
        float time = 0;

        while (time < duration)
        {
            obj.transform.localScale = Vector3.Lerp(initialScale, targetScale, time / duration);
            time += Time.deltaTime;
            yield return null;
        }

        obj.transform.localScale = targetScale;
    }
#endregion
}
