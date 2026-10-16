using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ObjectiveRowView : MonoBehaviour
{
    [SerializeField] private Image statusIcon;
    [SerializeField] private TMP_Text objectiveText;

    public void Bind(ObjectiveDefinition definition, ObjectiveProgress progress)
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

        // Use ASCII markers so this works with TMP fonts that do not include
        // the Unicode ballot-box glyphs (U+2610/U+2611/U+2612).
        string marker = "[ ]";
        bool isTerminal = false;

        if (progress != null)
        {
            switch (progress.State)
            {
                case ObjectiveState.Completed:
                    marker = "[x]";
                    isTerminal = true;
                    break;
                case ObjectiveState.Failed:
                    marker = "[X]";
                    isTerminal = true;
                    break;
            }
        }

        objectiveText.text = isTerminal
            ? $"{marker} <s>{definition.Title}</s>"
            : $"{marker} {definition.Title}";

        // The row currently uses the text marker as its checkbox. Its Image
        // has no sprite assigned, so leaving it visible would show a blank box.
        if (statusIcon != null)
            statusIcon.gameObject.SetActive(false);
    }
}
