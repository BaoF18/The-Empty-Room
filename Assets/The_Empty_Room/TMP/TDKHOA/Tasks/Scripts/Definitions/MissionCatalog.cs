using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "MissionCatalog",
    menuName = "TER/Tasks/Mission Catalog")]
public sealed class MissionCatalog : ScriptableObject
{
    [SerializeField] private List<MissionDefinition> missions = new();

    public IReadOnlyList<MissionDefinition> Missions => missions;

    public MissionDefinition FindById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (var m in missions)
            if (m != null && m.Id == id) return m;
        return null;
    }

    private void OnValidate()
    {
        var seen = new HashSet<string>();
        foreach (var m in missions)
        {
            if (m == null) continue;

            if (string.IsNullOrEmpty(m.Id))
            {
                Debug.LogWarning($"[MissionCatalog] '{m.name}' has empty Id.", this);
                continue;
            }
            if (!seen.Add(m.Id))
                Debug.LogError($"[MissionCatalog] Duplicate mission Id: {m.Id}", this);
            if (string.IsNullOrEmpty(m.Title))
                Debug.LogWarning($"[MissionCatalog] Mission '{m.Id}' has empty Title.", this);
        }
    }
}
