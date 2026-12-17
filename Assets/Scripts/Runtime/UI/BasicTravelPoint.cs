using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;

public class BasicTravelPoint : MonoBehaviour
{
    static Collider playerCollider;
    [SerializeField] UnityEvent Event;
    private async void Awake()
    {
        playerCollider = await WaitForPlayerCollider();
    }

    private static async Task<Collider> WaitForPlayerCollider()
    {
        CharacterController controller = null;

        // Wait until CharacterController is found
        while (controller == null)
        {
            controller = FindFirstObjectByType<CharacterController>();
            await Task.Yield();
        }

        // Debug.Log(controller.gameObject.name);
        return controller.GetComponent<Collider>();
    }

    void OnTriggerEnter(Collider other)
    {
        if (other == playerCollider)
        {
            Debug.Log("Player Has Entered. Playercollider = " + playerCollider);
            Event.Invoke();
            gameObject.SetActive(false);
        }
        else
        {
            Debug.Log("Travel Point Trigger: " + other.gameObject.name);
            Debug.Log("PlayerCollider = " + playerCollider);
        }
    }
}
