using System;
using UnityEngine;

public class POICam : MonoBehaviour
{
    public float moveDuration = 1.0f;
    public GameObject HUD;

    private Vector3? cachedCamPosition;
    private Quaternion? cachedCamRotation;
    

    public void SmoothCameraMove(Transform snapPosition = null)
    {
        HUD.SetActive(false);
        
        if (Camera.main != null)
        {
            Transform cameraTarget = snapPosition != null ? snapPosition : transform;

            // Cache the camera's current position and rotation
            cachedCamPosition = Camera.main.transform.position;
            cachedCamRotation = Camera.main.transform.rotation;
            StartCoroutine(MoveCameraCoroutine(Camera.main, cameraTarget.position, cameraTarget.rotation, moveDuration));
        }
        else
        {
            Debug.LogWarning("No main camera found in the scene.");
        }
    }

    public void ReturnCameraToCachedPosition()
    {
        HUD.SetActive(true);

        if (Camera.main != null && cachedCamPosition.HasValue && cachedCamRotation.HasValue)
        {
            StartCoroutine(MoveCameraCoroutine(Camera.main, cachedCamPosition.Value, cachedCamRotation.Value, moveDuration, true));
        }
        else
        {
            Debug.LogWarning("No cached camera position/rotation to return to.");
        }
    }

    private System.Collections.IEnumerator MoveCameraCoroutine(Camera cam, Vector3 endPos, Quaternion endRot, float duration, bool enablePlayerMov=false)
    {
        cam.transform.GetPositionAndRotation(out Vector3 startPos, out Quaternion startRot);
        float elapsed = 0f;
        while (elapsed < duration)
        {
            float t = Mathf.Clamp01(elapsed / duration);
            cam.transform.SetPositionAndRotation(Vector3.Lerp(startPos, endPos, t), Quaternion.Slerp(startRot, endRot, t));
            elapsed += Time.deltaTime;
            yield return null;
        }
        cam.transform.SetPositionAndRotation(endPos, endRot);
        if(enablePlayerMov)
        {
            PlayerEvents.SetPlayerCanMove.Invoke(true);
            this.gameObject.SetActive(false);
        }
    }
}
