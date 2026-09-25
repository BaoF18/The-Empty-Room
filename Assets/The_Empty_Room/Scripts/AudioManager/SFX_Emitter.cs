using UnityEngine;

namespace TER.Audio
{
    public class SFX_Emitter : MonoBehaviour
    {
        [Header("SFX Configuration")]
        [Tooltip("File âm thanh sẽ được phát (Tiếng cửa cọt kẹt, tiếng nhặt đồ...)")]
        [SerializeField] private AudioClip sfxClip;

        [Tooltip("Có muốn random cao độ nhẹ để nghe đỡ nhàm chán không?")]
        [SerializeField] private bool randomizePitch = false;

        [Tooltip("Loại âm thanh (Thường là SFX) để ảnh hưởng bởi thanh kéo Volume UI")]
        [SerializeField] private AudioType audioType = AudioType.SFX;

        // ==========================================
        // GỌI HÀM NÀY ĐỂ PHÁT TIẾNG TẠI VỊ TRÍ CỦA VẬT THỂ
        // ==========================================
        public void PlaySound3D()
        {
            if (sfxClip == null) return;
            if (AudioManager.Instance == null)
            {
                Debug.LogWarning($"[SFX_Emitter] {gameObject.name} muốn phát tiếng nhưng AudioManager chưa hoạt động!");
                return;
            }

            float pitch = 1f;
            if (randomizePitch)
            {
                pitch = Random.Range(0.9f, 1.1f);
            }

            AudioManager.Instance.PlaySFX_3D(sfxClip, transform.position, pitch, audioType);
        }

        // ==========================================
        // DÙNG CHO CÁC ÂM THANH RÓT THẲNG VÀO TAI (UI, THÔNG BÁO)
        // ==========================================
        public void PlaySound2D()
        {
            if (sfxClip == null || AudioManager.Instance == null) return;

            float pitch = randomizePitch ? Random.Range(0.9f, 1.1f) : 1f;
            AudioManager.Instance.PlaySFX_2D(sfxClip, pitch, audioType);
        }
    }
}