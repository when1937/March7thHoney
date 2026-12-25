using System;
using System.Collections.Generic;

namespace HsrStudio.Core;

/// <summary>
/// 游戏里的定点数：signed varint（zigzag）× 2^-33。
/// 与 Python 端 hsrmod.encode_fixpoint / decode_fixpoint 完全一致。
/// </summary>
public static class FixPoint
{
    public const double Scale = 8589934592.0;   // 2^33

    public static double Decode(byte[] d, int o, out int length)
    {
        ulong result = 0;
        int shift = 0, n = 0;
        while (true)
        {
            if (o + n >= d.Length) throw new IndexOutOfRangeException("varint 越界");
            byte x = d[o + n];
            n++;
            result |= (ulong)(x & 0x7F) << shift;
            if ((x & 0x80) == 0) break;
            shift += 7;
            if (shift > 70) throw new FormatException("varint 过长");
        }
        long raw = (long)(result >> 1) ^ -(long)(result & 1);
        length = n;
        return raw / Scale;
    }

    public static double Decode(byte[] d, int o)
        => Decode(d, o, out _);

    public static byte[] Encode(double value)
    {
        long raw = (long)Math.Round(value * Scale);   // 与 Python round 同为银行家舍入
        // 必须用无符号移位：raw 超过 2^62 时 (raw<<1) 会溢出成负数，有符号右移永远到不了 0 → 死循环 OOM
        ulong zz = ((ulong)raw << 1) ^ (ulong)(raw >> 63);
        var buf = new List<byte>(8);
        while (true)
        {
            byte x = (byte)(zz & 0x7F);
            zz >>= 7;
            if (zz != 0) buf.Add((byte)(x | 0x80));
            else { buf.Add(x); break; }
        }
        return buf.ToArray();
    }

    /// <summary>把整数按 LEB128 编码（PointID / AvatarID 用）。</summary>
    public static byte[] Varint(long value)
    {
        ulong v = (ulong)value;
        var buf = new List<byte>(8);
        while (true)
        {
            byte x = (byte)(v & 0x7F);
            v >>= 7;
            if (v != 0) buf.Add((byte)(x | 0x80));
            else { buf.Add(x); break; }
        }
        return buf.ToArray();
    }
}
