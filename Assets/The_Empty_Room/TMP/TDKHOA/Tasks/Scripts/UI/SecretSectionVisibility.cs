using UnityEngine;

public sealed class SecretSectionVisibility : MonoBehaviour
{
    [SerializeField] private MissionManager missionManager;
    [SerializeField] private GameObject secretSection;

    private const string SecretSectionPath =
        "MissionJournal/Background/MissionListContainer/SecretSection";

    private void Awake()
    {
        // Inspector references are optional. This component is intended to live
        // on TaskCanvas, so use its hierarchy to find the section automatically.
        if (missionManager == null)
            missionManager = FindFirstObjectByType<MissionManager>();

        if (secretSection == null)
        {
            Transform sectionTransform = transform.Find(SecretSectionPath);
            if (sectionTransform != null)
                secretSection = sectionTransform.gameObject;
        }
    }

    private void OnEnable()
    {
        if (missionManager != null)
            missionManager.OnMissionStateChanged += HandleMissionStateChanged;
    }

    private void Start()
    {
        // Chạy sau Awake của MissionManager để progress đã được khởi tạo.
        RefreshVisibility();

        if (missionManager == null)
            Debug.LogError("SecretSectionVisibility: không tìm thấy MissionManager trong scene.", this);

        if (secretSection == null)
            Debug.LogError(
                $"SecretSectionVisibility: không tìm thấy SecretSection tại '{SecretSectionPath}'. " +
                "Hãy gắn component lên TaskCanvas hoặc gán Secret Section trong Inspector.",
                this);
    }

    private void OnDisable()
    {
        if (missionManager != null)
            missionManager.OnMissionStateChanged -= HandleMissionStateChanged;
    }

    private void HandleMissionStateChanged(
        MissionProgress progress,
        MissionStateChangeReason reason)
    {
        RefreshVisibility();
    }

    private void RefreshVisibility()
    {
        if (missionManager == null || secretSection == null)
            return;

        bool hasVisibleSecretMission = false;

        foreach (MissionProgress progress in missionManager.GetJournalMissions())
        {
            MissionDefinition definition =
                missionManager.GetDefinition(progress.MissionId);

            if (definition != null &&
                definition.Category == MissionCategory.Secret)
            {
                hasVisibleSecretMission = true;
                break;
            }
        }

        secretSection.SetActive(hasVisibleSecretMission);
    }
}
