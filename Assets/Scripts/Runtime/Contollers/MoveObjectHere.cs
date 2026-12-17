using UnityEngine;

public class MoveObjectHere : MonoBehaviour
{
    [SerializeField] GameObject sourceObject;

    public void Move()
    {
        sourceObject.transform.SetLocalPositionAndRotation(transform.position, transform.rotation);
    }
}
