using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class WaterBath : SequenceStep
{
    [Header("Object References")]
    [SerializeField] private GameObject trypsin;
    [SerializeField] private GameObject medium;
    [SerializeField] private GameObject floatArea;
    [SerializeField] private Collider waterArea;
    [SerializeField] private Transform UIPanelFidgeLocation;

    [Header("UI Elements")]
    [SerializeField] private GameObject heatStartBtn;
    [SerializeField] private Image heatProgressBar;
    
    [Header("Audio Elements")]
    [SerializeField] private AudioClip ding;

    [Header("State Variables")]
    private bool trypsinHeated, mediumHeated;
    private const float HEATING_DURATION = 3f;

    public override void StepFixedUpdate()
    {
        throw new System.NotImplementedException();
    }

    public override void Cleanup() => UIManager.Instance.RemoveAllUIClickFunctions(heatStartBtn);

    public override void InitializeStep() {
        PostInstruction("Place the Trypsin and Medium from the fridge into the water heater and warm reagents");
        UIManager.Instance.MovePanel(UIPanelFidgeLocation);
        UIManager.Instance.AddUIClickFunctions(heatStartBtn, StartHeatingProgress);
    }

    public override void StepUpdate()
    {
        throw new System.NotImplementedException();
    }

    private void StartHeatingProgress()
    {
        UIManager.Instance.UIClickSetInteractable(heatStartBtn, false);
        
        bool trypsinInside = IsObjectInsideWaterBath(trypsin);
        bool mediumInside = IsObjectInsideWaterBath(medium);

        trypsinHeated |= trypsinInside;
        mediumHeated |= mediumInside;

        if (trypsinInside || mediumInside)
            StartCoroutine(HeatingCoroutine());
        else
            UIManager.Instance.UIClickSetInteractable(heatStartBtn, true);
    }

    private IEnumerator HeatingCoroutine()
    {
        heatProgressBar.fillAmount = 0f;
        for (float elapsedTime = 0f; elapsedTime < HEATING_DURATION; elapsedTime += Time.deltaTime)
        {
            heatProgressBar.fillAmount = elapsedTime / HEATING_DURATION;
            yield return null;
        }

        heatProgressBar.fillAmount = 0f;
        audioSource.PlayOneShot(ding);
        UIManager.Instance.UIClickSetInteractable(heatStartBtn, true);

        List<GameObject> objectsInside = new();
        if (IsObjectInsideWaterBath(trypsin)) objectsInside.Add(trypsin);
        if (IsObjectInsideWaterBath(medium)) objectsInside.Add(medium);

        if (objectsInside.Count > 0) FloatObjectsInsideCollider(objectsInside);
        if (trypsinHeated && mediumHeated) 
            CompleteStep();
    }

    private bool IsObjectInsideWaterBath(GameObject obj) =>
        obj && obj.TryGetComponent(out Collider objCollider) && waterArea.bounds.Intersects(objCollider.bounds);

    private void FloatObjectsInsideCollider(List<GameObject> objs)
    {
        Bounds bounds = floatArea.GetComponent<Collider>().bounds;
        float margin = Mathf.Abs((bounds.max.x - bounds.min.x) / (objs.Count + 1)), currentX = bounds.min.x;
        Vector3 area = floatArea.transform.position;

        foreach (var item in objs)
        {
            currentX += margin; 
            item.transform.position = new Vector3(currentX, area.y, area.z);
            
            if (item.TryGetComponent(out Rigidbody rb))
            {
                rb.useGravity = false;
                rb.angularVelocity = new Vector3 (
                    Random.Range(0.25f, 1f), 
                    Random.Range(0.25f, 1f), 
                    Random.Range(0.25f, 1f)
                );
            }
        }
    }
}
