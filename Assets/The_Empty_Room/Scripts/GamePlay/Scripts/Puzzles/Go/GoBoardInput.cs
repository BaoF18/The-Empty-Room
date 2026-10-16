using UnityEngine;

namespace TER.Puzzles.Go
{
    public class GoBoardInput : MonoBehaviour
    {
        [SerializeField] private Camera aimCamera;
        [SerializeField] private Collider surface;
        [SerializeField] private GoBoardView view;

        public Camera AimCamera => aimCamera;

        void Awake()
        {
            SetActive(aimCamera, false);
        }

        public static void SetActive(Camera camera, bool active)
        {
            if (camera == null)
                return;

            camera.enabled = active;
            AudioListener listener = camera.GetComponent<AudioListener>();
            if (listener != null)
                listener.enabled = active;
        }

        public int HoverIndex()
        {
            if (view == null || surface == null)
                return -1;

            Camera camera = aimCamera != null ? aimCamera : Camera.main;
            if (camera == null || MouseMissing())
                return -1;

            Ray ray = camera.ScreenPointToRay(Pointer());
            if (!surface.Raycast(ray, out RaycastHit hit, 30f))
                return -1;

            if (!view.TryIndex(hit.point, out int index))
                return -1;

            return index;
        }

        static bool MouseMissing()
        {
            return UnityEngine.InputSystem.Mouse.current == null;
        }

        static Vector2 Pointer()
        {
            return UnityEngine.InputSystem.Mouse.current.position.ReadValue();
        }
    }
}
