using UnityEngine;

/// <summary>
/// Turns a gauge needle toward a value. The needle's rest pose is the zero mark; each unit turns it
/// degreesPerUnit about the local axis (2.7 deg/psi gives 270 deg for a 0-100 psi dial).
/// </summary>
public class GaugeNeedle : MonoBehaviour
{
    [Tooltip("Axis pointing out of the dial face, in the needle's local space.")]
    [SerializeField] private Vector3 localAxis = Vector3.forward;
    [Tooltip("Positive turns clockwise when the dial is seen from the front (Unity is left-handed).")]
    [SerializeField] private float degreesPerUnit = 2.7f;
    [SerializeField] private float minValue = 0f;
    [SerializeField] private float maxValue = 100f;
    [Tooltip("How quickly the needle follows the target (higher is snappier).")]
    [SerializeField] private float response = 3f;

    public float Target { get; set; }
    public float Value { get; private set; }

    private Quaternion _zeroRotation;

    private void Awake()
    {
        _zeroRotation = transform.localRotation;
    }

    public void SetImmediate(float value)
    {
        Target = value;
        Value = Mathf.Clamp(value, minValue, maxValue);
        Apply();
    }

    private void Update()
    {
        float target = Mathf.Clamp(Target, minValue, maxValue);
        Value = Mathf.Lerp(Value, target, 1f - Mathf.Exp(-response * Time.deltaTime));
        Apply();
    }

    private void Apply()
    {
        transform.localRotation = _zeroRotation * Quaternion.AngleAxis(Value * degreesPerUnit, localAxis);
    }
}
