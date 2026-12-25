using System;
using System.IO;
using System.Text;

namespace HsrStudio.Core;

/// <summary>
/// 统一日志。写盘/还原失败必须留下现场，否则事后无从排查。
/// 主路径 exe 同目录；不可写时退到 %LOCALAPPDATA%\HSRStudio。
/// </summary>
public static class StudioLog
{
    private static readonly object Gate = new();
    private static string? _path;
    private static bool _resolved;

    /// <summary>当前实际使用的日志文件路径。</summary>
    public static string ActivePath
    {
        get
        {
            if (!_resolved) Resolve();
            return _path!;
        }
    }

    private static void Resolve()
    {
        _resolved = true;
        try
        {
            string primary = Path.Combine(AppContext.BaseDirectory, "studio-error.log");
            if (CanWrite(AppContext.BaseDirectory)) { _path = primary; return; }
        }
        catch { }

        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "HSRStudio");
            Directory.CreateDirectory(dir);
            _path = Path.Combine(dir, "studio-error.log");
        }
        catch
        {
            _path = Path.Combine(Path.GetTempPath(), "hsr-studio-error.log");
        }
    }

    private static bool CanWrite(string dir)
    {
        try
        {
            string probe = Path.Combine(dir, ".write-probe-" + Guid.NewGuid().ToString("N")[..6]);
            using (var fs = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1))
                fs.WriteByte(0);
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    public static void Info(string context, string message) => Write("INFO", context, message, null);
    public static void Warn(string context, string message) => Write("WARN", context, message, null);
    public static void Error(string context, Exception ex) => Write("ERROR", context, ex.Message, ex);
    public static void Error(string context, string message, Exception? ex = null)
        => Write("ERROR", context, message, ex);

    private static void Write(string level, string context, string message, Exception? ex)
    {
        try
        {
            var sb = new StringBuilder();
            sb.Append('[').Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append("] ");
            sb.Append('[').Append(level).Append("] [").Append(context).Append("] ");
            sb.AppendLine(message);
            if (ex != null)
            {
                sb.AppendLine(ex.GetType().FullName);
                sb.AppendLine(ex.StackTrace ?? "(无堆栈)");
                var inner = ex.InnerException;
                int depth = 0;
                while (inner != null && depth++ < 5)
                {
                    sb.AppendLine("--- inner ---");
                    sb.AppendLine(inner.GetType().FullName + ": " + inner.Message);
                    sb.AppendLine(inner.StackTrace ?? "(无堆栈)");
                    inner = inner.InnerException;
                }
            }
            sb.AppendLine();

            lock (Gate)
            {
                string path = ActivePath;
                try
                {
                    var fi = new FileInfo(path);
                    if (fi.Exists && fi.Length > 2 * 1024 * 1024)
                    {
                        string old = path + ".1";
                        File.Delete(old);
                        File.Move(path, old);
                    }
                }
                catch { }
                File.AppendAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
        }
        catch
        {
            // 日志本身失败不能再抛，否则会盖掉原始异常
        }
    }
}
