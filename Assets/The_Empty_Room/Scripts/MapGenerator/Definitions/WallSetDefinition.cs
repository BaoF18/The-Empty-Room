using UnityEngine;

namespace TER.Definitions
{
    [CreateAssetMenu(
        fileName = "WallSetDefinition",
        menuName = "TER/Definitions/Wall Set Definition"
    )]
    public class WallSetDefinition : ScriptableObject
    {
        [Header("Wall Types")]

        [SerializeField]
        private WallDefinition noConnection;

        [SerializeField]
        private WallDefinition oneConnection;

        [SerializeField]
        private WallDefinition twoConnections;

        [SerializeField]
        private WallDefinition junction;

        public WallDefinition NoConnection
            => noConnection;

        public WallDefinition OneConnection
            => oneConnection;

        public WallDefinition TwoConnections
            => twoConnections;

        public WallDefinition Junction
            => junction;
    }
}