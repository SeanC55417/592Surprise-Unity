using UnityEngine;

public class Microscope : MonoBehaviour
{
    
    public GameObject sampleGameObject;
    public Transform loadingTarget;
    public GameObject microscopeView;
    public bool microscopeActive = true;
    private PickupObject pickupObject;
    private bool viewing = false;
    private bool isSampleLoaded;
    private GameManager gameManager;

    void Start()
    {
        pickupObject = FindFirstObjectByType<PickupObject>();
        microscopeView.SetActive(viewing);
        gameManager = FindAnyObjectByType<GameManager>();
    }
    // void Update()
    // {
    //     if (viewing)
    //     {
    //         if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Q))
    //         {
    //             viewing = false;
    //             ViewToggle();
    //         }
    //     }
    // }

    void OnTriggerEnter(Collider other)
    {
        if (other.gameObject == sampleGameObject && microscopeActive)
        {
            // PickupObject is the old PC grab script and isn't in every scene; without it this used to
            // throw here and stop, so keep that outcome without the exception.
            if (!gameManager.IsVR)
            {
                if (pickupObject == null) return;
                pickupObject.Take();
            }
            sampleGameObject.transform.SetParent(null);
            sampleGameObject.transform.SetLocalPositionAndRotation(loadingTarget.position, loadingTarget.rotation);
            isSampleLoaded = true;
        }
    }

    public void ViewToggle()
    {
        if (microscopeActive){
            viewing = !viewing;
            microscopeView.SetActive(viewing);
        }
    }

    public bool IsSampleLoaded()
    {
        return isSampleLoaded;
    }

    public bool IsViewing()
    {
        return viewing;
    }
}
