using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class ProgressWheel : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private Image wheel;
    [SerializeField] private TextMeshProUGUI timeDisplay;

    [Header("Audio Settings")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip audioClip;
    [SerializeField] private bool playSound = true;

    [Header("Visual Settings")]
    [SerializeField] private Color runColor = Color.green;
    [SerializeField] private Color finishedColor = Color.blue;

    [Header("Timer Settings")]
    [SerializeField] private float bufferStartSec = 3f;
    [SerializeField] private float bufferEndSec = 3f;
    [SerializeField] private float fullIRLWaitSec = 60f; // How long the visual progress takes in seconds
    [SerializeField] private int startTimeHours = 0;
    [SerializeField] private int startTimeMinutes = 0;
    [SerializeField] private int startTimeSeconds = 0;
    [SerializeField] private bool countDown = true; // Whether to count down or up
    [SerializeField] private bool hideUIOnComplete = true; // Whether to hide UI when complete

    [Header("Events")]
    public UnityEvent onProgressComplete = new();

    private static Transform targetCamera;
    public bool isRunning = false;
    private Coroutine progressCoroutine;

    private void Awake()
    {
        // Hide UI initially
        ShowUIElements(false);
    }
    
    private async void Start()
    {
        Camera camera = await CameraHelper.WaitForMainCameraAsync();
        targetCamera = camera.gameObject.transform;
    }

    private void Update()
    {
        if (isRunning && targetCamera != null)
        {
            Vector3 direction = wheel.transform.position - targetCamera.position;
            direction.y = 0f;
            wheel.transform.rotation = Quaternion.LookRotation(direction);
        }
    }

    public void RunProgressWheel()
    {
        // Stop any existing coroutine
        if (progressCoroutine != null)
        {
            StopCoroutine(progressCoroutine);
        }

        // Show UI elements
        ShowUIElements(true);

        // Set initial appearance
        wheel.color = runColor;
        wheel.fillAmount = 0f;
        
        // Initialize time display
        int totalStartSeconds = CalculateTotalSeconds(startTimeHours, startTimeMinutes, startTimeSeconds);
        
        if (countDown)
        {
            timeDisplay.text = FormatTime(totalStartSeconds);
        }
        else
        {
            timeDisplay.text = FormatTime(totalStartSeconds);
        }

        // Start progress coroutine
        progressCoroutine = StartCoroutine(WheelProgressCoroutine());
        isRunning = true;
    }

    public void StopProgressWheel()
    {
        if (progressCoroutine != null)
        {
            StopCoroutine(progressCoroutine);
            progressCoroutine = null;
        }
        isRunning = false;
        
        // Hide UI elements if configured to do so
        if (hideUIOnComplete)
        {
            ShowUIElements(false);
        }
    }

    private IEnumerator WheelProgressCoroutine()
    {
        // Apply buffer at the start
        yield return new WaitForSeconds(bufferStartSec);
        
        float elapsedTime = 0f;
        wheel.fillAmount = 0f;
        
        int totalStartSeconds = CalculateTotalSeconds(startTimeHours, startTimeMinutes, startTimeSeconds);
        float timeRate = totalStartSeconds / fullIRLWaitSec; // How fast time changes per second

        while (elapsedTime < fullIRLWaitSec)
        {
            elapsedTime += Time.deltaTime;
            
            // Update wheel fill amount
            wheel.fillAmount = Mathf.Clamp01(elapsedTime / fullIRLWaitSec);
            
            // Update time display
            if (countDown)
            {
                int remainingSeconds = totalStartSeconds - (int)(elapsedTime * timeRate);
                timeDisplay.text = FormatTime(remainingSeconds);
            }
            else
            {
                int currentSeconds = totalStartSeconds + (int)(elapsedTime * timeRate);
                timeDisplay.text = FormatTime(currentSeconds);
            }
            
            yield return null;
        }

        // Ensure wheel is completely filled
        wheel.fillAmount = 1f;
        wheel.color = finishedColor;
        
        // Set final time display
        if (countDown)
        {
            timeDisplay.text = FormatTime(0);
        }
        else
        {
            timeDisplay.text = FormatTime(totalStartSeconds * 2); // End at double the start time
        }
        
        // Play completion sound if enabled
        if (playSound && audioSource != null && audioClip != null)
        {
            audioSource.clip = audioClip;
            audioSource.Play();
        }
        
        // Apply buffer at the end
        yield return new WaitForSeconds(bufferEndSec);
        
        // Hide UI elements if configured to do so
        if (hideUIOnComplete)
        {
            ShowUIElements(false);
        }

        // Trigger completion event
        onProgressComplete.Invoke();
        isRunning = false;
    }

    /// <summary>
    /// Calculates total seconds from hours, minutes, and seconds
    /// </summary>
    private int CalculateTotalSeconds(int hours, int minutes, int seconds)
    {
        return hours * 3600 + minutes * 60 + seconds;
    }

    /// <summary>
    /// Formats total seconds into a time string (HH:MM:SS)
    /// </summary>
    private string FormatTime(int totalSeconds)
    {
        if (totalSeconds < 0) totalSeconds = 0;
        
        int hours = totalSeconds / 3600;
        int minutes = (totalSeconds % 3600) / 60;
        int seconds = totalSeconds % 60;
        
        return string.Format("{0:00}:{1:00}:{2:00}", hours, minutes, seconds);
    }

    /// <summary>
    /// Gets the current progress (0-1)
    /// </summary>
    public float GetProgress()
    {
        return wheel.fillAmount;
    }

    /// <summary>
    /// Returns true if the progress wheel is currently running
    /// </summary>
    public bool IsRunning()
    {
        return isRunning;
    }

    /// <summary>
    /// Sets the wheel color during runtime
    /// </summary>
    public void SetRunColor(Color newColor)
    {
        runColor = newColor;
        if (isRunning)
        {
            wheel.color = newColor;
        }
    }

    /// <summary>
    /// Sets the fullIRLWaitSec in seconds
    /// </summary>
    public void SetDuration(float newDuration)
    {
        fullIRLWaitSec = newDuration;
    }

    /// <summary>
    /// Sets the start time using separate hours, minutes, and seconds
    /// </summary>
    public void SetStartTime(int hours, int minutes, int seconds)
    {
        startTimeHours = Mathf.Max(0, hours);
        startTimeMinutes = Mathf.Clamp(minutes, 0, 59);
        startTimeSeconds = Mathf.Clamp(seconds, 0, 59);
    }

    /// <summary>
    /// Shows or hides the UI elements
    /// </summary>
    public void ShowUIElements(bool show)
    {
        wheel.gameObject.SetActive(show);
        timeDisplay.gameObject.SetActive(show);
    }
}