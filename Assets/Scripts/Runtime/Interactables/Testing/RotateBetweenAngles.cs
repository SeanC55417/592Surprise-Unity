using UnityEngine;
using System.Collections;
using Unity.Mathematics;

public class RotateBetweenAngles : MonoBehaviour
{
    [SerializeField] private float minAngle = -30f; // Minimum rotation angle
    [SerializeField] private float maxAngle = 0f;   // Maximum rotation angle
    [SerializeField] private float rotationSpeed = 1f; // Rotation speed
    [SerializeField] private Axis rotationAxis = Axis.X; // Select rotation axis

    private Quaternion startingRotation; // Use UnityEngine.Quaternion
    private bool rotating = true;

    private enum Axis { X, Y, Z }; // Enum for selecting rotation axis

    private void Start()
    {
        startingRotation = transform.rotation; // Store the initial rotation
        StartCoroutine(RotateBackAndForth());
    }

    private IEnumerator RotateBackAndForth()
    {
        while (rotating)
        {
            // Rotate to max angle
            yield return StartCoroutine(RotateToAngle(maxAngle));

            // Rotate back to min angle
            yield return StartCoroutine(RotateToAngle(minAngle));
        }
    }

    private IEnumerator RotateToAngle(float targetAngle)
    {
        float currentAngle = GetCurrentAngle();
        float targetWorldAngle = GetWorldAngle(targetAngle);

        while (Mathf.Abs(currentAngle - targetWorldAngle) > 0.1f)
        {
            currentAngle = Mathf.MoveTowardsAngle(currentAngle, targetWorldAngle, rotationSpeed * Time.deltaTime);
            ApplyRotation(currentAngle);
            yield return null;
        }
    }

    private float GetCurrentAngle()
    {
        Vector3 eulerAngles = transform.eulerAngles;
        return rotationAxis switch
        {
            Axis.X => eulerAngles.x,
            Axis.Y => eulerAngles.y,
            Axis.Z => eulerAngles.z,
            _ => eulerAngles.z
        };
    }

    private float GetWorldAngle(float localAngle)
    {
        Vector3 eulerAngles = startingRotation.eulerAngles; // FIX: Convert quaternion to Vector3 Euler
        return rotationAxis switch
        {
            Axis.X => eulerAngles.x + localAngle,
            Axis.Y => eulerAngles.y + localAngle,
            Axis.Z => eulerAngles.z + localAngle,
            _ => eulerAngles.z + localAngle
        };
    }

    private void ApplyRotation(float angle)
    {
        Vector3 eulerAngles = startingRotation.eulerAngles; // FIX: Convert quaternion to Vector3 Euler
        Vector3 newRotation = rotationAxis switch
        {
            Axis.X => new Vector3(angle, eulerAngles.y, eulerAngles.z),
            Axis.Y => new Vector3(eulerAngles.x, angle, eulerAngles.z),
            Axis.Z => new Vector3(eulerAngles.x, eulerAngles.y, angle),
            _ => new Vector3(eulerAngles.x, eulerAngles.y, eulerAngles.z)
        };

        transform.rotation = Quaternion.Euler(newRotation);
    }
}
