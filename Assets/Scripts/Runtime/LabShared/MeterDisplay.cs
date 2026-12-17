using System.Collections;
using UnityEngine;

/// <summary>
/// A meter's number readout (pH meter, multimeter, balance...). ShowText puts up a fixed message; SettleTo makes the
/// number drift toward the value and then hold it, the way a real probe settles. Wire either to a UnityEvent.
/// </summary>
public class MeterDisplay : MonoBehaviour
{
    [SerializeField] private TMPro.TMP_Text display;
    [Tooltip("{0} is the value, e.g. \"pH {0:0.00}\" or \"{0:0.0} V\".")]
    [SerializeField] private string format = "{0:0.00}";
    [SerializeField] private float settleSeconds = 1.5f;
    [Tooltip("How far from the value the reading starts.")]
    [SerializeField] private float startOffset = 0.6f;
    [Tooltip("Text shown after the value once it is stable, e.g. a line break and \"STABLE\".")]
    [SerializeField] private string stableSuffix = "";

    private Coroutine _settle;

    public void ShowText(string text)
    {
        if (_settle != null) StopCoroutine(_settle);
        if (display != null) display.text = text;
    }

    public void SettleTo(float value)
    {
        if (_settle != null) StopCoroutine(_settle);
        _settle = StartCoroutine(Settle(value));
    }

    private IEnumerator Settle(float value)
    {
        for (float t = 0f; t < settleSeconds; t += Time.deltaTime)
        {
            float n = t / settleSeconds;
            float wobble = Mathf.Sin(t * 9f) * 0.15f * (1f - n);
            Write(value + startOffset * (1f - n) * (1f - n) + wobble * startOffset);
            yield return null;
        }
        Write(value);
        if (display != null) display.text += stableSuffix;
        _settle = null;
    }

    private void Write(float v)
    {
        if (display != null) display.text = string.Format(format, v);
    }
}
