namespace March7thHoney.Data.Custom;

/// <summary>
///     Config/Custom/LightConeStack.json. Puts every light cone of the avatar's path (or an explicit list) into
///     BattleAvatar.EquipmentList next to the equipped one. The client applies the stats and passive skill of every
///     entry it finds there, so a single avatar ends up carrying all of them at once.
/// </summary>
public class LightConeStackConfig
{
    public bool Enabled { get; set; } = false;

    // "SamePath": every light cone whose path matches the avatar. "List": ExtraIds only.
    public string Mode { get; set; } = "SamePath";

    // Avatar ids the stacking applies to; empty means every avatar.
    public List<int> AvatarIds { get; set; } = [];

    // Light cone ids appended in both modes (already equipped ones are skipped).
    public List<int> ExtraIds { get; set; } = [];

    // Level / Promotion / Rank written on each appended light cone.
    public int Level { get; set; } = 80;
    public int Promotion { get; set; } = 6;
    public int Rank { get; set; } = 5;

    // Path name -> light cone ids. EquipmentConfig has no path column, so the map lives in this file.
    public Dictionary<string, List<int>> ByPath { get; set; } = [];

    public bool AppliesTo(int avatarId)
    {
        return AvatarIds.Count == 0 || AvatarIds.Contains(avatarId);
    }

    public IEnumerable<int> ResolveIds(string baseTypeName)
    {
        if (string.Equals(Mode, "SamePath", StringComparison.OrdinalIgnoreCase) &&
            ByPath.TryGetValue(baseTypeName, out var samePath))
        {
            foreach (var id in samePath) yield return id;
        }

        foreach (var id in ExtraIds) yield return id;
    }
}
