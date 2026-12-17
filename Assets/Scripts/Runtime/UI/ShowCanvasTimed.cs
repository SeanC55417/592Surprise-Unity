using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public class ShowCanvasTimed : MonoBehaviour
{
    public Canvas canvas;
    public UnityEvent OnComplete;
    public void ShowCanvasFor(float time)
    {
        canvas.gameObject.SetActive(true);
        Debug.Log("Clicked Show Canvas");
        StartCoroutine(Showing(time));
        if (OnComplete != null)
        {
            OnComplete.Invoke();
            Debug.Log("OnComplete event invoked");
        }
        else
        {
            Debug.LogWarning("OnComplete event is not assigned.");
        }
    }

    IEnumerator Showing(float delay)
    {
        yield return new WaitForSeconds(delay);
        canvas.gameObject.SetActive(false);
    }   
}
