using March7thHoney.Data;
using March7thHoney.Enums.Avatar;
using March7thHoney.Enums.Item;

namespace March7thHoney.WebServer.Controllers;

// Official relic recommendation tables: per-slot ordered sub-affix properties and hit counts.
internal static class AvatarRelicRecommendHelper
{
    // Keyed by RelicTypeEnum (1..6); each list keeps the recommendation order and AffixCount as the hit count.
    public static Dictionary<int, List<(string Prop, int Count)>> GetSlotSubAffixes(uint avatarId)
    {
        var result = new Dictionary<int, List<(string Prop, int Count)>>();
        var subType = GameData.UpgradeAvatarSubTypeData.GetValueOrDefault(avatarId)?.SubType
                      ?? UpgradeAvatarSubRelicTypeEnum.Base;
        var levels = GameData.UpgradeAvatarSubRelicData.GetValueOrDefault(subType, [])
            .GetValueOrDefault(RarityEnum.CombatPowerRelicRarity5, [])
            .GetValueOrDefault(15u, []);
        foreach (var (slotType, excel) in levels)
        {
            var list = excel.SubAffixes
                .Select(s => (Prop: s.AffixProperty.ToString(), Count: (int)s.AffixCount))
                .ToList();
            if (list.Count > 0) result[(int)slotType] = list;
        }

        return result;
    }

    // Distinct sub-affix properties across all slots, in recommendation order, capped at four.
    public static List<string> GetSubProps(uint avatarId) =>
        GetSlotSubAffixes(avatarId).Values
            .SelectMany(list => list.Select(item => item.Prop))
            .Distinct()
            .Take(4)
            .ToList();
}
