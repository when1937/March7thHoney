using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace HsrStudio.Core;

/// <summary>
/// 隐藏入口 `HSR-Studio.exe --dump-inventory &lt;out.json&gt; [gameDir]`：
/// 把三个扫描器的结果原样落盘，供 verify_dump.py 与 Python 工具链（build_inventory.py）对账。
/// </summary>
public static class InventoryDump
{
    public static int Run(string dir, string outPath)
    {
        var dd = new DesignData(dir);
        if (!dd.IsUsable)
        {
            Console.Error.WriteLine("数据目录不可用：" + dir);
            return 1;
        }

        var skillRows = new List<object>();
        int locatedLevels = 0, locatedParams = 0;
        foreach (int sid in EffectScan.SkillIds.OrderBy(x => x))
        {
            var d = EffectScan.ScanSkill(dd, sid);
            var lvs = new List<object>();
            foreach (var it in d.Items)
            {
                locatedLevels++;
                locatedParams += it.Params.Count;
                lvs.Add(new
                {
                    title = it.Title,
                    offset = it.Offset,
                    values = it.Params.Select(p => p.Value).ToArray(),
                    offsets = it.Params.Select(p => p.Offset).ToArray(),
                    copies = it.Params.Select(p => p.Copies).ToArray()
                });
            }
            skillRows.Add(new { id = sid, note = d.Note, levels = lvs });
        }

        var ex = EffectScan.ScanExRank(dd, 0, null);
        int exRows = ex.Items.Count;
        int exOk = ex.Items.Count(i => i.Params.Count > 0);
        int exParams = ex.Items.Sum(i => i.Params.Count);

        var ab = EffectScan.ScanAbility(dd, 0, 0, null);
        int abItems = ab.Items.Count;
        int abConsts = ab.Items.Sum(i => i.Params.Count);

        var root = new
        {
            dir,
            skill = new { skills = skillRows.Count, locatedLevels, locatedParams, detail = skillRows },
            exrank = new
            {
                container = ex.ContainerMd5,
                rows = exRows,
                ok = exOk,
                paramsCount = exParams,
                note = ex.Note,
                items = ex.Items.Select(i => new
                {
                    i.Title,
                    i.Offset,
                    values = i.Params.Select(p => p.Value).ToArray(),
                    offsets = i.Params.Select(p => p.Offset).ToArray()
                }).ToArray()
            },
            ability = new
            {
                container = ab.ContainerMd5,
                items = abItems,
                consts = abConsts,
                note = ab.Note
            }
        };
        File.WriteAllBytes(outPath, JsonSerializer.SerializeToUtf8Bytes(root));
        Console.WriteLine($"skill: skills={skillRows.Count} locatedLevels={locatedLevels} locatedParams={locatedParams}");
        Console.WriteLine($"exrank: rows={exRows} ok={exOk} params={exParams}");
        Console.WriteLine($"ability: items={abItems} consts={abConsts}");
        return 0;
    }
}
