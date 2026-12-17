using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class HingeController : MonoBehaviour
{
    public enum HingeDirection
    {
        Left,
        Right,
        Up,
        Down,
        Forward,
        Back,
    }

    [System.Serializable]
    public class Hinge
    {
        public Transform hingeTransform;
        public HingeDirection direction;
        public float openAngle = 90f; // The target angle when the hinge is fully open
        public float closeAngle = 0f; // The target angle when the hinge is fully closed
        [HideInInspector] public Quaternion initialRotation; // Store initial rotation
    }

    public List<Hinge> hinges = new List<Hinge>();
    public float rotationSpeed = 90f; // degrees per second

    private bool isOpen = false;
    private bool isAnimating = false; // To track if the animation is playing

    private bool initialized = false;
    private int pendingToggles = 0; // toggles asked for while a swing was still running

    private void Start()
    {
        Init();
    }

    // Store the initial rotation for each hinge (also when the first toggle comes before Start, e.g. from a step event).
    private void Init()
    {
        if (initialized) return;
        initialized = true;
        foreach (Hinge hinge in hinges)
        {
            if (hinge.hingeTransform != null)
            {
                hinge.initialRotation = hinge.hingeTransform.localRotation;
            }
        }
    }

    public void ToggleHinges()
    {
        Init();
        if (isAnimating)
        {
            // A second click while the door/dial is still moving (e.g. open, then the next step's close) used to be
            // dropped, leaving it in the wrong position; it now runs as soon as the current swing ends.
            pendingToggles++;
            return;
        }
        if (!isActiveAndEnabled)
        {
            // No coroutine on an inactive object: jump straight to the other end.
            SnapToggle();
            return;
        }
        StartCoroutine(AnimateHinges());
    }

    private void SnapToggle()
    {
        for (int i = 0; i < hinges.Count; i++)
        {
            if (hinges[i].hingeTransform == null) continue;
            float targetAngle = isOpen ? hinges[i].closeAngle : hinges[i].openAngle;
            hinges[i].hingeTransform.localRotation = hinges[i].initialRotation * Quaternion.AngleAxis(targetAngle, GetHingeAxis(hinges[i].direction));
        }
        isOpen = !isOpen;
    }

    private void OnDisable()
    {
        // A swing cut short by the object turning off would leave isAnimating stuck on and block every later toggle.
        if (isAnimating)
        {
            isAnimating = false;
            SnapToggle();
        }
        while (pendingToggles > 0) { pendingToggles--; SnapToggle(); }
    }

    private IEnumerator AnimateHinges()
    {
        isAnimating = true;

        // Calculate target rotations for each hinge
        Quaternion[] targetRotations = new Quaternion[hinges.Count];
        for (int i = 0; i < hinges.Count; i++)
        {
            if (hinges[i].hingeTransform != null)
            {
                float targetAngle = isOpen ? hinges[i].closeAngle : hinges[i].openAngle;
                Vector3 hingeAxis = GetHingeAxis(hinges[i].direction);
                targetRotations[i] = hinges[i].initialRotation * Quaternion.AngleAxis(targetAngle, hingeAxis);
            }
        }

        // Animate each hinge until all reach the target rotation
        bool allHingesAtTarget;
        do
        {
            allHingesAtTarget = true;
            for (int i = 0; i < hinges.Count; i++)
            {
                if (hinges[i].hingeTransform != null)
                {
                    hinges[i].hingeTransform.localRotation = Quaternion.RotateTowards(hinges[i].hingeTransform.localRotation, targetRotations[i], rotationSpeed * Time.deltaTime);
                    if (Quaternion.Angle(hinges[i].hingeTransform.localRotation, targetRotations[i]) > 0.1f)
                    {
                        allHingesAtTarget = false;
                    }
                }
            }
            yield return null;
        } while (!allHingesAtTarget);

        isOpen = !isOpen;
        isAnimating = false;

        if (pendingToggles > 0)
        {
            pendingToggles--;
            StartCoroutine(AnimateHinges());
        }
    }

    private Vector3 GetHingeAxis(HingeDirection direction)
    {
        return direction switch
        {
            HingeDirection.Left => Vector3.up,
            HingeDirection.Right => Vector3.down,
            HingeDirection.Up => Vector3.left,
            HingeDirection.Down => Vector3.right,
            HingeDirection.Forward => Vector3.forward,
            HingeDirection.Back => Vector3.back,
            _ => Vector3.up,
        };
    }
}
