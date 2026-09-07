namespace TER.EnemyAI.Base
{
    public enum EnemyState
    {
        Idle,
        Patrol,
        Suspicious,
        Estimating,  // Analyzing radar signal
        Approaching, // Moving to estimated position
        Searching,   // Lost signal, searching last known area
        Chasing,
        Attacking,
        Stunned,
        Dead
    }
}