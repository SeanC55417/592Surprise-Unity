using UnityEngine;
using UnityEngine.Events;

public class SpinController : MonoBehaviour
{
    public enum SpinAxis { X, Y, Z }

    [Header("Spin Settings")]
    [Tooltip("Axis on which the object will spin.")]
    public SpinAxis spinAxis = SpinAxis.Y;

    [Tooltip("Rotation speed in degrees per second.")]
    public float speed = 360f;

    [Tooltip("Duration in seconds for how long the object spins. Set to 0 for infinite spin.")]
    public float duration = 0f;

    [Header("Events")]
    [Tooltip("Event triggered when the spin completes (if duration > 0).")]
    public UnityEvent onSpinComplete;

    private float elapsedTime = 0f;
    private bool isSpinning = false;

    private void Update()
    {
        if (!isSpinning) return;

        float deltaRotation = speed * Time.deltaTime;
        Vector3 rotationVector = GetRotationVector(deltaRotation);
        transform.Rotate(rotationVector);

        if (duration > 0f)
        {
            elapsedTime += Time.deltaTime;
            if (elapsedTime >= duration)
            {
                isSpinning = false;
                onSpinComplete?.Invoke();
            }
        }
    }

    /// <summary>
    /// Starts the spinning motion.
    /// </summary>
    public void StartSpinning()
    {
        elapsedTime = 0f;
        isSpinning = true;
    }

    /// <summary>
    /// Stops the spinning motion immediately.
    /// </summary>
    public void StopSpinning()
    {
        isSpinning = false;
    }

    /// <summary>
    /// Returns the appropriate rotation vector based on the selected spin axis.
    /// </summary>
    private Vector3 GetRotationVector(float deltaRotation)
    {
        return spinAxis switch
        {
            SpinAxis.X => new Vector3(deltaRotation, 0f, 0f),
            SpinAxis.Y => new Vector3(0f, deltaRotation, 0f),
            SpinAxis.Z => new Vector3(0f, 0f, deltaRotation),
            _ => Vector3.zero
        };
    }
}
