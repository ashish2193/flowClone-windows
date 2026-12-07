using System.Text;

namespace FlowClone.Diagnostics;

/// <summary>
/// Minimal rolling text log. Only operational metadata is written; audio, prompts,
/// transcripts, API keys and request bodies must never be passed here.
/// </summary>
public static class SafeLog
{
    private static readonly object Gate = new();
    private const long MaxFileBytes = 512 * 1024;

    public static bool Enabled { get; set; } = true;

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? exception = null)
    {
        var suffix = exception is null
            ? string.Empty
            : $" ({exception.GetType().Name}: {Sanitizer.Redact(exception.Message)})";
        Write("ERROR", message + suffix);
    }

    private static void Write(string level, string message)
    {
        if (!Enabled)
        {
            return;
        }

        try
        {
            lock (Gate)
            {
                AppPaths.EnsureCreated();
                var file = Path.Combine(AppPaths.LogDir, "flowclone.log");
                RotateIfNeeded(file);

                var line = new StringBuilder(160)
                    .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"))
                    .Append(' ').Append(level).Append(' ')
                    .Append(Sanitizer.Redact(message))
                    .AppendLine()
                    .ToString();

                File.AppendAllText(file, line, Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never break dictation.
        }
    }

    private static void RotateIfNeeded(string file)
    {
        var info = new FileInfo(file);
        if (!info.Exists || info.Length < MaxFileBytes)
        {
            return;
        }

        var previous = file + ".1";
        if (File.Exists(previous))
        {
            File.Delete(previous);
        }

        File.Move(file, previous);
    }
}
