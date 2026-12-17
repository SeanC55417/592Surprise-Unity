using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class AudioManagerNew : MonoBehaviour
{
    public AudioClip ButtonClickClip;
    public AudioSource UIAudioSource;
    
    public AudioSource PlayerAudioSource;
    public AudioClip PlayerGrabClip;
    
    public AudioSource BGMAudioSource;
    public List<AudioClip> MusicList;
    private float bgmStartDelay = 3.0f;
    private int curTrackIndex = 0;
    private float curTrackLength;
    private float trackPadding = 10.0f;
    private IEnumerator waitAndPlayNextTrackRoutine;


    void OnEnable()
    {
        PlayerEvents.PlayerGrabbedObject.AddListener(PlayerGrabSound);
    }
    
    void OnDisable()
    {
        if (waitAndPlayNextTrackRoutine != null)
            StopCoroutine(waitAndPlayNextTrackRoutine);
    }

    IEnumerator Start()
    {
        if (MusicList == null || BGMAudioSource == null) yield break;
        MusicList.RemoveAll(clip => clip == null);
        if (MusicList.Count == 0) yield break;
        yield return new WaitForSeconds(bgmStartDelay);
        BGMAudioSource.clip = MusicList[curTrackIndex];
        curTrackLength = BGMAudioSource.clip.length;
        BGMAudioSource.Play();
        waitAndPlayNextTrackRoutine = WaitAndPlayNextTrack();
        StartCoroutine(waitAndPlayNextTrackRoutine);
    }
    

    private IEnumerator WaitAndPlayNextTrack()
    {
        Debug.Log("Waiting to start the next track");
        yield return new WaitForSeconds(curTrackLength + trackPadding);
        PlayNextBGTrack();
    }



    public void PlayNextBGTrack()
    {
        if (MusicList == null || MusicList.Count == 0 || BGMAudioSource == null) return;
        curTrackIndex += 1;
        if (curTrackIndex >= MusicList.Count) curTrackIndex = 0;
        BGMAudioSource.clip = MusicList[curTrackIndex];
        curTrackLength = BGMAudioSource.clip.length;
        BGMAudioSource.Play();
        StartCoroutine(waitAndPlayNextTrackRoutine);
    }

    public void ButtonClickSound()
    {
        UIAudioSource.clip = ButtonClickClip;
        UIAudioSource.Play();
    }

    public void PlayerGrabSound(GameObject obj)
    {
        PlayerAudioSource.clip = PlayerGrabClip;
        PlayerAudioSource.Play();
    }
    
}
