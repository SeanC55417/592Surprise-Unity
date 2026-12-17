using UnityEngine;
using Unity.Netcode;

public class LiquidTransferring : NetworkBehaviour
{
    public Renderer cap;
    public GameObject container;
    public GameObject pipette;
    public float amountPipette;
    public float amountContainer;
    public bool LiquidTransferringActive = true;

    private Material containerMaterial;
    private Material pipetteMaterial;
    private bool pipetteInCollider = false;
    private bool hasClicked = false;

    private GameManager gameManager;

    // Network variables for syncing fill level and color
    private NetworkVariable<float> containerFillLevel = new NetworkVariable<float>(0.5f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private NetworkVariable<Color> containerColor = new NetworkVariable<Color>(Color.red, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    void Start()
    {
        gameManager = FindAnyObjectByType<GameManager>();

        if (container != null)
        {
            containerMaterial = container.GetComponent<Renderer>().material;
        }
        if (pipette != null)
        {
            pipetteMaterial = pipette.GetComponent<Renderer>().material;
        }
        
        // Apply the initial synced values
        ApplyMaterialProperties();
        
        // Listen for changes
        containerFillLevel.OnValueChanged += OnFillLevelChanged;
        containerColor.OnValueChanged += OnColorChanged;
    }

    void Update()
    {
        if (LiquidTransferringActive && !gameManager.IsVR)
        {
            CheckHoveringContainer();
        }

        if (LiquidTransferringActive && gameManager.IsVR)
        {
            if (pipetteInCollider)
            {
                if (!hasClicked)
                {
                    hasClicked = true;
                    LiquidTransferringActive = false;
                    RequestLiquidTransferServerRpc();
                }
            }
            else
            {
                hasClicked = false;
            }
        }
    }

    void CheckHoveringContainer()
    {
        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        if (Physics.Raycast(ray, out RaycastHit hit, Mathf.Infinity, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.gameObject == container)
            {
                cap.enabled = false;
                if (Input.GetMouseButtonDown(0))
                {
                    RequestLiquidTransferServerRpc();
                }
                return;
            }
        }
        cap.enabled = true;
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.gameObject == pipette && gameManager.IsVR)
        {
            pipetteInCollider = true;
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (other.gameObject == pipette && gameManager.IsVR)
        {
            pipetteInCollider = false;
            hasClicked = false;
        }
    }

    [ServerRpc]
    void RequestLiquidTransferServerRpc()
    {
        if (containerMaterial != null && pipetteMaterial != null)
        {
            // Blend the colors based on transfer amount
            Color newContainerColor = BlendColors(containerColor.Value, pipetteMaterial.GetColor("_LiquidColor"), amountPipette);
            float newContainerLevel = Mathf.Clamp(containerFillLevel.Value + amountPipette, 0, 1);

            // Update network variables (Server Only)
            containerFillLevel.Value = newContainerLevel;
            containerColor.Value = newContainerColor;
        }
    }

    void OnFillLevelChanged(float oldLevel, float newLevel)
    {
        containerMaterial.SetFloat("_FillLevel", newLevel);
    }

    void OnColorChanged(Color oldColor, Color newColor)
    {
        containerMaterial.SetColor("_LiquidColor", newColor);
    }

    void ApplyMaterialProperties()
    {
        if (containerMaterial != null)
        {
            containerMaterial.SetFloat("_FillLevel", containerFillLevel.Value);
            containerMaterial.SetColor("_LiquidColor", containerColor.Value);
        }
    }

    Color BlendColors(Color baseColor, Color mixColor, float amount)
    {
        return Color.Lerp(baseColor, mixColor, amount);
    }
}
