using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ContextActionUI : MonoBehaviour
{
    private static UnityEngine.Object poiPromptOwner;
    private static string poiPromptText;

    [Header("References")]
    [SerializeField] private TMP_Text contextText;
    [SerializeField] private Camera targetCamera;

    [Header("Raycast")]
    [SerializeField] private float rayRange = 5f;
    [SerializeField] private LayerMask lookMask;

    private bool _isEquipped;
    private bool _isDragging;

    private readonly StringBuilder _builder = new StringBuilder(256);

    private void Awake()
    {
        if (contextText == null)
            contextText = GetComponent<TMP_Text>();

        if (targetCamera == null)
            targetCamera = Camera.main;

        if (lookMask == 0)
            lookMask = LayerMask.GetMask("Default", "UI", "Menu");
    }

    private void OnEnable()
    {
        PlayerEvents.PlayerEquippedObject.AddListener(OnEquipped);
        PlayerEvents.PlayerUnquippedObject.AddListener(OnUnequipped);
        PlayerEvents.PlayerGrabbedObject.AddListener(OnGrabbed);
        PlayerEvents.PlayerDroppedObject.AddListener(OnDropped);
    }

    private void OnDisable()
    {
        PlayerEvents.PlayerEquippedObject.RemoveListener(OnEquipped);
        PlayerEvents.PlayerUnquippedObject.RemoveListener(OnUnequipped);
        PlayerEvents.PlayerGrabbedObject.RemoveListener(OnGrabbed);
        PlayerEvents.PlayerDroppedObject.RemoveListener(OnDropped);
    }

    private void Update()
    {
        if (contextText == null || targetCamera == null) return;
        UpdateContextText();
    }

    private void UpdateContextText()
    {
        GrabbableObject grabbable = null;
        bool lookingAtInteractable = false;

        if (Physics.Raycast(targetCamera.transform.position, targetCamera.transform.forward, out RaycastHit hit,
                rayRange, lookMask, QueryTriggerInteraction.Ignore))
        {
            grabbable = hit.collider.GetComponentInParent<GrabbableObject>();

            if (hit.collider.GetComponentInParent<Button>() != null ||
                hit.collider.GetComponentInParent<Toggle>() != null ||
                hit.collider.GetComponentInParent<IClickable>() != null)
            {
                lookingAtInteractable = true;
            }
        }

        _builder.Clear();

        if (_isEquipped)
            _builder.AppendLine("Drop - [E]");

        if (!lookingAtInteractable && !_isDragging && grabbable != null && !grabbable.broken)
        {
            if (!_isEquipped && grabbable.canEquip)
                _builder.AppendLine("Equip - [E]");
            if (grabbable.canGrab)
                _builder.AppendLine("Drag - [LMB Hold]");
        }

        if (_isDragging)
            _builder.AppendLine("Push/Pull - [Scroll]");

        if (lookingAtInteractable)
            _builder.AppendLine("Interact - [LMB Click]");

        if (!string.IsNullOrEmpty(poiPromptText))
            _builder.AppendLine(poiPromptText);

        string text = _builder.ToString().TrimEnd();
        contextText.text = text;
        contextText.gameObject.SetActive(text.Length > 0);
    }

    public static void ShowPOIPrompt(UnityEngine.Object owner, string promptText)
    {
        poiPromptOwner = owner;
        poiPromptText = promptText;
    }

    public static void HidePOIPrompt(UnityEngine.Object owner)
    {
        if (poiPromptOwner != owner) return;

        poiPromptOwner = null;
        poiPromptText = null;
    }

    private void OnEquipped(GameObject obj) => _isEquipped = true;
    private void OnUnequipped(GameObject obj) => _isEquipped = false;
    private void OnGrabbed(GameObject obj) => _isDragging = true;
    private void OnDropped(GameObject obj) => _isDragging = false;
}
