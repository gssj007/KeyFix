using System.IO;
using System.Text;

namespace KeyFix.App.Services;

/// <summary>
/// Small rotating log that never receives typed text, clipboard content or window titles.
/// </summary>
public sealed class AppLogger
{
    private const long MaxBytes = 512 * 1024;
    private readonly object _lock = new();

    public AppLogger(string logDirectory)
    {
        LogDirectory = logDirectory;
        LogPath = Path.Combine(logDirectory, "keyfix.log");
        try { Directory.CreateDirectory(logDirectory); }
        catch { /* logging is best effort */ }
    }

    public string LogDirectory { get; }
    public string LogPath { get; }

    public void Info(string message) => Write("INFO", message);
    public void Warn(string message) => Write("WARN", message);

    public void Error(string message, Exception? exception = null)
    {
        var text = exception is null
            ? message
            : $"{message} | {exception.GetType().Name}: {exception.Message}";
        Write("ERROR", text);
    }

    private void Write(string level, string message)
    {
        try
        {
            lock (_lock)
            {
                Directory.CreateDirectory(LogDirectory);
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > MaxBytes)
                {
                    string old = Path.ChangeExtension(LogPath, ".old.log");
                    File.Move(LogPath, old, true);
                }

                File.AppendAllText(
                    LogPath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {Sanitize(message)}{Environment.NewLine}",
                    Encoding.UTF8);
            }
        }
        catch
        {
            // Never let logging break input handling.
        }
    }

    private static string Sanitize(string message)
    {
        // Keep log lines short and single-line; callers never pass document content.
        var single = message.Replace("\r", " ").Replace("\n", " ");
        return single.Length <= 400 ? single : single[..400] + "…";
    }
}
