using System;
using System.Collections.Generic;

namespace HsrStudio.Core;

/// <summary>一条指令。0/1/16（CONST/VAR/STACK）带 1 字节操作数，占 2 字节；其余占 1 字节。</summary>
public sealed class Instr
{
    public byte Op { get; init; }
    public int Operand { get; init; } = -1;
    public int Offset { get; init; }            // opcode 绝对偏移
    public int OperandOffset { get; init; } = -1;
    public bool HasOperand => Op == 0 || Op == 1 || Op == 16;
    public int Length => HasOperand ? 2 : 1;
}

public sealed class DynamicFloat
{
    public long Start { get; init; }
    public long End { get; set; }
    public bool IsDynamic { get; init; }
    public List<byte> Ops { get; init; } = new();          // ops 区原始字节（含操作数）
    public List<double> Fixed { get; init; } = new();
    public List<long> FixedOffsets { get; init; } = new();
    public List<int> Hashes { get; init; } = new();
    public List<int> HashOffsets { get; init; } = new();
    public List<int> HashLengths { get; init; } = new();
    public List<Instr> Instrs { get; init; } = new();
    public int MarkerOffset { get; set; } = -1;
    public int OpsOffset { get; set; } = -1;
    public int OpsLength { get; set; }

    public static readonly Dictionary<int, string> OpNames = new()
    {
        [0] = "CONST", [1] = "VAR", [16] = "STACK",
        [2] = "+", [3] = "-", [4] = "*", [5] = "/", [6] = "%",
        [7] = "==", [8] = "!=", [9] = "<", [10] = ">", [11] = "<=", [12] = ">=",
        [13] = "?:", [14] = "NEG", [15] = "NOT", [17] = "RET"
    };

    public static string OpName(byte op) => OpNames.TryGetValue(op, out var n) ? n : "?" + op;

    /// <summary>同组（可互换）的操作码。加载类 0/1/16、二元 2..12、三元 13、一元 14/15、结尾 17。</summary>
    public static byte[] SameGroupOps(byte op)
    {
        if (op == 0 || op == 1 || op == 16) return new byte[] { 0, 1, 16 };
        if (op >= 2 && op <= 12) return new byte[] { 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };
        if (op == 13) return new byte[] { 13 };
        if (op == 14 || op == 15) return new byte[] { 14, 15 };
        return new byte[] { op };
    }

    public string Render()
    {
        var parts = new List<string>();
        foreach (byte b in Ops) parts.Add(OpNames.TryGetValue(b, out var n) ? n : "?" + b);
        var fx = new List<string>();
        foreach (double v in Fixed) fx.Add(v.ToString("0.####"));
        var hs = new List<string>();
        foreach (int h in Hashes) hs.Add(h.ToString());
        return $"ops=[{string.Join(",", parts)}] fixed=[{string.Join(",", fx)}] vars=[{string.Join(",", hs)}]";
    }

    public string Disasm()
    {
        var parts = new List<string>(Instrs.Count);
        foreach (var ins in Instrs)
            parts.Add(ins.HasOperand ? $"{OpName(ins.Op)} {ins.Operand}" : OpName(ins.Op));
        return string.Join("; ", parts);
    }

    /// <summary>按栈规则把指令序列渲染成公式。解析失败时退回 Disasm。</summary>
    public string RenderFormula(Func<int, string>? varName = null)
    {
        try
        {
            var st = new List<string>();
            foreach (var ins in Instrs)
            {
                switch (ins.Op)
                {
                    case 0: st.Add(ins.Operand >= 0 && ins.Operand < Fixed.Count ? Fixed[ins.Operand].ToString("0.####") : "?"); break;
                    case 1:
                        {
                            int h = ins.Operand >= 0 && ins.Operand < Hashes.Count ? Hashes[ins.Operand] : 0;
                            string nm = varName?.Invoke(h) ?? "";
                            st.Add(nm.Length > 0 ? nm : "#" + h);
                            break;
                        }
                    case 16: st.Add("STACK[" + ins.Operand + "]"); break;
                    case 14: st.Add("(-" + Pop(st) + ")"); break;
                    case 15: st.Add("(!" + Pop(st) + ")"); break;
                    case 13:
                        {
                            string f = Pop(st), t = Pop(st), c = Pop(st);
                            st.Add($"({c} ? {t} : {f})");
                            break;
                        }
                    case 17: break;
                    default:
                        {
                            string b = Pop(st), a = Pop(st);
                            st.Add($"({a} {OpName(ins.Op)} {b})");
                            break;
                        }
                }
            }
            return st.Count > 0 ? st[^1] : Disasm();
        }
        catch { return Disasm(); }
    }

