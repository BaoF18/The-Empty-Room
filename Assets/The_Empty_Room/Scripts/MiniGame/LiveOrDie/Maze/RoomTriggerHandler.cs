using UnityEngine;
using System.Collections.Generic;

public class RoomTriggerHandler : MonoBehaviour
{
    [Header("Luật chơi ban đầu")]
    public AudioClip audioRuleIntro;         // Thông báo luật chơi (mp3)
    public GameObject triggerRuleBoxCollider; // Box collider ở tâm phòng
    public List<Light> lightsToTurnOn = new List<Light>(); // Danh sách đèn sáng lên

    private bool hasTriggered = false;

    private void OnTriggerEnter(Collider other)
    {
        // Khi người chơi bước vào tâm phòng (chạm vào empty box collider)
        if (!hasTriggered && other.CompareTag("Player"))
        {
            hasTriggered = true;
            ActivateRoomRules();
        }
    }

    void ActivateRoomRules()
    {
        Debug.Log("Thông báo: Kích hoạt luật chơi khi vào tâm phòng!");

        // 1. Bật danh sách đèn sáng lên
        foreach (var light in lightsToTurnOn)
        {
            if (light != null) light.enabled = true;
        }

        // 2. Phát âm thanh thông báo luật chơi
        if (audioRuleIntro != null)
        {
            AudioSource.PlayClipAtPoint(audioRuleIntro, transform.position);
        }
    }
}