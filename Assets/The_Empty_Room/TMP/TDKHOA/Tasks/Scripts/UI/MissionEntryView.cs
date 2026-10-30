using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class MissionEntryView : MonoBehaviour
{
    [SerializeField] private TMP_Text missionName;
    [SerializeField] private Button selectButton;
    [SerializeField] private Button pinButton;
    [SerializeField] private GameObject selectionHighlight;
    [SerializeField] private GameObject pinnedIcon;
    [SerializeField] private GameObject unpinnedIcon;

    private MissionManager missionManager;
    private string missionId;
    private Action<string> onSelected;
    private Action<string> onPinRequested;

    public string MissionId => missionId;

    public void Bind(
        MissionManager manager,
        MissionDefinition definition,
        bool selected,
        Action<string> selectCallback,
        Action<string> pinCallback,
        bool completed = false)
    {
        missionManager = manager;
        missionId = definition.Id;
        onSelected = selectCallback;
        onPinRequested = pinCallback;

        missionName.text = completed ? $"<s>{definition.Title}</s>" : definition.Title;
        SetSelected(selected);

        if (selectButton != null)
        {
            selectButton.onClick.RemoveListener(Select);
            selectButton.onClick.AddListener(Select);
        }

        if (pinButton != null)
        {
            pinButton.interactable = !completed;
            pinButton.onClick.RemoveListener(TogglePin);
            pinButton.onClick.AddListener(TogglePin);
        }

        RefreshPinIcon();
    }

    public void SetSelected(bool selected)
    {
        if (selectionHighlight != null)
            selectionHighlight.SetActive(selected);
    }

    public void RefreshPinIcon()
    {
        if (missionManager == null)
            return;

        bool pinned = missionManager.GetPinnedMissionId() == missionId;

        if (pinnedIcon != null)
            pinnedIcon.SetActive(pinned);

        if (unpinnedIcon != null)
            unpinnedIcon.SetActive(!pinned);
    }

    private void Select()
    {
        onSelected?.Invoke(missionId);
    }

    private void TogglePin()
    {
        onPinRequested?.Invoke(missionId);
    }

}