    private static string Pop(List<string> st)
    {
        if (st.Count == 0) throw new InvalidOperationException();
        string v = st[^1];
        st.RemoveAt(st.Count - 1);
        return v;
    }

    /// <summary>解一个 DynamicFloat（宽松模式，保持旧行为），返回解析到的结束位置。</summary>
    public static DynamicFloat? Read(byte[] d, long o, out long end)
    {
        end = o;
        if (o < 0 || o >= d.Length) return null;
        int p = (int)o;
        byte isd = d[p++];
        var res = new DynamicFloat { Start = o, IsDynamic = isd != 0, MarkerOffset = (int)o };

        if (isd == 0)
        {
            try
            {
                double v = FixPoint.Decode(d, p, out int ln);
                res.Fixed.Add(v);
                res.FixedOffsets.Add(p);
                p += ln;
            }
            catch { return null; }
            end = p;
            res.End = p;
            return res;
        }
        if (isd != 1) return null;

        try
        {
            int opn = d[p++];
            if (p + opn > d.Length) return null;
            res.OpsOffset = p;
            res.OpsLength = opn;
            for (int i = 0; i < opn; i++) res.Ops.Add(d[p + i]);
            res.Instrs.AddRange(ParseInstrs(d, res.OpsOffset, opn, out _));
            p += opn;

            int fcn = d[p++];
            for (int i = 0; i < fcn; i++)
            {
                res.FixedOffsets.Add(p);
                double v = FixPoint.Decode(d, p, out int ln);
                res.Fixed.Add(v);
                p += ln;
            }

            int hcn = d[p++];
            for (int i = 0; i < hcn; i++)
            {
                int st = p;
                ulong raw = 0; int shift = 0;
                while (true)
                {
                    byte b = d[p++];
                    raw |= (ulong)(b & 0x7F) << shift;
                    if ((b & 0x80) == 0) break;
                    shift += 7;
                    if (shift > 70) return null;
                }
                long v = (long)(raw >> 1) ^ -(long)(raw & 1);
                res.Hashes.Add((int)v);
                res.HashOffsets.Add(st);
                res.HashLengths.Add(p - st);
            }
        }
        catch { return null; }

        end = p;
        res.End = p;
        return res;
    }

