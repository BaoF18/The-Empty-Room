using System.Collections.Generic;
using TER.Definitions;

namespace TER.Data
{
    /// <summary>
    /// Represents one shared wall between two cells.
    /// Contains only logical world data.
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
        // Direction (from CellA)
        //==================================================

        private readonly Direction direction;

        public Direction Direction => direction;

        //==================================================
        // Wall Type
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

        /// <summary>
        /// Does this wall physically exist?
        /// </summary>
        private bool exists;

        public bool Exists
        {
            get => exists;
            set => exists = value;
        }

        /// <summary>
        /// Generated into scene.
        /// </summary>
        private bool isBuilt;

        public bool IsBuilt
        {
            get => isBuilt;
            set => isBuilt = value;
        }

        //==================================================
        // Resolve State
        //==================================================

        private bool isResolved;

        public bool IsResolved
        {
            get => isResolved;
            set => isResolved = value;
        }

        //==================================================
        // Attachments
        //==================================================

        private readonly List<WallAttachmentDefinition> attachments;

        public IReadOnlyList<WallAttachmentDefinition> Attachments
            => attachments;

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

            exists = true;

            isBuilt = false;

            isResolved = false;

            definition = null;

            attachments =
                new List<WallAttachmentDefinition>();
        }

        //==================================================
        // Attachment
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