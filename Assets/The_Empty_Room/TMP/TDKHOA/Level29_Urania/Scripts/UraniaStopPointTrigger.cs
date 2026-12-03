using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using TER.TDKHOA.NPC;
using TER.Items;
using TER.Story;
using TER.Interaction;

namespace TER.TDKHOA.Level29_Urania
{
    /// <summary>
    /// Điều phối việc dừng tuần tra, teleport Urania đến Stop Point và xử lý 2 lựa chọn (Ở lại / Tiếp tục):
    /// 
    /// 1. DỪNG TUẦN TRA & ĐẾN STOP POINT:
    ///    - Tắt Patrol (StopPatrol).
    ///    - Teleport an toàn trên NavMesh tới vị trí và hướng xoay của Stop Point (chắn trước cửa).
    ///    - Chuyển sang Conversation 3 (The Choice) để đối thoại với người chơi.
    /// 
    /// 2. NẾU CHỌN "Ở LẠI" (signal.urania.choice_stay):
    ///    - Urania quay trở lại trạng thái tuần tra (ResumePatrol).
    ///    - Hội thoại chuyển về lại Conversation 2 (Patrol Idle).
    ///    - Người chơi GIỮ NGUYÊN chìa khóa trong túi đồ (không bị tiêu hao hay thu hồi).
    ///    - Cho phép trigger kích hoạt lại khi người chơi ra cửa lần nữa.
    /// 
    /// 3. NẾU CHỌN "TIẾP TỤC" (signal.urania.choice_continue):
    ///    - Urania đứng yên tại chỗ.
    ///    - Vô hiệu hóa vĩnh viễn tương tác với Urania (DisableInteractionPermanently).
    ///    - Cửa thoát hiểm (UraniaDoor) cho phép người chơi dùng chìa khóa để mở bung ra.
    /// </summary>
    public class UraniaStopPointTrigger : MonoBehaviour
    {
        [Header("1. Điểm dừng chặn cửa (Stop Point)")]
        [Tooltip("Kéo GameObject vị trí điểm dừng của Urania vào đây (Urania sẽ đứng ở vị trí và quay mặt theo hướng của điểm này).")]
        [SerializeField] private Transform stopPoint;

        [Header("2. Hội thoại (Conversations)")]
        [Tooltip("Asset Conversation 3 (The Choice) để giao tiếp khi Urania ra chặn cửa.")]
        [SerializeField] private NPCConversationDefinition choiceConversation;

        [Tooltip("Asset Conversation 2 (Patrol Idle) để trả lại hội thoại khi chọn Ở lại.")]
        [SerializeField] private NPCConversationDefinition patrolConversation;

        [Header("3. Điều kiện kích hoạt ban đầu")]
        [Tooltip("Tín hiệu bắt buộc nếu có (ví dụ: signal.urania.safe_opened). Nếu để trống, sẽ kích hoạt ngay khi người chơi có chìa khóa.")]
        [SerializeField] private string requiredSignal = "signal.urania.safe_opened";

        [Tooltip("Tự động kích hoạt khi nhận được requiredSignal mà không cần người chơi bước vào collider.")]
        [SerializeField] private bool triggerImmediatelyOnSignal = false;

        [Tooltip("Chỉ kích hoạt một lần duy nhất cho mỗi lượt.")]
        [SerializeField] private bool triggerOnce = true;

        [Header("4. Xử lý Lựa chọn Ở Lại (Choice: Stay)")]
        [Tooltip("Signal khi chọn Ở lại từ Conversation 3")]
        [SerializeField] private string staySignal = "signal.urania.choice_stay";

        [Tooltip("Bắt buộc người chơi phải có chìa khóa mới kích hoạt chặn cửa.")]
        [SerializeField] private bool requireKey = true;

        [Tooltip("Vật phẩm chìa khóa (ItemDefinition).")]
        [SerializeField] private ItemDefinition keyItem;

        [Tooltip("ID của chìa khóa trong túi đồ")]
        [SerializeField] private string keyItemId = "ElavatorKey";

        [Header("5. Xử lý Lựa chọn Tiếp Tục (Choice: Continue)")]
        [Tooltip("Signal khi chọn Tiếp tục từ Conversation 3")]
        [SerializeField] private string continueSignal = "signal.urania.choice_continue";

        [Header("6. Kênh sự kiện nhiệm vụ")]
        [SerializeField] private MissionEventChannel missionEventChannel;

