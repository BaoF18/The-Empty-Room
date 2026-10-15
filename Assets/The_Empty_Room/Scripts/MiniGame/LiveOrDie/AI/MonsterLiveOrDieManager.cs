using UnityEngine;
using UnityEngine.AI;

public class MonsterLiveOrDieManager : MonoBehaviour
{
    [Header("Monster Settings")]
    public GameObject monsterPrefab;
    public float cycleTime = 30f; // Chu kỳ 30 giây
    private float timer = 0f;

    private void Update()
    {
        timer += Time.deltaTime;

        // Xử lý chu kỳ di chuyển của quái sau mỗi 30 giây
        if (timer >= cycleTime)
        {
            timer = 0f;
            ExecuteMonsterCycle();
        }
    }

    void ExecuteMonsterCycle()
    {
        // Logic thực hiện chu kỳ quái vật: 
        // - 30 giây đầu quái bắt buộc đi sang phòng khác, không được vào phòng người chơi.
        // - Sau đó nếu người chơi đứng yên, quái được phép vào phòng.
        Debug.Log("Chu kỳ 30 giây của quái vật kích hoạt: Di chuyển qua Empty Object Spawn Quái.");
    }
}
