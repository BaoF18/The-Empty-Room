using UnityEngine;
using UnityEngine.UI;

public class TerminalNode : MonoBehaviour
{
    public enum NodeType { Safe, Virus, Start, End }

    [Header("Node Data")]
    public int row;
    public int col;
    public NodeType type = NodeType.Safe;
    public bool isVisited = false;

    [Header("UI References")]
    public Image nodeImage;

    public Color colorSafe = Color.white;
    public Color colorVirus = Color.red;
    public Color colorStart = Color.green;
    public Color colorEnd = Color.yellow;
    public Color colorVisited = Color.cyan;
    public Color colorHidden = new Color(0.3f, 0.3f, 0.3f); // Default dark gray for hidden state

    private bool isHidden = false;

    public void Initialize(int r, int c)
    {
        row = r;
        col = c;
        ResetNode();
    }

    public void SetType(NodeType newType)
    {
        type = newType;
        UpdateVisuals();
    }

    public void MarkVisited()
    {
        isVisited = true;
        nodeImage.color = colorVisited;
    }

    public void ResetNode()
    {
        isVisited = false;
        isHidden = false; // Always unhide on reset
        UpdateVisuals();
    }

    public void SetHidden(bool hidden)
    {
        isHidden = hidden;
        UpdateVisuals();
    }

    private void UpdateVisuals()
    {
        if (isVisited)
        {
            nodeImage.color = colorVisited;
            return;
        }

        // Mask Safe and Virus nodes with the hidden color if the memory phase is active
        if (isHidden && (type == NodeType.Safe || type == NodeType.Virus))
        {
            nodeImage.color = colorHidden;
            return;
        }

        switch (type)
        {
            case NodeType.Safe: nodeImage.color = colorSafe; break;
            case NodeType.Virus: nodeImage.color = colorVirus; break;
            case NodeType.Start: nodeImage.color = colorStart; break;
            case NodeType.End: nodeImage.color = colorEnd; break;
        }
    }
}