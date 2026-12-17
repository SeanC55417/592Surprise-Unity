using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
public class VideoPlayerManager : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private GameObject infoButtonObject;
    [SerializeField] private GameObject videoPlayerObject;
    [SerializeField] private RawImage videoImage;
    [SerializeField] private VideoPlayer videoPlayer;
    [SerializeField] private bool LoopVideo = false;

    public void SetVideoClip(VideoClip clip)
    {
        if (clip == null)
        {
            Debug.LogWarning("Invalid video clip.");
            return;
        }

        videoPlayer.Stop();
        videoPlayer.clip = clip;
        videoPlayer.targetTexture?.Release();
        videoPlayer.Play();
    }

    public void PlayVideo(bool play)
    {
        if (play)
        {
            videoPlayer.Play();
        }
        else
        {
            videoPlayer.Pause();
        }
    }
}
