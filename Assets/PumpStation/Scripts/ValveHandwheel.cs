using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// A multi-turn handwheel valve. Openness runs 0 (closed) to 1 (fully open); moving between them turns the
/// wheel about its stem. The rest pose of the wheel is whatever startOpenness says.
/// </summary>
public class ValveHandwheel : MonoBehaviour
{
    [SerializeField] private Transform wheel;
    [SerializeField] private Vector3 localAxis = Vector3.up;
    [Tooltip("Wheel rotation from closed to fully open. Negative is counter-clockwise seen from above (the usual 'open' direction).")]
    [SerializeField] private float degreesClosedToOpen = -1080f;
    [Tooltip("Seconds to go from closed to fully open.")]
    [SerializeField] private float secondsClosedToOpen = 3f;
    [SerializeField, Range(0f, 1f)] private float startOpenness;

    public UnityEvent onMoveFinished = new();

    public float Openness { get; private set; }
    public bool IsMoving { get; private set; }

    private Quaternion _restRotation;

    private void Awake()
    {
        if (wheel == null) wheel = transform;
        _restRotation = wheel.localRotation;
        Openness = startOpenness;
    }

    public void OpenFully() => MoveTo(1f);
    public void OpenHalf() => MoveTo(0.5f);
    public void Close() => MoveTo(0f);

    public void MoveTo(float openness)
    {
        if (IsMoving) return;
        StartCoroutine(Move(Mathf.Clamp01(openness)));
    }

    private IEnumerator Move(float target)
    {
        IsMoving = true;
        float start = Openness;
        float seconds = Mathf.Abs(target - start) * secondsClosedToOpen;
        float t = 0f;

        while (t < seconds)
        {
            t += Time.deltaTime;
            Openness = Mathf.Lerp(start, target, Mathf.SmoothStep(0f, 1f, t / seconds));
            ApplyWheel();
            yield return null;
        }

        Openness = target;
        ApplyWheel();
        IsMoving = false;
        onMoveFinished.Invoke();
    }

    private void ApplyWheel()
    {
        float degrees = (Openness - startOpenness) * degreesClosedToOpen;
        wheel.localRotation = _restRotation * Quaternion.AngleAxis(degrees, localAxis);
    }
}
