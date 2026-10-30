using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ObjectiveRowView : MonoBehaviour
{
    [SerializeField] private Image statusIcon;
    [SerializeField] private TMP_Text objectiveText;

    public void Bind(
        ObjectiveDefinition definition,
        ObjectiveProgress progress,
        bool dimIfOptional = false)
    {
        if (definition == null)
        {
            Debug.LogError("ObjectiveRowView: ObjectiveDefinition is null.", this);
            return;
        }

        if (objectiveText == null)
        {
            Debug.LogError("ObjectiveRowView: Objective Text is not assigned.", this);
            return;
        }

        string title = $"• {definition.Title}";
        if (progress != null)
        {
            string objectiveTitle = definition.Title;
            title = progress.State switch
            {
                ObjectiveState.Completed => $"• <color=#FFFFFF66><s>{objectiveTitle}</s></color>",
                ObjectiveState.Failed => $"• <color=#FF8888>{objectiveTitle}</color>",
                ObjectiveState.Locked => $"• <color=#A0A0A0>{objectiveTitle}</color>",
                _ => $"• {objectiveTitle}"
            };
        }

        objectiveText.text = title;
        objectiveText.alpha = dimIfOptional ? 0.65f : 1f;

        // The row currently uses the text marker as its checkbox. Its Image
        // has no sprite assigned, so leaving it visible would show a blank box.
        if (statusIcon != null)
            statusIcon.gameObject.SetActive(false);
    }
}
