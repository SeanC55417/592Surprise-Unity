using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// The cuff pressure both groups see in the blood-pressure lab. Pump() squeezes the bulb and raises the gauge to
/// pumpTo; OpenSlowly() lets it fall at about 4 mmHg/s, the way a nurse releases it; Deflate() empties it.
/// While the pressure is between systolic and diastolic a soft tap plays with each heartbeat and the needle
/// twitches. NoteSystolic()/NoteDiastolic() only count once the player could have heard the first tap / the
/// last one, so clicking early does nothing.
/// </summary>
public class CuffPressure : MonoBehaviour
{
    [SerializeField] private GaugeNeedle needle;
    [SerializeField] private Transform bladder;
    [SerializeField] private float pumpTo = 160f;
    [SerializeField] private float systolic = 120f;
    [SerializeField] private float diastolic = 80f;
    [SerializeField] private float slowRate = 4f;      // mmHg per second while the valve is cracked open
    [SerializeField] private float fastRate = 45f;     // mmHg per second when deflating fully
    [SerializeField] private float heartRate = 72f;
    [SerializeField] private AudioSource tapSource;

    public UnityEvent onSystolicNoted = new();
    public UnityEvent onDiastolicNoted = new();

    public float Pressure { get; private set; }

    private float _rate;
    private float _beat;
    private bool _heardTap, _tapsStopped;

    private void Awake()
    {
        if (tapSource == null) tapSource = gameObject.AddComponent<AudioSource>();
        tapSource.playOnAwake = false;
        tapSource.spatialBlend = 0f;
        if (tapSource.clip == null) tapSource.clip = MakeTap();
    }

    public void Pump() => StartCoroutine(PumpRoutine());

    public void OpenSlowly() => _rate = slowRate;

    public void Deflate() => _rate = fastRate;

    public void NoteSystolic()
    {
        if (_heardTap) onSystolicNoted.Invoke();
    }

    public void NoteDiastolic()
    {
        if (_tapsStopped) onDiastolicNoted.Invoke();
    }

    private IEnumerator PumpRoutine()
    {
        _rate = 0f;
        Vector3 rest = bladder != null ? bladder.localScale : Vector3.one;
        const int squeezes = 5;
        const float each = 0.32f;
        float start = Pressure;
        for (int i = 0; i < squeezes; i++)
        {
            for (float t = 0f; t < each; t += Time.deltaTime)
            {
                float n = t / each;
                if (bladder != null) bladder.localScale = Vector3.Scale(rest, new Vector3(1f, 1f - 0.35f * Mathf.Sin(n * Mathf.PI), 1f));
                Pressure = Mathf.Lerp(start, pumpTo, (i + n) / squeezes);
                yield return null;
            }
        }
        if (bladder != null) bladder.localScale = rest;
        Pressure = pumpTo;
    }

    private void Update()
    {
        if (_rate > 0f && Pressure > 0f)
            Pressure = Mathf.Max(0f, Pressure - _rate * Time.deltaTime);

        bool inRange = _rate > 0f && Pressure <= systolic && Pressure >= diastolic;
        if (inRange)
        {
            _beat += Time.deltaTime;
            if (_beat >= 60f / heartRate)
            {
                _beat = 0f;
                _heardTap = true;
                tapSource.Play();
                if (needle != null) needle.SetImmediate(Pressure + 2f); // the needle twitches with each beat
            }
        }
        else
        {
            _beat = 60f / heartRate; // the first tap comes as soon as the pressure reaches systolic
        }
        if (_heardTap && Pressure < diastolic) _tapsStopped = true;

        if (needle != null) needle.Target = Pressure;
    }

    /// <summary>A soft low thump, so the lab needs no audio asset.</summary>
    private static AudioClip MakeTap()
    {
        const int rate = 22050;
        var data = new float[rate / 8];
        for (int i = 0; i < data.Length; i++)
        {
            float t = i / (float)rate;
            data[i] = Mathf.Sin(2f * Mathf.PI * 55f * t) * Mathf.Exp(-t * 40f) * 0.6f;
        }
        AudioClip clip = AudioClip.Create("KorotkoffTap", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
