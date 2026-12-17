using UnityEngine;

public class ToggleManualAction : MonoBehaviour
{
    [SerializeField] GameObject redBkg;
    [SerializeField] GameObject greenBkg;

    [SerializeField] bool enableAction = false;

    void Start()
    {
        ToggleAction();   
    }

    public void ToggleAction()
    {
        redBkg.SetActive(!enableAction);
        greenBkg.SetActive(enableAction);
        enableAction = !enableAction;
    }
}
