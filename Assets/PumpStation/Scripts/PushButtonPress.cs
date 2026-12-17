using System.Collections;
using UnityEngine;

/// <summary>Small press-and-release motion for a push button cap.</summary>
public class PushButtonPress : MonoBehaviour
{
    [Tooltip("Direction the cap travels when pressed, in the button's own local space.")]
    [SerializeField] private Vector3 localPressDirection = Vector3.back;
    [SerializeField] private float travel = 0.004f;
    [SerializeField] private float seconds = 0.15f;

    private Vector3 _rest;
    private bool _busy;

    private void Awake()
    {
        _rest = transform.localPosition;
    }

    public void Press()
    {
        if (!_busy) StartCoroutine(PressRoutine());
    }

    private IEnumerator PressRoutine()
    {
        _busy = true;
        Vector3 pressed = _rest + transform.localRotation * localPressDirection.normalized * travel;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            transform.localPosition = Vector3.Lerp(_rest, pressed, Mathf.PingPong(2f * t / seconds, 1f));
            yield return null;
        }
        transform.localPosition = _rest;
        _busy = false;
    }
}
