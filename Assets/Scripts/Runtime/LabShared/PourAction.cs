using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// One pour from the container this sits on into another (bottle into beaker, beaker into bucket...). Pour() moves the
/// container to pourPose (tilted over the target), shows the stream while liquid moves from sourceLiquid to
/// targetLiquid, then sets the container down at setDownPose. Liquids are meshes with their pivot at the bottom,
/// filled by scaling local Y (0 = empty, 1 = full mesh). Add one PourAction per pour and wire Pour() to the snap or
/// click that starts it. The container can be picked up again afterwards when regrabbable is on.
/// </summary>
public class PourAction : MonoBehaviour
{
    [SerializeField] private Transform pourPose;
    [SerializeField] private Transform setDownPose;
    [SerializeField] private Transform sourceLiquid;
    [SerializeField] private float sourceLevelAfter;
    [SerializeField] private Transform targetLiquid;
    [SerializeField] private float targetLevelAfter = 1f;
    [SerializeField] private GameObject stream;
    [SerializeField] private float moveSeconds = 0.5f;
    [SerializeField] private float pourSeconds = 1.5f;
    [SerializeField] private bool regrabbable = true;
    public UnityEvent onPoured = new();

    public static void SetLevel(Transform liquid, float level)
    {
        if (liquid == null) return;
        Vector3 s = liquid.localScale;
        liquid.localScale = new Vector3(s.x, Mathf.Max(level, 0.0001f), s.z);
    }

    public void Pour()
    {
        StopAllCoroutines();
        StartCoroutine(Run());
    }

    private IEnumerator Run()
    {
        var grab = GetComponent<GrabbableObject>();
        var rb = GetComponent<Rigidbody>();
        if (grab != null) grab.canGrab = false;
        if (rb != null) rb.isKinematic = true;

        if (pourPose != null) yield return Move(pourPose);
        if (stream != null) stream.SetActive(true);
        float s0 = sourceLiquid != null ? sourceLiquid.localScale.y : 0f;
        float t0 = targetLiquid != null ? targetLiquid.localScale.y : 0f;
        for (float t = 0f; t < pourSeconds; t += Time.deltaTime)
        {
            float n = Mathf.SmoothStep(0f, 1f, t / pourSeconds);
            SetLevel(sourceLiquid, Mathf.Lerp(s0, sourceLevelAfter, n));
            SetLevel(targetLiquid, Mathf.Lerp(t0, targetLevelAfter, n));
            yield return null;
        }
        SetLevel(sourceLiquid, sourceLevelAfter);
        SetLevel(targetLiquid, targetLevelAfter);
        if (stream != null) stream.SetActive(false);
        if (setDownPose != null) yield return Move(setDownPose);

        if (grab != null)
        {
            grab.inSnapPosition = false;
            grab.canSnap = true;
            grab.canGrab = regrabbable;
        }
        onPoured.Invoke();
    }

    private IEnumerator Move(Transform to)
    {
        Vector3 p0 = transform.position;
        Quaternion r0 = transform.rotation;
        for (float t = 0f; t < moveSeconds; t += Time.deltaTime)
        {
            float n = Mathf.SmoothStep(0f, 1f, t / moveSeconds);
            transform.SetPositionAndRotation(Vector3.Lerp(p0, to.position, n), Quaternion.Slerp(r0, to.rotation, n));
            yield return null;
        }
        transform.SetPositionAndRotation(to.position, to.rotation);
    }
}
