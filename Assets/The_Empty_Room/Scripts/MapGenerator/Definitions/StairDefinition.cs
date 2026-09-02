using TER.Data;
using UnityEngine;

namespace TER.Definitions
{
    [CreateAssetMenu(
        fileName = "StairDefinition",
        menuName = "TER/Definitions/Stair Definition"
    )]
    public class StairDefinition : SpecialDefinition
    {
        //==================================================
        // Type
        //==================================================

        [Header("Stair")]

        [SerializeField]
        private SpecialRoomType type =
            SpecialRoomType.StairUp;

        public override SpecialRoomType Type =>
            type;

        //==================================================
        // Adjacent Floor
        //==================================================

        [Header("Adjacent Floor")]

        [SerializeField]
        private bool connectAdjacentFloor = true;

        public bool ConnectAdjacentFloor =>
            connectAdjacentFloor;

        //==================================================
        // Validation
        //==================================================

        public override bool IsValid()
        {
            if (!base.IsValid())
                return false;

            if (Width != 1 || Height != 1)
            {
                Debug.LogWarning(
                    $"StairDefinition '{Id}' should normally be 1x1."
                );
            }

            return true;
        }
    }
}