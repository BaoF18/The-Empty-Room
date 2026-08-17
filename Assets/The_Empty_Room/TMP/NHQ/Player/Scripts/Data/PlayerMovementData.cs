using UnityEngine;

namespace TER.Player.Data
{
    [CreateAssetMenu(fileName = "PlayerMovementData", menuName = "Scriptable Objects/Player Movement Data")]
    public class PlayerMovementData : ScriptableObject
    {
        [Header("Movement Speeds")]
        public float WalkSpeed = 3f;
        public float RunSpeed = 6f;
        public float CrouchSpeed = 1.5f;

        [Header("Mouse Look Settings (Góc nhìn)")]
        public float MouseSensitivity = 300f; // Tốc độ xoay chuột
        public float UpDownLookLimit = 85f;   // Giới hạn ngước lên/cúi xuống (Độ)

        [Header("Physics")]
        public float JumpForce = 4f;
        public float Gravity = -9.81f;
        public float GravityMultiplier = 2.5f;

        [Header("Footstep Sounds")]
        public AudioClip CrouchStepSound; // Cho file 1.wav
        public AudioClip WalkStepSound;   // Cho file 2.wav
    }
}