using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The surprise for one lab. Put it on the object the surprise animates and point it at the Animator state
/// imported from Blender. Without that clip, a code-driven motion plays instead (hop, wobble, slide or shudder),
/// which also moves any objects in alsoMove (e.g. a flask sitting on the machine) by the same amount.
/// Every motion ends in exactly the pose it started in, so routine and surprise labs look identical afterwards.
/// </summary>
public class SurpriseAnimation : MonoBehaviour
{
    public enum Motion { Hop, Wobble, Slide, Shudder }

    [SerializeField] private Animator animator;
    [SerializeField] private string stateName = "Surprise";
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip surpriseClip;

    [Header("Code-driven motion (used when no Animator state is set)")]
    [SerializeField] private Motion motion = Motion.Hop;
    [Tooltip("Other objects that move with this one, such as the parts resting on it.")]
    public List<Transform> alsoMove = new();
    [SerializeField] private float hopHeight = 0.06f;
    [SerializeField] private float wiggleDegrees = 10f;
    [SerializeField] private int hops = 3;
    [SerializeField] private float placeholderSeconds = 1.2f;

    public void Configure(Motion newMotion, IEnumerable<Transform> extraTargets)
    {
        motion = newMotion;
        foreach (Transform t in extraTargets)
            if (t != null && t != transform && !alsoMove.Contains(t)) alsoMove.Add(t);
        if (motion != Motion.Hop) placeholderSeconds = 2f;
    }

    public void Play(float maxSeconds)
    {
        if (audioSource != null && surpriseClip != null)
            audioSource.PlayOneShot(surpriseClip);
        PlayEffect();

        if (animator != null && animator.HasState(0, Animator.StringToHash(stateName)))
        {
            animator.Play(stateName, 0, 0f);
            return;
        }

        StartCoroutine(PlayMotion(Mathf.Min(placeholderSeconds, maxSeconds)));
    }

    /// <summary>Sparks, smoke or splash from Resources/SurpriseFX/{scene name}, at a "SurpriseFXPoint" in the scene or on top of
    /// this object, sized to it (the prefabs are made for a 0.3 m object).</summary>
    private void PlayEffect()
    {
        var fx = Resources.Load<GameObject>("SurpriseFX/" + gameObject.scene.name);
        if (fx == null) return;
        var renderers = GetComponentsInChildren<Renderer>();
        var b = new Bounds(transform.position, Vector3.one * 0.3f);
        for (int i = 0; i < renderers.Length; i++) if (i == 0) b = renderers[0].bounds; else b.Encapsulate(renderers[i].bounds);
        GameObject point = GameObject.Find("SurpriseFXPoint");
        var go = Instantiate(fx, point != null ? point.transform.position : b.center + Vector3.up * b.extents.y, Quaternion.identity);
        go.transform.localScale = Vector3.one * Mathf.Clamp(Mathf.Max(b.size.x, b.size.z) / 0.3f, 0.5f, 6f);
        Destroy(go, 6f);
    }

    private IEnumerator PlayMotion(float seconds)
    {
        var targets = new List<Transform> { transform };
        targets.AddRange(alsoMove.FindAll(t => t != null));
        var startPos = targets.ConvertAll(t => t.position);
        var startRot = targets.ConvertAll(t => t.rotation);
        Vector3 side = transform.right;

        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            Offset(t / seconds, side, out Vector3 move, out Quaternion turn);
            for (int i = 0; i < targets.Count; i++)
            {
                // Everything turns about this object's pivot, so parts resting on it stay put relative to it.
                targets[i].position = startPos[0] + turn * (startPos[i] - startPos[0]) + move;
                targets[i].rotation = turn * startRot[i];
            }
            yield return null;
        }

        for (int i = 0; i < targets.Count; i++)
            targets[i].SetPositionAndRotation(startPos[i], startRot[i]);
    }

    /// <summary>World-space move and turn at normalized time n (0..1). All are zero at n = 1.</summary>
    private void Offset(float n, Vector3 side, out Vector3 move, out Quaternion turn)
    {
        float fade = 1f - n;
        switch (motion)
        {
            case Motion.Wobble: // tilts in a little circle, like a top about to settle
            {
                float a = n * Mathf.PI * 2f * hops;
                Vector3 axis = Quaternion.AngleAxis(a * Mathf.Rad2Deg, Vector3.up) * side;
                turn = Quaternion.AngleAxis(wiggleDegrees * 0.4f * fade, axis); // small tilt: tall machines swing far at the top
                move = (Mathf.Cos(a) * side + Mathf.Sin(a) * Vector3.Cross(side, Vector3.up)) * (hopHeight * 0.3f * fade);
                return;
            }
            case Motion.Slide: // scoots a few cm sideways with a wiggle, then slides back
            {
                float s = Mathf.Sin(n * Mathf.PI);
                move = side * (hopHeight * s) + Vector3.up * (Mathf.Abs(Mathf.Sin(n * Mathf.PI * hops * 2f)) * 0.008f * fade);
                turn = Quaternion.AngleAxis(Mathf.Sin(n * Mathf.PI * hops * 2f) * wiggleDegrees * s, Vector3.up);
                return;
            }
            case Motion.Shudder: // fast small shake with one hop
            {
                float shake = Mathf.Sin(n * Mathf.PI * 30f) * 0.006f * fade;
                move = side * shake + Vector3.up * (Mathf.Sin(Mathf.Clamp01(n * 2f) * Mathf.PI) * hopHeight * 0.6f);
                turn = Quaternion.AngleAxis(Mathf.Sin(n * Mathf.PI * 24f) * wiggleDegrees * 0.3f * fade, Vector3.forward);
                return;
            }
            default: // Hop: the original placeholder
            {
                float hop = Mathf.Abs(Mathf.Sin(n * Mathf.PI * hops)) * fade;
                move = Vector3.up * (hop * hopHeight);
                turn = Quaternion.AngleAxis(Mathf.Sin(n * Mathf.PI * hops * 2f) * wiggleDegrees * fade, Vector3.up);
                return;
            }
        }
    }
}
