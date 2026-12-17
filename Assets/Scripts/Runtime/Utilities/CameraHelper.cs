using System.Threading.Tasks;
using UnityEngine;

public static class CameraHelper
{
    /// <summary>
    /// Waits asynchronously until Camera.main is found.
    /// </summary>
    public static async Task<Camera> WaitForMainCameraAsync()
    {
        // Loop until Camera.main is found
        while (Camera.main == null)
        {
            await Task.Yield(); // Wait for next frame without blocking
        }

        return Camera.main;
    }
}
