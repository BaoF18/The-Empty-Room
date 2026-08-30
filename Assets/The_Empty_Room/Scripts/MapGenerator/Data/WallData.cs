using System.Collections.Generic;
using TER.Definitions;

namespace TER.Data
{
    /// <summary>
    /// Represents one shared wall between two cells.
    /// </summary>
    public class WallData
    {
        //==================================================
        // Cells
        //==================================================

        private readonly CellData cellA;
        private readonly CellData cellB;

        public CellData CellA => cellA;
        public CellData CellB => cellB;

        //==================================================
        // Direction
        //==================================================

        private readonly Direction direction;

        public Direction Direction =>
            direction;

        //==================================================
        // Definition
        //==================================================

        private WallDefinition definition;

        public WallDefinition Definition
        {
            get => definition;
            set => definition = value;
        }

        //==================================================
        // State
        //==================================================

        private bool exists;

        public bool Exists
        {
            get => exists;
            set => exists = value;
        }

        private bool isBuilt;

        public bool IsBuilt
        {
            get => isBuilt;
            set => isBuilt = value;
        }

        private bool isResolved;

        public bool IsResolved
        {
            get => isResolved;
            set => isResolved = value;
        }

        //==================================================
        // Attachments
        //==================================================

        private readonly List<WallAttachmentDefinition>
            attachments;

        public IReadOnlyList<WallAttachmentDefinition>
            Attachments =>
                attachments;

        //==================================================
        // Constructor
        //==================================================

        public WallData(
            CellData cellA,
            CellData cellB,
            Direction direction)
        {
            this.cellA = cellA;
            this.cellB = cellB;
            this.direction = direction;

            definition = null;

            exists = true;
            isBuilt = false;
            isResolved = false;

            attachments =
                new List<WallAttachmentDefinition>();
        }

        //==================================================
        // Attachments
        //==================================================

        public void AddAttachment(
            WallAttachmentDefinition attachment)
        {
            if (attachment == null)
                return;

            if (!attachments.Contains(attachment))
            {
                attachments.Add(attachment);
            }
        }

        public void RemoveAttachment(
            WallAttachmentDefinition attachment)
        {
            if (attachment == null)
                return;

            attachments.Remove(attachment);
        }

        public bool HasAttachment(
            WallAttachmentDefinition attachment)
        {
            return attachments.Contains(attachment);
        }

        public void ClearAttachments()
        {
            attachments.Clear();
        }
    }
}