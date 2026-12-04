using UnityEngine;

/// <summary>
/// Optional extension attached alongside <see cref="ElevatorTransition"/> on the
/// broken/repairable elevator so repair-specific prompts stay separate from the
/// shared elevator transition script.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(ElevatorTransition))]
public sealed class ElevatorRepairTransition : MonoBehaviour
{
    [Header("Repair Settings")]
    [SerializeField] private string textBeforeRepair = "Hình như có tiếng động đập vào thang máy - [E tiếp tục]";
    [SerializeField] private string textDuringRepair = "Thang máy đang bị hỏng, cần Pangea sửa chữa";

    public string TextBeforeRepair => textBeforeRepair;
    public string TextDuringRepair => textDuringRepair;
}