        [Header("7. Animation (Tùy chọn)")]
        [Tooltip("Tên animation state phát khi Urania đứng tại Stop Point (ví dụ: Sad, Talking1, Idle...).")]
        [SerializeField] private string stopAnimationState = "Sad";

        [Header("References (Tự động tìm nếu để trống)")]
        [SerializeField] private UraniaRoomPatrol uraniaPatrol;
        [SerializeField] private NavMeshAgent uraniaAgent;
        [SerializeField] private NPCMovement uraniaMovement;
        [SerializeField] private NPCInteraction uraniaInteraction;

        private bool hasTriggered = false;

        private void Awake()
        {
            AutoFindReferences();

            if (missionEventChannel != null)
            {
                missionEventChannel.OnSignalRaised += HandleSignalRaised;
            }
        }

        private void OnDestroy()
        {
            if (missionEventChannel != null)
            {
                missionEventChannel.OnSignalRaised -= HandleSignalRaised;
            }
        }

        private void HandleSignalRaised(string signal)
        {
            if (string.IsNullOrEmpty(signal)) return;

            // Sự kiện kích hoạt Stop Point ban đầu
            if (signal == requiredSignal)
            {
                if (triggerImmediatelyOnSignal && !hasTriggered)
                {
                    TeleportUraniaToStopPoint();
                }
                return;
            }

            // Sự kiện người chơi chọn "Ở LẠI"
            if (signal == staySignal)
            {
                HandleChoiceStay();
                return;
            }

            // Sự kiện người chơi chọn "TIẾP TỤC"
            if (signal == continueSignal)
            {
                HandleChoiceContinue();
                return;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (hasTriggered && triggerOnce) return;

            // Chỉ người chơi mới kích hoạt trigger
            bool isPlayer = other.CompareTag("Player") ||
                            other.transform.root.CompareTag("Player") ||
                            other.GetComponentInParent<PlayerInteractor>() != null;

            if (!isPlayer)
                return;

            // Kiểm tra chìa khóa trong túi đồ người chơi
            bool hasKey = CheckPlayerHasKey();

            if (requireKey && !hasKey)
            {
                return;
            }

            if (!requireKey && !hasKey)
            {
                bool hasSignal = false;
                if (!string.IsNullOrEmpty(requiredSignal))
                {
                    var flags = TER.Flags.GameFlagStore.FindActiveStore();
                    if (flags != null && flags.Has(requiredSignal))
                    {
                        hasSignal = true;
                    }
                    else
                    {
                        var manager = FindFirstObjectByType<MissionManager>();
                        if (manager != null && manager.HasReceivedSignal(requiredSignal))
                        {
                            hasSignal = true;
                        }
                    }
                }
                else
                {
                    hasSignal = true;
                }

                if (!hasSignal)
                    return;
            }

            TeleportUraniaToStopPoint();
        }

        /// <summary>
        /// Thực hiện dừng tuần tra, teleport Urania đến Stop Point và chuyển sang Conversation 3
        /// </summary>
        [ContextMenu("Teleport Urania To Stop Point")]
        public void TeleportUraniaToStopPoint()
        {
            if (hasTriggered && triggerOnce) return;

            AutoFindReferences();

            if (stopPoint == null)
            {
                Debug.LogWarning("[UraniaStopPointTrigger] Chưa gán Stop Point! Hãy kéo GameObject vị trí đứng vào ô Stop Point.", this);
                return;
            }

            if (uraniaAgent == null)
            {
                Debug.LogWarning("[UraniaStopPointTrigger] Không tìm thấy NavMeshAgent của Urania!", this);
                return;
            }

            hasTriggered = true;

            // 1. TẮT HOÀN TOÀN TRẠNG THÁI PATROL
            if (uraniaPatrol != null)
            {
                uraniaPatrol.StopPatrol(true);
            }

            if (uraniaMovement != null)
            {
                uraniaMovement.StopMoving();
            }

            if (uraniaAgent.isOnNavMesh)
            {
                uraniaAgent.isStopped = true;
                uraniaAgent.ResetPath();
            }

            // 2. Tìm tọa độ hợp lệ trên NavMesh tại Stop Point
            Vector3 targetPos = stopPoint.position;
            if (NavMesh.SamplePosition(stopPoint.position, out NavMeshHit hit, 3.5f, NavMesh.AllAreas))
            {
                targetPos = hit.position;
            }

            // 3. TELEPORT AGENT ĐẾN STOP POINT
            uraniaAgent.Warp(targetPos);
            uraniaAgent.transform.rotation = stopPoint.rotation;

            // 4. Phát animation biểu cảm tại điểm dừng
            if (!string.IsNullOrEmpty(stopAnimationState))
            {
                var animator = uraniaAgent.GetComponentInChildren<Animator>();
                if (animator != null)
                {
                    animator.CrossFade(stopAnimationState, 0.2f);
                }
            }

            // 5. CHUYỂN HỘI THOẠI TRỰC TIẾP SANG CONVERSATION 3 (The Choice)
            if (uraniaInteraction != null)
            {
                NPCConversationDefinition targetConv = choiceConversation;

                if (targetConv == null && uraniaInteraction.Conversations != null)
                {
                    foreach (var conv in uraniaInteraction.Conversations)
                    {
                        if (conv != null && (conv.ConversationId == "urania_the_choice" || conv.name.IndexOf("Choice", System.StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            targetConv = conv;
                            break;
                        }
                    }
                }

                if (targetConv != null)
                {
                    uraniaInteraction.SetOverrideConversation(targetConv);
                    Debug.Log($"<color=cyan><b>[UraniaStopPointTrigger]</b> Đã chuyển hội thoại Urania sang '{targetConv.name}' (Conversation 3)!</color>", this);
                }
                else
                {
                    Debug.LogWarning("[UraniaStopPointTrigger] Chưa tìm thấy asset Conversation 3 (The Choice)! Hãy kéo vào ô Choice Conversation trên Inspector.", this);
                }
            }

            // 6. Gửi signal hoàn thành Mission 06 (Mở két sắt) nếu chưa gửi
            string safeSignal = "signal.urania.safe_opened";
            var flags = TER.Flags.GameFlagStore.FindActiveStore();
            flags?.Set(safeSignal);
            if (missionEventChannel != null)
            {
                missionEventChannel.Raise(safeSignal);
            }
            var missionMgr = FindFirstObjectByType<MissionManager>();
            missionMgr?.ReceiveSignal(safeSignal);

            Debug.Log($"<color=green><b>[UraniaStopPointTrigger]</b> Urania đã dừng tuần tra và teleport ra chặn cửa ({stopPoint.name})!</color>", this);
        }

        /// <summary>
        /// Xử lý khi người chơi chọn "Ở LẠI":
        /// - Urania tiếp tục đi tuần.
        /// - Hội thoại quay về Conversation 2.
        /// - Người chơi GIỮ NGUYÊN chìa khóa trong túi đồ (không tiêu hao).
        /// - Cho phép trigger kích hoạt lại khi người chơi ra cửa lần nữa.
        /// </summary>
        public void HandleChoiceStay()
        {
            AutoFindReferences();

            Debug.Log("<color=yellow><b>[UraniaStopPointTrigger]</b> Người chơi đã chọn 'Ở LẠI'! Urania tiếp tục tuần tra. Giữ nguyên chìa khóa trong túi đồ...</color>");

            // 1. Urania tiếp tục đi tuần (ResumePatrol)
            if (uraniaPatrol != null)
            {
                uraniaPatrol.UnlockPatrol();
                uraniaPatrol.ResumePatrol();
            }

            // 2. Hội thoại chuyển về lại Conversation 2 (Patrol Idle)
            if (uraniaInteraction != null)
            {
                // Allow Conversation 3 triggers to fire again if the player triggers the door block again.
                if (choiceConversation != null)
                {
                    uraniaInteraction.ResetConversationTriggers(choiceConversation);
                }

                NPCConversationDefinition patrolConv = patrolConversation;
                if (patrolConv == null && uraniaInteraction.Conversations != null)
                {
                    foreach (var conv in uraniaInteraction.Conversations)
                    {
                        if (conv != null && (conv.ConversationId == "urania_patrol_idle" || conv.name.IndexOf("Patrol", System.StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            patrolConv = conv;
                            break;
                        }
                    }
                }

                if (patrolConv != null)
                {
                    uraniaInteraction.SetOverrideConversation(patrolConv);
                }
            }

            // 3. Reset cờ flag
            var flags = TER.Flags.GameFlagStore.FindActiveStore();
            flags?.Clear(staySignal);

            // 4. Cho phép trigger kích hoạt lại khi người chơi ra cửa lần nữa
            hasTriggered = false;

            // 5. Hiển thị thông báo cốt truyện
            StoryFeedback.Notify(null, "Bạn đã chọn ở lại cùng Urania. Cô ấy tiếp tục đi lại trong căn phòng.");
        }

        /// <summary>
        /// Xử lý khi người chơi chọn "TIẾP TỤC":
        /// - Urania đứng yên tại chỗ.
        /// - Khóa không cho tương tác với Urania lần nữa.
        /// - Cho phép người chơi dùng chìa khóa mở cửa thoát hiểm.
        /// </summary>
        public void HandleChoiceContinue()
        {
            AutoFindReferences();

            Debug.Log("<color=green><b>[UraniaStopPointTrigger]</b> Người chơi đã chọn 'TIẾP TỤC'! Urania đứng yên tại chỗ. Khóa vĩnh viễn tương tác với Urania...</color>");

            if (uraniaPatrol != null)
            {
                uraniaPatrol.StopPatrol(true);
            }

            if (uraniaInteraction != null)
            {
                uraniaInteraction.ClearOverrideConversation();
                uraniaInteraction.DisableInteractionPermanently();
            }

            StoryFeedback.Notify(null, "Cánh cửa thoát hiểm đã có thể mở bằng chìa khóa...");
        }

        public bool CheckPlayerHasKey()
        {
            var inv = FindFirstObjectByType<TER.Items.Inventory>();
            if (inv != null)
            {
                if (keyItem != null && inv.Has(keyItem)) return true;
                if (!string.IsNullOrEmpty(keyItemId) && inv.HasId(keyItemId)) return true;
                if (inv.HasId("ElavatorKey") || inv.HasId("Key_Door_IronSafe")) return true;

                if (inv.Items != null)
                {
                    foreach (var item in inv.Items)
                    {
                        if (item == null) continue;
                        if (item.Id == "ElavatorKey" || item.Id == "Key_Door_IronSafe" || (!string.IsNullOrEmpty(keyItemId) && item.Id == keyItemId))
                            return true;
                        if (item.name.IndexOf("key", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                            item.DisplayName.IndexOf("chìa khóa", System.StringComparison.OrdinalIgnoreCase) >= 0)
                            return true;
                    }
                }
            }

            var tdkhoaInv = FindFirstObjectByType<TER.TDKHOA.Items.Inventory>();
            if (tdkhoaInv != null && tdkhoaInv.Items != null)
            {
                foreach (var item in tdkhoaInv.Items)
                {
                    if (item == null) continue;
                    if (item.Id == "ElavatorKey" || item.Id == "Key_Door_IronSafe" || (!string.IsNullOrEmpty(keyItemId) && item.Id == keyItemId))
                        return true;
                    if (item.name.IndexOf("key", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                        item.DisplayName.IndexOf("chìa khóa", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }

            return false;
        }

        private void AutoFindReferences()
        {
            if (uraniaPatrol == null)
            {
                uraniaPatrol = FindFirstObjectByType<UraniaRoomPatrol>();
            }

            if (uraniaPatrol != null)
            {
                if (uraniaAgent == null) uraniaAgent = uraniaPatrol.GetComponent<NavMeshAgent>() ?? uraniaPatrol.GetComponentInChildren<NavMeshAgent>();
                if (uraniaMovement == null) uraniaMovement = uraniaPatrol.GetComponent<NPCMovement>() ?? uraniaPatrol.GetComponentInChildren<NPCMovement>();
                if (uraniaInteraction == null) uraniaInteraction = uraniaPatrol.GetComponent<NPCInteraction>() ?? uraniaPatrol.GetComponentInChildren<NPCInteraction>();
            }
            else if (uraniaAgent == null)
            {
                GameObject uraniaObj = GameObject.Find("Urania Variant") ?? GameObject.Find("Urania");
                if (uraniaObj != null)
                {
                    uraniaAgent = uraniaObj.GetComponent<NavMeshAgent>() ?? uraniaObj.GetComponentInChildren<NavMeshAgent>();
                    if (uraniaPatrol == null) uraniaPatrol = uraniaObj.GetComponentInChildren<UraniaRoomPatrol>();
                    if (uraniaMovement == null) uraniaMovement = uraniaObj.GetComponentInChildren<NPCMovement>();
                    if (uraniaInteraction == null) uraniaInteraction = uraniaObj.GetComponentInChildren<NPCInteraction>();
                }
            }

            if (stopPoint == null)
            {
                GameObject sp = GameObject.Find("Urania_StopPoint") ?? GameObject.Find("StopPoint") ?? GameObject.Find("Stop_Point");
                if (sp != null) stopPoint = sp.transform;
            }

            if (missionEventChannel == null)
            {
                missionEventChannel = Resources.Load<MissionEventChannel>("MissionEventChannel");
            }
        }
    }
}
