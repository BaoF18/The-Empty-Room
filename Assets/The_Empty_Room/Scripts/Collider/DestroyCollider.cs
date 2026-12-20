using UnityEngine;

public class DestroyCollider : MonoBehaviour
{
    [Header("Tag & Name Settings")]
    [SerializeField] private string targetTag = "Player";
    [SerializeField] private string targetName = "PlayerSpawn";
    [SerializeField] private string newName = "Player";

    [Header("Live Or Die Win Spawn Settings")]
    [SerializeField] private string liveOrDieKey = "LiveOrDieWin";
    [Tooltip("Vị trí chỉ định để spawn / di chuyển Player tới")]
    [SerializeField] private Transform targetSpawnPoint;

    private bool _hasTriggered = false;

    private void Start()
    {
        CheckLiveOrDieWinAndSpawn();
    }

    private void CheckLiveOrDieWinAndSpawn()
    {
        // Kiểm tra PlayerPrefs int có LiveOrDieWin == 1 hay không (theo tài khoản hiện tại)
        if (TER.SaveSystem.SaveAccountScope.HasKey(liveOrDieKey) && TER.SaveSystem.SaveAccountScope.GetInt(liveOrDieKey, 0) == 1)
        {
            // Tìm GameObject có Tag Player
            GameObject player = GameObject.FindWithTag(targetTag);
            if (player != null && targetSpawnPoint != null)
            {
                // Nếu Player có CharacterController thì cần tắt trước khi di chuyển vị trí để không bị xung đột vị trí
                CharacterController cc = player.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;

                player.transform.SetPositionAndRotation(targetSpawnPoint.position, targetSpawnPoint.rotation);

                if (cc != null) cc.enabled = true;

                // Đổi tên PlayerSpawn -> Player
                if (player.name == targetName)
                {
                    player.name = newName;
                }

                _hasTriggered = true;

                // Tự huỷ collider này
                Destroy(gameObject);
            }
            else
            {
                if (player == null)
                {
                    Debug.LogWarning($"<color=yellow>[DestroyCollider] Không tìm thấy GameObject nào có tag '{targetTag}' để spawn!</color>");
                }
                if (targetSpawnPoint == null)
                {
                    Debug.LogWarning("<color=yellow>[DestroyCollider] Chưa gán 'targetSpawnPoint' vị trí chỉ định trong Inspector!</color>");
                }
            }
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        HandlePlayerCollision(other.gameObject);
    }

    private void OnCollisionEnter(Collision collision)
    {
        HandlePlayerCollision(collision.gameObject);
    }

    private void HandlePlayerCollision(GameObject collidedObj)
    {
        if (_hasTriggered) return;

        // Kiểm tra đối tượng va chạm hoặc root của nó có Tag "Player" không
        GameObject playerObj = null;

        if (collidedObj.CompareTag(targetTag))
        {
            playerObj = collidedObj;
        }
        else if (collidedObj.transform.root.CompareTag(targetTag))
        {
            playerObj = collidedObj.transform.root.gameObject;
        }

        if (playerObj != null)
        {
            _hasTriggered = true;

            // Đổi tên nếu tên hiện tại là PlayerSpawn
            if (playerObj.name == targetName)
            {
                playerObj.name = newName;
            }

            // Tự huỷ Collider / GameObject này
            Destroy(gameObject);
        }
    }
}
