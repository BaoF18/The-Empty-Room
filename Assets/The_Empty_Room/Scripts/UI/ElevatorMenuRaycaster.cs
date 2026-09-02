using UnityEngine;

public class ElevatorMenuRaycaster : MonoBehaviour
{
    [SerializeField] private Camera menuCamera;
    [SerializeField] private LayerMask menuLayer;
    [SerializeField] private float maxDistance = 20f;

    private ElevatorMenuOption currentOption;

    private void Update()
    {
        Ray ray = menuCamera.ScreenPointToRay(Input.mousePosition);

        ElevatorMenuOption nextOption = null;

        if (Physics.Raycast(
            ray,
            out RaycastHit hit,
            maxDistance,
            menuLayer))
        {
            nextOption =
                hit.collider.GetComponent<ElevatorMenuOption>();
        }

        if (nextOption != currentOption)
        {
            if (currentOption != null)
                currentOption.HoverExit();

            currentOption = nextOption;

            if (currentOption != null)
                currentOption.HoverEnter();
        }

        if (currentOption != null &&
            Input.GetMouseButtonDown(0))
        {
            currentOption.Click();
        }
    }
}