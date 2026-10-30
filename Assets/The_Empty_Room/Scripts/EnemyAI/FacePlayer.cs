using UnityEngine;
/// <summary>
/// Billboard
/// </summary>
public class FacePlayer : MonoBehaviour
{
    private Camera cam;
    /*
    void Start()
    {
        cam = Camera.main;
    }

    void LateUpdate()
    {
        if (cam != null)
        {
            transform.forward = cam.transform.forward;
        }
    }*/

    void LateUpdate()
    {
        if (cam == null || !cam.isActiveAndEnabled)
        {
            cam = Camera.main;
            if (cam == null) return;
        }

        transform.forward = cam.transform.forward;
    }
}
