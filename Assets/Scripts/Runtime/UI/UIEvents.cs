using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Video;

public class UIEvents : MonoBehaviour
{
    // Transform
    public static UnityEvent<Vector3> MoveFloatingPanelTo = new UnityEvent<Vector3>();
    public static UnityEvent<float> ScaleFloatingPanelTo = new UnityEvent<float>();
    public static UnityEvent<Vector3> RotateFloatingPanelTo = new UnityEvent<Vector3>();

    // Card
    public static UnityEvent<TextPanel.PanelType> SetCardType = new UnityEvent<TextPanel.PanelType>();
    
    // Instruction
    public static UnityEvent<string> SetFloatingPanelTitle = new UnityEvent<string>();
    public static UnityEvent<string> SetFloatingInstructionText = new UnityEvent<string>();
    //public static UnityEvent<string> SetFloatingCompletionText = new UnityEvent<string>(); // For backwards compat of steps

    public static UnityEvent<bool> SetActiveFloatingPanelContinueButton = new UnityEvent<bool>();
    public static UnityEvent FloatingPanelContinueButtonPressed = new UnityEvent();

    // Video
    public static UnityEvent<string> SetFloatingVideoTitle = new UnityEvent<string>();
    public static UnityEvent<string> SetFloatingVideoText = new UnityEvent<string>();  // Not using yet, dk where to put the text
    public static UnityEvent<VideoClip> SetVideoClip = new UnityEvent<VideoClip>();
    public static UnityEvent<bool> PlayVideo = new UnityEvent<bool>();

    // Question
    public static UnityEvent<string, string[], int, bool> SetFullQuestion = new();
    public static UnityEvent QuestionComplete = new();
    public static UnityEvent<bool, int> QuestionAnswered = new();
    public static UnityEvent<int> FreeFormQuestion = new();
    // Vector3 pos, Vector2 width/height
    public static UnityEvent<Vector3, Vector2> ChangeQuestionContentRect = new();
    
    // Options
    public static UnityEvent<bool> SetArrowGuidance = new();
    public static UnityEvent<bool> SetObjectMovementAssist = new();


    // public static UnityEvent<bool> SetFloatingPanelMultiTextMode = new UnityEvent<bool>();
}
