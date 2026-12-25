using System;
using System.Collections.Generic;
using System.Linq;

namespace HsrStudio.Core;

public enum AttrField
{
    Attack, AttackAdd, Defence, DefenceAdd,
    Hp, HpAdd, Speed, Crit, CritDmg, Aggro
}

public static class AttrMeta
{
    public static readonly AttrField[] Order =
    {
        AttrField.Attack, AttrField.AttackAdd, AttrField.Defence, AttrField.DefenceAdd,
        AttrField.Hp, AttrField.HpAdd, AttrField.Speed, AttrField.Crit,
        AttrField.CritDmg, AttrField.Aggro
    };

    public static string Cn(AttrField f) => f switch
    {
        AttrField.Attack => "攻击",
        AttrField.AttackAdd => "攻击成长",
        AttrField.Defence => "防御",
        AttrField.DefenceAdd => "防御成长",
        AttrField.Hp => "生命",
        AttrField.HpAdd => "生命成长",
        AttrField.Speed => "速度",
        AttrField.Crit => "暴击率",
        AttrField.CritDmg => "暴击伤害",
        AttrField.Aggro => "仇恨",
        _ => f.ToString()
    };
}

public sealed class AttrRow
{
    public int Promotion { get; init; }
    public long RowOffset { get; init; }
    public double[] Values { get; init; } = Array.Empty<double>();
    public long[] Offsets { get; init; } = Array.Empty<long>();

    public double Get(AttrField f) => Values[(int)f];
    public long OffsetOf(AttrField f) => Offsets[(int)f];
}

public sealed class AttrResult
{
    public string ContainerMd5 { get; init; } = "";
    public int AvatarId { get; init; }
    public List<AttrRow> Rows { get; init; } = new();
}

/// <summary>
/// AvatarPromotionExcelTable 的行定位。
/// 行头 = varint(AvatarID) + Promotion，其后是 10 个 FixPoint：
/// Attack / AttackAdd / Defence / DefenceAdd / HP / HPAdd / Speed / Crit / CritDmg / Aggro
/// </summary>
public static class AttrLocator
{
    public static bool LooksLikeAttrs(double[] v)
    {
        if (v.Length < 10) return false;
        // 低晋阶的角色属性和满级差很多，阈值放宽容纳全部阶段
        return v[0] > 3 && v[0] < 20000
            && v[1] >= 0 && v[1] < 500
            && v[2] > 1 && v[2] < 20000
            && v[3] >= 0 && v[3] < 500
            && v[4] > 10 && v[4] < 60000
            && v[5] >= 0 && v[5] < 500
            && v[6] >= 20 && v[6] <= 300
            && v[7] >= 0 && v[7] <= 1.1
            && v[8] >= 0.3 && v[8] <= 8
            && v[9] > 0 && v[9] <= 500;
    }

    /// <summary>在属性容器里找某个角色的全部晋阶行。</summary>
    public static Dictionary<int, AttrRow> Locate(byte[] data, int avatarId)
    {
        var result = new Dictionary<int, AttrRow>();
        byte[] aid = FixPoint.Varint(avatarId);
        foreach (long hit in DesignData.FindAll(data, aid))
        {
            int i = (int)hit;
            int nxt = i + aid.Length;
            if (nxt >= data.Length) continue;
            int promo = data[nxt];
            if (promo > 6) continue;   // 晋阶只有 0~6

            for (int skip = 1; skip < 26; skip++)
            {
                int o = nxt + skip;
                if (o >= data.Length) break;
                var vals = new double[10];
                var offs = new long[10];
                int p = o;
                bool ok = true;
                try
                {
                    for (int k = 0; k < 10; k++)
                    {
                        offs[k] = p;
                        vals[k] = FixPoint.Decode(data, p, out int len);
                        p += len;
                    }
                }
                catch { ok = false; }

                if (ok && LooksLikeAttrs(vals))
                {
                    if (!result.ContainsKey(promo))
                        result[promo] = new AttrRow
                        {
                            Promotion = promo,
                            RowOffset = o,
                            Values = vals,
                            Offsets = offs
                        };
                    break;
                }
            }
        }
        return result;
    }

    /// <summary>挑属性表所在的容器：20~23MB 那个。</summary>
    public static (string Md5, byte[] Data)? FindContainer(DesignData dd)
    {
        var cands = dd.Containers().Where(c => c.Size > 20_000_000 && c.Size < 23_000_000);
        foreach (var c in cands)
        {
            var data = dd.Container(c.Md5);
            if (DesignData.FindAll(data, FixPoint.Varint(1308), 0).Count > 0)
                return (c.Md5, data);
        }
        foreach (var c in dd.Containers().Where(c => c.Size > 5_000_000 && c.Size < 50_000_000))
        {
            var data = dd.Container(c.Md5);
            if (DesignData.FindAll(data, FixPoint.Varint(1308), 0).Count > 0)
                return (c.Md5, data);
        }
        return null;
    }

    public static AttrResult Load(DesignData dd, int avatarId)
    {
        var got = FindContainer(dd) ?? throw new InvalidOperationException("找不到属性容器");
        var rows = Locate(got.Data, avatarId);
        return new AttrResult
        {
            ContainerMd5 = got.Md5,
            AvatarId = avatarId,
            Rows = rows.OrderBy(kv => kv.Key).Select(kv => kv.Value).ToList()
        };
    }
}