    /// <summary>
    /// 严格解析：结构完整、opcode ≤ 17、操作数不越界、栈深全程合法、17 在末位且结束时栈深 == 1。
    /// </summary>
    public static bool TryParse(byte[] d, long o, out DynamicFloat? df, out long end, long limit = -1)
    {
        df = null;
        end = o;
        int lim = limit > 0 ? (int)Math.Min(limit, d.Length) : d.Length;
        if (o < 0 || o >= lim) return false;
        int p = (int)o;
        if (d[p++] != 1) return false;
        if (p >= lim) return false;

        var res = new DynamicFloat { Start = o, IsDynamic = true, MarkerOffset = (int)o };
        try
        {
            int opn = d[p++];
            if (p + opn > lim) return false;
            res.OpsOffset = p;
            res.OpsLength = opn;
            for (int i = 0; i < opn; i++) res.Ops.Add(d[p + i]);
            var instrs = ParseInstrs(d, res.OpsOffset, opn, out bool consumedAll);
            if (!consumedAll || instrs.Count == 0) return false;
            res.Instrs.AddRange(instrs);
            p += opn;

            if (p >= lim) return false;
            int fcn = d[p++];
            for (int i = 0; i < fcn; i++)
            {
                if (p >= lim) return false;
                res.FixedOffsets.Add(p);
                double v = FixPoint.Decode(d, p, out int ln);
                if (ln <= 0 || p + ln > lim) return false;
                res.Fixed.Add(v);
                p += ln;
            }

            if (p >= lim) return false;
            int hcn = d[p++];
            for (int i = 0; i < hcn; i++)
            {
                int st = p;
                ulong raw = 0; int shift = 0;
                while (true)
                {
                    if (p >= lim) return false;
                    byte b = d[p++];
                    raw |= (ulong)(b & 0x7F) << shift;
                    if ((b & 0x80) == 0) break;
                    shift += 7;
                    if (shift > 35) return false;
                }
                long v = (long)(raw >> 1) ^ -(long)(raw & 1);
                if (v < int.MinValue || v > int.MaxValue) return false;
                res.Hashes.Add((int)v);
                res.HashOffsets.Add(st);
                res.HashLengths.Add(p - st);
            }

            if (!ValidateStack(res.Instrs, res.Fixed.Count, res.Hashes.Count)) return false;
        }
        catch { return false; }

        end = p;
        res.End = p;
        df = res;
        return true;
    }

    /// <summary>解析 ops 区（opn 字节，含加载类操作数）。consumedAll=false 表示最后一条指令的操作数缺失。</summary>
    private static List<Instr> ParseInstrs(byte[] d, int opsOffset, int opn, out bool consumedAll)
    {
        consumedAll = true;
        var list = new List<Instr>();
        int p = opsOffset;
        int endOps = opsOffset + opn;
        while (p < endOps)
        {
            byte op = d[p];
            if (op == 0 || op == 1 || op == 16)
            {
                if (p + 1 >= endOps) { consumedAll = false; break; }
                list.Add(new Instr { Op = op, Operand = d[p + 1], Offset = p, OperandOffset = p + 1 });
                p += 2;
            }
            else
            {
                list.Add(new Instr { Op = op, Offset = p });
                p++;
            }
        }
        return list;
    }

    private static bool ValidateStack(List<Instr> instrs, int fcn, int hcn)
    {
        if (instrs.Count == 0) return false;
        int depth = 0;
        for (int i = 0; i < instrs.Count; i++)
        {
            var ins = instrs[i];
            byte op = ins.Op;
            if (op > 17) return false;
            switch (op)
            {
                case 0:
                    if (ins.Operand < 0 || ins.Operand >= fcn) return false;
                    depth++;
                    break;
                case 1:
                    if (ins.Operand < 0 || ins.Operand >= hcn) return false;
                    depth++;
                    break;
                case 16:
                    if (ins.Operand < 0 || ins.Operand > 255) return false;
                    depth++;
                    break;
                case 17:
                    if (i != instrs.Count - 1) return false;
                    return depth == 1;
                case 14:
                case 15:
                    if (depth < 1) return false;
                    break;
                case 13:
                    if (depth < 3) return false;
                    depth -= 2;
                    break;
                default: // 2..12 二元
                    if (op < 2 || op > 12) return false;
                    if (depth < 2) return false;
                    depth -= 1;
                    break;
            }
        }
        return false; // 没有 17 收尾
    }

    // ---------------- 编码 ----------------

    public static byte[] ZigzagVarint(int value)
    {
        uint zz = (uint)((value << 1) ^ (value >> 31));
        var buf = new List<byte>(5);
        while (true)
        {
            byte x = (byte)(zz & 0x7F);
            zz >>= 7;
            if (zz != 0) buf.Add((byte)(x | 0x80));
            else { buf.Add(x); break; }
        }
        return buf.ToArray();
    }

