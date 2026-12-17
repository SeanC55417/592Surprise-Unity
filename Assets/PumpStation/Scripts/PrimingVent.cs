using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Priming the pump through its air cock: the handle turns open, water shows at the spout, then the handle
/// turns closed again and onPrimed fires.
/// </summary>
public class PrimingVent : MonoBehaviour
{
    [SerializeField] private Transform handle;
    [SerializeField] private Vector3 localAxis = Vector3.up;
    [SerializeField] private float openDegrees = 90f;
    [SerializeField] private float turnSeconds = 0.4f;
    [Tooltip("Shown while the vent is open, e.g. a small water trickle at the spout.")]
    [SerializeField] private GameObject waterShowing;
    [SerializeField] private float waterSeconds = 1.5f;

    public UnityEvent onPrimed = new();

    private bool _busy;

    private void Awake()
    {
        if (waterShowing != null) waterShowing.SetActive(false);
    }

    public void Prime()
    {
        if (_busy || handle == null) return;
        StartCoroutine(PrimeRoutine());
    }

    private IEnumerator PrimeRoutine()
    {
        _busy = true;
        Quaternion closed = handle.localRotation;
        Quaternion open = closed * Quaternion.AngleAxis(openDegrees, localAxis);

        yield return Turn(closed, open);
        if (waterShowing != null) waterShowing.SetActive(true);
        yield return new WaitForSeconds(waterSeconds);
        if (waterShowing != null) waterShowing.SetActive(false);
        yield return Turn(open, closed);

        _busy = false;
        onPrimed.Invoke();
    }

    private IEnumerator Turn(Quaternion from, Quaternion to)
    {
        for (float t = 0f; t < turnSeconds; t += Time.deltaTime)
        {
            handle.localRotation = Quaternion.Slerp(from, to, t / turnSeconds);
            yield return null;
        }
        handle.localRotation = to;
    }
}
