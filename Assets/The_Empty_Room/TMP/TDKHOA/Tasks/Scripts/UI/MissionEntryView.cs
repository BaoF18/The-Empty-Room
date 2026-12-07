using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[Obsolete("Unused after Mission Journal simplification. Safe to delete when no longer needed.")]
public sealed class MissionEntryView : MonoBehaviour
{
    [SerializeField] private TMP_Text missionName;
    [SerializeField] private Button selectButton;
    [SerializeField] private Button pinButton;
    [SerializeField] private GameObject selectionHighlight;
    [SerializeField] private GameObject pinnedIcon;
    [SerializeField] private GameObject unpinnedIcon;

    private string missionId;
    private Action<string> onSelected;

    public string MissionId => missionId;

    public void Bind(
        MissionManager manager,
        MissionDefinition definition,
        bool selected,
        Action<string> selectCallback,
        Action<string> pinCallback = null,
        bool completed = false)
    {
        missionId = definition.Id;
        onSelected = selectCallback;

        missionName.text = completed ? $"<s>{definition.Title}</s>" : definition.Title;
        SetSelected(selected);

        if (selectButton != null)
        {
            selectButton.onClick.RemoveListener(Select);
            selectButton.onClick.AddListener(Select);
        }

        if (pinButton != null)
            pinButton.gameObject.SetActive(false);

        if (pinnedIcon != null)
            pinnedIcon.SetActive(false);

        if (unpinnedIcon != null)
            unpinnedIcon.SetActive(false);
    }

    public void SetSelected(bool selected)
    {
        if (selectionHighlight != null)
            selectionHighlight.SetActive(selected);
    }

    private void Select()
    {
        onSelected?.Invoke(missionId);
    }
}
