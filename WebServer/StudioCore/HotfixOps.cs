using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HsrStudio.Core;

/// <summary>
/// 热更下发的纯文件操作（不依赖 UI）：
///   · Generate：把当前 DesignData 目录复制成热更目录（design/client/Windows），
///     重写清单 M_Design_ArchiveV.bytes 里的 M_DesignV 行，清理旧索引与不再引用的容器。
///   · ApplyServer / RestoreServer：改/还原服务端 Config/Hotfix.json 与 Config.json（带 .bak 备份）。
///   · Inspect*：给界面显示状态用。
/// </summary>
public static class HotfixOps
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static readonly JsonSerializerOptions JsonPretty = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string ServedDir(string hotfixRoot)
        => Path.Combine(GamePath.Normalize(hotfixRoot), "design", "client", "Windows");

    // ---------------- 生成热更目录 ----------------

    public static string Generate(string gameDir, string hotfixRoot)
    {
        hotfixRoot = GamePath.Normalize(hotfixRoot);
        if (hotfixRoot.Length == 0) throw new InvalidOperationException("先填热更目录");
        string served = ServedDir(hotfixRoot);
        Directory.CreateDirectory(served);

        var dd = new DesignData(gameDir);
        if (!dd.IsUsable) throw new InvalidOperationException("游戏数据目录无效：" + gameDir);

        var (idxMd5, idxLen) = dd.ReadPointer();
        byte[] idx = dd.ReadIndex();
        if (idx.Length != idxLen) throw new InvalidDataException($"索引长度不符：{idx.Length} != {idxLen}");
        string realMd5 = DesignData.Md5Hex(idx);
        if (realMd5 != idxMd5) throw new InvalidDataException($"索引 md5 与指针不符：{realMd5} != {idxMd5}");

        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int nContainer = 0, nCn = 0, nNative = 0;

        void Copy(string src, string rel)
        {
            string dst = Path.Combine(served, rel);
            string? dir = Path.GetDirectoryName(dst);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.Copy(src, dst, true);
            keep.Add(rel);
        }

        // 索引里出现过该容器的 16B 摘要才算被引用（避免把残留旧容器带进热更目录）
        static bool Referenced(byte[] index, string md5)
            => index.AsSpan().IndexOf(Convert.FromHexString(md5)) >= 0;

        Copy(Path.Combine(dd.Dir, "M_DesignV.bytes"), "M_DesignV.bytes");
        Copy(Path.Combine(dd.Dir, $"DesignV_{idxMd5}.bytes"), $"DesignV_{idxMd5}.bytes");

        foreach (var (md5, _) in dd.Containers())
        {
            if (!Referenced(idx, md5)) continue;
            string src = Path.Combine(dd.Dir, md5 + ".bytes");
            if (!File.Exists(src)) continue;
            Copy(src, md5 + ".bytes");
            nContainer++;
        }

        // 文本容器放在 cn 子目录，客户端按 /design/client/Windows/cn/<md5>.bytes 取
        string cnDir = Path.Combine(dd.Dir, "cn");
        if (Directory.Exists(cnDir))
        {
            foreach (var f in Directory.GetFiles(cnDir, "*.bytes"))
            {
                string n = Path.GetFileNameWithoutExtension(f);
                if (!DesignData.IsMd5Name(n) || !Referenced(idx, n)) continue;
                Copy(f, Path.Combine("cn", n + ".bytes"));
                nCn++;
            }
        }

        string ndSrc = Path.GetFullPath(Path.Combine(dd.Dir, "..", "..", "NativeData", "Windows"));
        if (Directory.Exists(ndSrc))
        {
            static bool IsGameTemp(string name)
                => name.EndsWith("_cache.bytes", StringComparison.OrdinalIgnoreCase) ||
                   name.EndsWith("_tmp.bytes", StringComparison.OrdinalIgnoreCase);

            foreach (var f in Directory.GetFiles(ndSrc))
            {
                string n = Path.GetFileName(f);
                if (IsGameTemp(n)) continue;
                if (n.Equals("M_NativeDataV.bytes", StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("NativeDataV_", StringComparison.OrdinalIgnoreCase))
                {
                    Copy(f, Path.Combine("NativeData", n));
                    nNative++;
                }
            }
            string cc = Path.Combine(ndSrc, "ConsoleConfig");
            if (Directory.Exists(cc))
                foreach (var f in Directory.GetFiles(cc))
                {
                    string n = Path.GetFileName(f);
                    if (IsGameTemp(n)) continue;
                    Copy(f, Path.Combine("NativeData", "ConsoleConfig", n));
                    nNative++;
                }
        }

        // 清单模板：优先用热更目录现有的；没有就用 StreamingAssets 的
        string manPath = Path.Combine(served, "M_Design_ArchiveV.bytes");
        string? template = null;
        if (File.Exists(manPath)) template = manPath;
        else
        {
            string s = Path.GetFullPath(Path.Combine(dd.Dir, "..", "..", "..", "StreamingAssets", "DesignData", "Windows", "M_Design_ArchiveV.bytes"));
            if (File.Exists(s)) template = s;
        }

        var lines = new List<string>();
        if (template != null)
            foreach (var ln in File.ReadAllLines(template, Encoding.UTF8))
                if (!string.IsNullOrWhiteSpace(ln)) lines.Add(ln.Trim());

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        bool found = false;
        for (int i = 0; i < lines.Count; i++)
        {
            try
            {
                var o = JsonNode.Parse(lines[i])?.AsObject();
                if (o == null) continue;
                if ((string?)o["FileName"] == "M_DesignV")
                {
                    o["ContentHash"] = idxMd5;
                    o["FileSize"] = idxLen;
                    o["TimeStamp"] = now;
                    lines[i] = o.ToJsonString(JsonOpts);
                    found = true;
                }
            }
            catch { }
        }
        if (!found)
            lines.Insert(0, new JsonObject
            {
                ["MajorVersion"] = 0,
                ["MinorVersion"] = 0,
                ["PatchVersion"] = 0,
                ["PrevPatch"] = 0,
                ["ContentHash"] = idxMd5,
                ["FileSize"] = idxLen,
                ["TimeStamp"] = now,
                ["FileName"] = "M_DesignV",
                ["BaseAssetsDownloadUrl"] = ""
            }.ToJsonString(JsonOpts));

        // 指向不存在文件的行去掉（M_NativeDataV / M_Design_PatchV）
        var kept = new List<string>();
        foreach (var ln in lines)
        {
            try
            {
                var o = JsonNode.Parse(ln)?.AsObject();
                string fn = (string?)o?["FileName"] ?? "";
                if (fn == "M_DesignV") { kept.Add(ln); continue; }
                string h = (string?)o?["ContentHash"] ?? "";
                if (fn == "M_NativeDataV" &&
                    File.Exists(Path.Combine(served, "NativeData", $"NativeDataV_{h}.bytes"))) { kept.Add(ln); continue; }
                if (fn == "M_Design_PatchV" &&
                    File.Exists(Path.Combine(served, $"Design_PatchV_{h}.bytes"))) { kept.Add(ln); continue; }
            }
            catch { }
        }
        File.WriteAllText(manPath, string.Join("\n", kept), new UTF8Encoding(false));

        // 清理旧索引与不再引用的容器（根目录 + cn 子目录）
        foreach (var f in Directory.GetFiles(served))
        {
            string n = Path.GetFileName(f);
            if (n.Equals("M_Design_ArchiveV.bytes", StringComparison.OrdinalIgnoreCase)) continue;
            if (n.StartsWith("DesignV_", StringComparison.OrdinalIgnoreCase))
            {
                if (!n.Equals($"DesignV_{idxMd5}.bytes", StringComparison.OrdinalIgnoreCase)) TryDelete(f);
                continue;
            }
            if (n.StartsWith("Design_PatchV_", StringComparison.OrdinalIgnoreCase)) continue;
            if (n.EndsWith(".bytes", StringComparison.OrdinalIgnoreCase) &&
                DesignData.IsMd5Name(n[..^6]) && !keep.Contains(n))
                TryDelete(f);
        }
        string servedCn = Path.Combine(served, "cn");
        if (Directory.Exists(servedCn))
        {
            foreach (var f in Directory.GetFiles(servedCn, "*.bytes"))
            {
                string n = Path.GetFileName(f);
                if (n.Length > 6 && DesignData.IsMd5Name(n[..^6]) && !keep.Contains(Path.Combine("cn", n)))
                    TryDelete(f);
            }
        }
        string servedNd = Path.Combine(served, "NativeData");
        if (Directory.Exists(servedNd))
        {
            foreach (var f in Directory.GetFiles(servedNd, "*.bytes"))
            {
                string n = Path.GetFileName(f);
                if ((n.EndsWith("_cache.bytes", StringComparison.OrdinalIgnoreCase) ||
                     n.EndsWith("_tmp.bytes", StringComparison.OrdinalIgnoreCase)) && !keep.Contains(Path.Combine("NativeData", n)))
                    TryDelete(f);
            }
        }

        return $"生成完成：索引 {idxMd5[..8]}…（{idxLen} B）· 容器 {nContainer} 个（cn {nCn} 个）· NativeData {nNative} 个 · 清单 {kept.Count} 行";
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { }
    }

    // ---------------- 服务端配置 ----------------

    public static string ApplyServer(string serverDir, int port)
    {
        serverDir = GamePath.Normalize(serverDir);
        string hotfixJson = Path.Combine(serverDir, "Config", "Hotfix.json");
        string cfgJson = Path.Combine(serverDir, "Config.json");
        if (!File.Exists(hotfixJson)) throw new FileNotFoundException("找不到 " + hotfixJson);
        if (!File.Exists(cfgJson)) throw new FileNotFoundException("找不到 " + cfgJson);

        string url = $"http://127.0.0.1:{port}/design";
        string ts = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        File.Copy(hotfixJson, hotfixJson + ".bak-" + ts, true);
        File.Copy(cfgJson, cfgJson + ".bak-" + ts, true);

        var hj = JsonNode.Parse(File.ReadAllText(hotfixJson))?.AsObject()
                 ?? throw new InvalidDataException("Hotfix.json 不是 JSON 对象");
        var hd = hj["HotfixData"]?.AsObject()
                 ?? throw new InvalidDataException("Hotfix.json 没有 HotfixData");
        string? key = hd.Select(kv => kv.Key).FirstOrDefault(k => k.StartsWith("CNPRODWin", StringComparison.OrdinalIgnoreCase))
                      ?? hd.Select(kv => kv.Key).FirstOrDefault(k => k.Contains("Win", StringComparison.OrdinalIgnoreCase));
        if (key == null)
            throw new InvalidDataException("HotfixData 里没有 Windows 区域：" + string.Join(",", hd.Select(kv => kv.Key)));
        var reg = hd[key]?.AsObject() ?? throw new InvalidDataException($"HotfixData.{key} 不是对象");
        string old = (string?)reg["ExResourceUrl"] ?? "";
        reg["ExResourceUrl"] = url;
        File.WriteAllText(hotfixJson, hj.ToJsonString(JsonPretty), new UTF8Encoding(false));

        var cj = JsonNode.Parse(File.ReadAllText(cfgJson))?.AsObject()
                 ?? throw new InvalidDataException("Config.json 不是 JSON 对象");
        var hs = cj["HttpServer"]?.AsObject()
                 ?? throw new InvalidDataException("Config.json 没有 HttpServer");
        hs["SendHotfix"] = true;
        hs["UseFetchRemoteHotfix"] = false;
        File.WriteAllText(cfgJson, cj.ToJsonString(JsonPretty), new UTF8Encoding(false));

        return $"已写入：{key}.ExResourceUrl → {url}（原 {old}）· SendHotfix=true · 重启服务端后生效 · 备份 .bak-{ts}";
    }

    public static string RestoreServer(string serverDir)
    {
        serverDir = GamePath.Normalize(serverDir);
        string cfgDir = Path.Combine(serverDir, "Config");
        string? hb = Directory.Exists(cfgDir)
            ? Directory.GetFiles(cfgDir, "Hotfix.json.bak-*").OrderByDescending(f => f, StringComparer.Ordinal).FirstOrDefault()
            : null;
        string? cb = Directory.Exists(serverDir)
            ? Directory.GetFiles(serverDir, "Config.json.bak-*").OrderByDescending(f => f, StringComparer.Ordinal).FirstOrDefault()
            : null;
        if (hb == null && cb == null) throw new FileNotFoundException("没有找到备份（*.bak-*）");
        var done = new List<string>();
        if (hb != null)
        {
            File.Copy(hb, Path.Combine(cfgDir, "Hotfix.json"), true);
            done.Add("Hotfix.json ← " + Path.GetFileName(hb));
        }
        if (cb != null)
        {
            File.Copy(cb, Path.Combine(serverDir, "Config.json"), true);
            done.Add("Config.json ← " + Path.GetFileName(cb));
        }
        return "已还原：" + string.Join("；", done) + " · 重启服务端后生效";
    }

    // ---------------- 状态检查 ----------------

    public static string InspectHotfix(string hotfixRoot, string? gameDir = null)
    {
        try
        {
            string served = ServedDir(hotfixRoot);
            if (!Directory.Exists(served)) return "热更目录不存在（先点「生成热更目录」）";
            string man = Path.Combine(served, "M_Design_ArchiveV.bytes");
            if (!File.Exists(man)) return "缺 M_Design_ArchiveV.bytes（先点「生成热更目录」）";
            string hash = "", size = "";
            foreach (var ln in File.ReadAllLines(man, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(ln)) continue;
                try
                {
                    var o = JsonNode.Parse(ln)?.AsObject();
                    if ((string?)o?["FileName"] == "M_DesignV")
                    {
                        hash = (string?)o["ContentHash"] ?? "";
                        size = o["FileSize"]?.ToString() ?? "";
                    }
                }
                catch { }
            }
            if (hash.Length == 0) return "清单里没有 M_DesignV 行";
            string idxFile = Path.Combine(served, $"DesignV_{hash}.bytes");
            if (!File.Exists(idxFile)) return $"清单指向的索引文件不在：DesignV_{hash}.bytes";
            int nBytes = Directory.GetFiles(served, "*.bytes", SearchOption.AllDirectories).Length;

            // 索引引用的容器是否都在热更目录（根或 cn 子目录）；缺了客户端就会 404
            string missing = "";
            if (!string.IsNullOrWhiteSpace(gameDir) && Directory.Exists(gameDir))
            {
                byte[] idx = File.ReadAllBytes(idxFile);
                var cands = new List<string>();
                var dd = new DesignData(gameDir);
                foreach (var (m, _) in dd.Containers()) cands.Add(m);
                string gcn = Path.Combine(gameDir, "cn");
                if (Directory.Exists(gcn))
                    foreach (var f in Directory.GetFiles(gcn, "*.bytes"))
                    {
                        string n = Path.GetFileNameWithoutExtension(f);
                        if (DesignData.IsMd5Name(n)) cands.Add(n);
                    }
                foreach (var m in cands)
                {
                    if (idx.AsSpan().IndexOf(Convert.FromHexString(m)) < 0) continue;
                    if (File.Exists(Path.Combine(served, m + ".bytes"))) continue;
                    if (File.Exists(Path.Combine(served, "cn", m + ".bytes"))) continue;
                    missing = m;
                    break;
                }
            }
            if (missing.Length > 0)
                return $"热更目录缺容器：{missing}…（索引引用但热更目录里没有，客户端会 404；重新点「生成热更目录」）";
            return $"热更目录就绪：索引 {hash[..8]}…（{size} B），{nBytes} 个 .bytes 文件";
        }
        catch (Exception ex)
        {
            return "检查热更目录失败：" + ex.Message;
        }
    }

    public static string InspectServer(string serverDir)
    {
        try
        {
            serverDir = GamePath.Normalize(serverDir);
            string hj = Path.Combine(serverDir, "Config", "Hotfix.json");
            string cj = Path.Combine(serverDir, "Config.json");
            if (!File.Exists(hj)) return "服务端目录下没有 Config/Hotfix.json：" + serverDir;
            var h = JsonNode.Parse(File.ReadAllText(hj))?.AsObject();
            var hd = h?["HotfixData"]?.AsObject();
            string? key = hd?.Select(kv => kv.Key).FirstOrDefault(k => k.StartsWith("CNPRODWin", StringComparison.OrdinalIgnoreCase));
            if (key == null) return "Hotfix.json 里没找到 CNPRODWin 区域";
            string ex = (string?)hd![key]!["ExResourceUrl"] ?? "";
            string extra = "";
            if (File.Exists(cj))
            {
                var c = JsonNode.Parse(File.ReadAllText(cj))?.AsObject();
                var hs = c?["HttpServer"]?.AsObject();
                if (hs != null)
                    extra = $" · SendHotfix={hs["SendHotfix"]} UseFetchRemoteHotfix={hs["UseFetchRemoteHotfix"]}";
            }
            return $"服务端 {key} ExResourceUrl = {ex}{extra}";
        }
        catch (Exception ex)
        {
            return "读取服务端配置失败：" + ex.Message;
        }
    }
}