    public static int DecodeZigzagInt(byte[] d, int o, out int length)
    {
        ulong raw = 0; int shift = 0; int n = 0;
        while (true)
        {
            if (o + n >= d.Length) throw new IndexOutOfRangeException("varint 越界");
            byte b = d[o + n];
            n++;
            raw |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) break;
            shift += 7;
            if (shift > 35) throw new FormatException("varint 过长");
        }
        long v = (long)(raw >> 1) ^ -(long)(raw & 1);
        length = n;
        return unchecked((int)v);
    }

    /// <summary>按指令表 + 常量表 + 哈希表编码出完整表达式字节（以 01 开头）。</summary>
    public static byte[] Encode(IReadOnlyList<Instr> instrs, IReadOnlyList<double> fixedVals, IReadOnlyList<int> hashes)
    {
        var ops = new List<byte>(instrs.Count * 2);
        foreach (var ins in instrs)
        {
            ops.Add(ins.Op);
            if (ins.Op == 0 || ins.Op == 1 || ins.Op == 16) ops.Add((byte)ins.Operand);
        }
        if (ops.Count > 255) throw new ArgumentException("指令区超过 255 字节");
        if (fixedVals.Count > 255) throw new ArgumentException("常量超过 255 个");
        if (hashes.Count > 255) throw new ArgumentException("变量引用超过 255 个");

        var buf = new List<byte>(ops.Count + 16) { 1, (byte)ops.Count };
        buf.AddRange(ops);
        buf.Add((byte)fixedVals.Count);
        foreach (double v in fixedVals) buf.AddRange(FixPoint.Encode(v));
        buf.Add((byte)hashes.Count);
        foreach (int h in hashes) buf.AddRange(ZigzagVarint(h));
        return buf.ToArray();
    }

    /// <summary>把一条指令换成另一 opcode，其余不变，编码出新表达式字节。</summary>
    public static byte[] EncodeWithOp(DynamicFloat df, int instrIndex, byte newOp, int newOperand)
    {
        var instrs = new List<Instr>(df.Instrs.Count);
        for (int i = 0; i < df.Instrs.Count; i++)
        {
            var src = df.Instrs[i];
            if (i == instrIndex)
                instrs.Add(new Instr { Op = newOp, Operand = (newOp == 0 || newOp == 1 || newOp == 16) ? newOperand : -1 });
            else
                instrs.Add(new Instr { Op = src.Op, Operand = src.Operand });
        }
        return Encode(instrs, df.Fixed, df.Hashes);
    }

    /// <summary>只替换常量 i 的值，编码出新表达式字节。</summary>
    public static byte[] EncodeWithConstant(DynamicFloat df, int index, double newValue)
    {
        var fx = new List<double>(df.Fixed);
        fx[index] = newValue;
        return Encode(df.Instrs, fx, df.Hashes);
    }

    /// <summary>只替换哈希 i 的值，编码出新表达式字节。</summary>
    public static byte[] EncodeWithHash(DynamicFloat df, int index, int newHash)
    {
        var hs = new List<int>(df.Hashes);
        hs[index] = newHash;
        return Encode(df.Instrs, df.Fixed, hs);
    }

    /// <summary>在 [from, to) 区间里盲扫所有合法表达式（ops 末位必须是 RET=17，opcode ≤ 17）。</summary>
    public static List<DynamicFloat> ScanRange(byte[] d, long from, long to)
    {
        var outp = new List<DynamicFloat>();
        long o = from;
        while (o < to)
        {
            var df = Read(d, o, out long end);
            bool good = df != null && df.IsDynamic && df.Ops.Count > 0
                        && df.Ops[^1] == 17 && AllOpsValid(df.Ops);
            if (good)
            {
                outp.Add(df!);
                o = end;
            }
            else o++;
        }
        return outp;
    }

    private static bool AllOpsValid(List<byte> ops)
    {
        foreach (byte b in ops) if (b > 17) return false;
        return true;
    }
}
