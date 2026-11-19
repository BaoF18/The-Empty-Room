using System;
using System.Collections;
using UnityEngine;
using TER.Story;

namespace TER.TDKHOA.PangeaTrade
{
    /// <summary>
    /// Quản lý chuỗi hành vi của Pangea khi tiếp cận và sửa chữa thang máy hỏng (Mốc 5).
    /// - Khi Pangea bước vào vùng trigger (hoặc Player gọi): Hiện Subtitle thoại Pangea.
    /// - Điều hướng Pangea chạy đến Điểm đặt chân (pangeaStandPoint).
    /// - Xoay Pangea hướng mặt thẳng vào Bảng điện (pangeaRepairPoint).
    /// - Bật animation sửa chữa (IsRepairing) và đếm ngược thời gian sửa (repairDuration).
    /// - Khi sửa xong: Tắt animation, hiện Subtitle thông báo hoàn thành, và mở khóa thoát hiểm.
    /// </summary>
    public class PangeaElevatorRepairer : MonoBehaviour
    {
        [Header("Điểm Định Vị Pangea")]
        [Tooltip("Điểm đặt chân trên sàn để Pangea đứng sửa")]
        [SerializeField] private Transform pangeaStandPoint;
        [Tooltip("Điểm bảng điện trên tường để Pangea xoay mặt và nhắm tới")]
        [SerializeField] private Transform pangeaRepairPoint;

        [Header("Thời Gian Sửa Thang Máy")]
        [Tooltip("Thời gian (giây) Pangea thao tác kỹ thuật sửa bảng điện")]
        [SerializeField] private float repairDuration = 12.0f;

        [Header("Subtitles")]
        [TextArea(2, 3)]
        [SerializeField] private string startRepairSubtitle = "Pangea: Lùi lại một chút, cho tôi chút thời gian để sửa thang máy nhé!";
        [TextArea(2, 3)]
        [SerializeField] private string completedRepairSubtitle = "Pangea: Xong rồi! Thang máy đã hoạt động trở lại, vào thôi!";

        [Header("Audio (Tùy chọn)")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip repairVoiceClip;
        [SerializeField] private AudioClip repairCompletedVoiceClip;

        [Header("Elevator Trigger Reference")]
        [SerializeField] private ElevatorBrokenTrigger elevatorTrigger;

        public bool IsRepairing { get; private set; } = false;
        public bool IsRepairCompleted { get; private set; } = false;
        private bool hasTriggered = false;

        public Transform StandPoint => pangeaStandPoint;
        public Transform RepairPoint => pangeaRepairPoint;
        public float RepairDuration => repairDuration;

        private void Awake()
        {
            if (elevatorTrigger == null)
                elevatorTrigger = GetComponent<ElevatorBrokenTrigger>();

            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (hasTriggered || IsRepairCompleted || IsRepairing) return;

            // Kiểm tra xem có phải Pangea bước vào vùng trigger thang máy không
            var pangea = other.GetComponent<PangeaCompanionHandler>();
            if (pangea == null) pangea = other.GetComponentInParent<PangeaCompanionHandler>();

            if (pangea != null && PangeaCompanionHandler.IsRepairQuestAccepted)
            {
                StartRepairProcess(pangea);
            }
        }

        public void StartRepairProcess(PangeaCompanionHandler pangea)
        {
            if (hasTriggered || IsRepairCompleted || IsRepairing) return;
            if (pangea == null) return;

            hasTriggered = true;
            IsRepairing = true;

            StartCoroutine(RepairSequenceRoutine(pangea));
        }

        private IEnumerator RepairSequenceRoutine(PangeaCompanionHandler pangea)
        {
            Debug.Log("<color=yellow>[PANGEA REPAIRER]</color> Pangea đã bước vào khu vực thang máy! Bắt đầu chuỗi sửa chữa.");

            // 1. Hiện Subtitle thoại của Pangea
            ShowSubtitle(startRepairSubtitle);
            if (audioSource != null && repairVoiceClip != null)
                audioSource.PlayOneShot(repairVoiceClip);

            // 2. Tắt đèn cabin thang máy (ngắt điện an toàn để sửa)
            if (elevatorTrigger != null)
            {
                elevatorTrigger.CutPowerForRepair();
            }

            // 3. Cho Pangea chạy đến điểm đặt chân và xoay mặt vào bảng điện
            bool pangeaFinished = false;
            pangea.StartElevatorRepair(pangeaStandPoint, pangeaRepairPoint, repairDuration, () =>
            {
                pangeaFinished = true;
            });

            // Đợi Pangea thao tác xong theo đúng thời gian cấu hình
            while (!pangeaFinished)
            {
                yield return null;
            }

            IsRepairing = false;
            IsRepairCompleted = true;

            // 4. Hiện Subtitle thông báo đã sửa xong
            ShowSubtitle(completedRepairSubtitle);
            if (audioSource != null && repairCompletedVoiceClip != null)
                audioSource.PlayOneShot(repairCompletedVoiceClip);

            // 5. Báo cho ElevatorBrokenTrigger kích hoạt bật đèn sáng lại và sẵn sàng thoát hiểm
            if (elevatorTrigger != null)
            {
                elevatorTrigger.OnElevatorRepairCompleted();
            }

            Debug.Log("<color=#33FF33>[PANGEA REPAIRER]</color> Sửa thang máy hoàn tất 100%!");
        }

        public void ShowSubtitle(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            var subtitleUi = FindFirstObjectByType<StorySubtitleUI>();
            if (subtitleUi != null)
            {
                subtitleUi.ShowNotice(text);
            }
            else
            {
                Debug.Log($"<color=cyan>[SUBTITLE]</color> {text}");
            }
        }
    }
}

