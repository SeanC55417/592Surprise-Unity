using UnityEngine;
using UnityEngine.Events;
using System.Collections;
using System.Linq;

public class EquipAction : MonoBehaviour
{
    [System.Serializable]
    public struct ActionItem
    {
        public bool active;
        public GameObject target;
        public UnityEvent onUse;
    }

    [Header("Interaction Setup")]
    public ActionItem[] actionItems;
    public bool interactableHitBased = true;

    [Header("Optional Sound Effect")]
    public AudioClip nudgeSound;
    public AudioSource audioSource;

    [Header("Nudge Settings")]
    public float nudgeDistance = 0.1f;
    public float nudgeDuration = 0.5f;
    public AnimationCurve nudgeCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);
    public bool useRotationEffect = true;
    public float nudgeRotationAmount = 5f;
    public bool useScaleEffect = false;
    public float nudgeScaleFactor = 0.05f;

    private bool isNudging = false;
    private Camera playerCamera;

    private async void Start()
    {
        playerCamera = await CameraHelper.WaitForMainCameraAsync();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!GameManager.Instance.IsVR) return;

        foreach (var item in actionItems)
        {
            if (item.active && IsSameHierarchyObject(other.gameObject, item.target))
            {
                Debug.Log($"Match found: {other.name} - {item.target.name}");
                item.onUse.Invoke();
                PlayerEvents.PlayerEquipAction?.Invoke(this, item.target);
                return;
            }
        }

        Debug.Log($"No match for trigger: {other.name} (root: {other.transform.root.name})");
    }

    public void ActionWithNudge()
    {
        StartCoroutine(ActionWithNudgeCoroutine());
    }

    public bool IsInInteractionListAndActive(GameObject obj)
    {
        return actionItems != null && actionItems.Any(item => item.target == obj && item.active);
    }

    public void EnableActionObject(GameObject go) => SetActionObjectActive(go, true);
    public void DisableActionObject(GameObject go) => SetActionObjectActive(go, false);

    public void SetActionObjectActive(GameObject obj, bool active)
    {
        if (actionItems == null || obj == null) return;

        for (int i = 0; i < actionItems.Length; i++)
        {
            if (actionItems[i].target == obj)
            {
                actionItems[i].active = active;
                Debug.Log($"{obj.name} set to {active}");
                return;
            }
        }

        Debug.LogError($"{obj.name} not found in {name}");
    }

    private IEnumerator ActionWithNudgeCoroutine()
    {
        yield return StartCoroutine(NudgeForwardAndBack());

        foreach (var item in actionItems)
        {
            if (item.active)
            {
                Debug.Log("Invoking action");
                item.onUse.Invoke();
                PlayerEvents.PlayerEquipAction?.Invoke(this, item.target);
            }
        }
    }

    private bool IsSameHierarchyObject(GameObject a, GameObject b)
    {
        return a == b || b.transform.IsChildOf(a.transform) || a.transform.IsChildOf(b.transform);
    }

    private void PlayNudgeSound()
    {
        if (nudgeSound != null && audioSource != null)
            audioSource.PlayOneShot(nudgeSound);
    }

    private IEnumerator WaitForCameraCoroutine()
    {
        while (Camera.main == null)
            yield return null;

        playerCamera = Camera.main;
    }

    private IEnumerator NudgeForwardAndBack()
    {
        if (isNudging)
            yield break;

        if (playerCamera == null)
            yield return WaitForCameraCoroutine();

        isNudging = true;
        float elapsed = 0f;
        transform.GetLocalPositionAndRotation(out Vector3 startPos, out Quaternion startRot);
        Vector3 startScale = transform.localScale;

        Vector3 forward = transform.parent.InverseTransformDirection(playerCamera.transform.forward);
        forward.y = 0;
        forward.Normalize();

        PlayNudgeSound();

        float forwardEnd = 0.4f * nudgeDuration;
        float holdEnd = 0.5f * nudgeDuration;

        while (elapsed < forwardEnd)
        {
            float t = elapsed / forwardEnd;
            float curve = nudgeCurve.Evaluate(t);
            transform.localPosition = startPos + curve * nudgeDistance * forward;

            if (useRotationEffect)
            {
                Vector3 axis = Vector3.Cross(Vector3.up, forward).normalized;
                transform.localRotation = Quaternion.AngleAxis(nudgeRotationAmount * curve, axis) * startRot;
            }

            if (useScaleEffect)
            {
                float scale = 1f + nudgeScaleFactor * Mathf.Sin(curve * Mathf.PI);
                transform.localScale = startScale * scale;
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        transform.localPosition = startPos + forward * nudgeDistance;

        while (elapsed < holdEnd)
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        while (elapsed < nudgeDuration)
        {
            float t = (elapsed - holdEnd) / (nudgeDuration - holdEnd);
            float curve = nudgeCurve.Evaluate(t);

            Vector3 fullExtension = startPos + forward * nudgeDistance;
            transform.localPosition = Vector3.Lerp(fullExtension, startPos, curve);

            if (useRotationEffect)
            {
                Vector3 axis = Vector3.Cross(Vector3.up, forward).normalized;
                float angle = nudgeRotationAmount * (1 - curve);
                transform.localRotation = Quaternion.AngleAxis(angle, axis) * startRot;
            }

            if (useScaleEffect)
            {
                float scale = 1f + nudgeScaleFactor * (1 - curve);
                transform.localScale = startScale * scale;
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        transform.SetLocalPositionAndRotation(startPos, startRot);
        transform.localScale = startScale;

        isNudging = false;
    }
}
