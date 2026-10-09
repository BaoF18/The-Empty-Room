using System.Collections;
using UnityEngine;
using UnityEngine.Playables;

[RequireComponent(typeof(PlayableDirector))]
public class AutoStartCutscene : MonoBehaviour
{
    private PlayableDirector director;

    private void Awake()
    {
        director = GetComponent<PlayableDirector>();

        // Tắt PlayOnAwake bằng code để đảm bảo Timeline không tự chạy ngay khi Scene vừa load
        director.playOnAwake = false;
    }

    private IEnumerator Start()
    {
        // 1. Ép Timeline nạp toàn bộ Binding và render trước Frame 0
        director.time = 0;
        director.Evaluate();

        // 2. Tạm dừng đến cuối Frame để GPU/Animator nạp xong toàn bộ tài nguyên đồ họa
        yield return new WaitForEndOfFrame();

        // 3. Sau khi đồ họa đã sẵn sàng -> Cho phát Timeline và Audio cùng lúc
        director.Play();
    }
}