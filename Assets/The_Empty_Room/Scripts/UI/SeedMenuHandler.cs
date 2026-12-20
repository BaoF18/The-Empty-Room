using UnityEngine;
using TMPro; // Bắt buộc có để làm việc với TextMeshPro
using TER.SaveSystem;

public class SeedMenuHandler : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private TMP_InputField seedInputField; // Kéo InputField TMP vào đây

    [Header("Scene Settings")]
    [SerializeField] private string levelToLoad = "ElevatorTest";

    [Header("Key Save Settings")]
    private const string SEED_KEY = "GameSeed"; // Tên biến lưu trong PlayerPrefs

    private void Start()
    {
        // Tự động load lại Seed cũ đã lưu trước đó (nếu có) lên khung nhập theo tài khoản hiện tại
        if (SaveAccountScope.HasKey(SEED_KEY))
        {
            int savedSeed = SaveAccountScope.GetInt(SEED_KEY);
            seedInputField.text = savedSeed.ToString();
        }
    }

    // =========================================================
    // HÀM LƯU SEED VÀO PLAYERPREFS
    // =========================================================
    public void SaveSeed()
    {
        if (seedInputField == null) return;

        // Nếu người chơi để trống, mặc định lấy seed ngẫu nhiên
        if (string.IsNullOrEmpty(seedInputField.text))
        {
            int randomSeed = Random.Range(100000, 999999);
            SaveAccountScope.SetInt(SEED_KEY, randomSeed);
            Debug.Log($"[SeedManager] Khung trống -> Đã tạo Seed ngẫu nhiên: {randomSeed}");
        }
        else
        {
            // Ép kiểu chuỗi người chơi nhập thành số nguyên
            if (int.TryParse(seedInputField.text, out int parsedSeed))
            {
                SaveAccountScope.SetInt(SEED_KEY, parsedSeed);
                Debug.Log($"[SeedManager] Đã lưu Seed: {parsedSeed}");
            }
            else
            {
                Debug.LogWarning("[SeedManager] Seed nhập vào không hợp lệ!");
            }
        }

        PlayerPrefs.Save(); // Lưu cứng xuống đĩa hệ thống
    }

    // =========================================================
    // HÀM GÁN CHO NÚT PLAY CLICK
    // =========================================================
    public void OnClickPlayWithSeed()
    {
        // 1. Lưu Seed trước
        SaveSeed();

        // 2. Chuyển Scene
        if (GameSceneManager.Instance != null)
        {
            GameSceneManager.Instance.LoadScene(levelToLoad);
        }
        else
        {
            Debug.LogError("GameSceneManager Instance không tồn tại!");
        }
    }
}