using System.Text;

namespace RomchicLauncher.Services;

public sealed class LauncherLogService
{
    private const int MaxBufferedLines = 5000;
    private readonly object _lock = new();
    private readonly List<string> _lines = new();
    private readonly string _logFilePath;

    public string LogFilePath => _logFilePath;

    public event Action<string>? LineAdded;
    public event Action? Cleared;

    public LauncherLogService(string baseDataDir)
    {
        var logsDir = Path.Combine(baseDataDir, "logs");
        Directory.CreateDirectory(logsDir);
        _logFilePath = Path.Combine(logsDir, "launcher-latest.log");
        TryWriteHeader();
    }

    public void Info(string source, string message) => WriteLine("INFO", source, message);

    public void Error(string source, string message) => WriteLine("ERROR", source, message);

    public void GameOutput(string line, bool isError = false)
    {
        if (string.IsNullOrEmpty(line)) return;
        WriteLine(isError ? "MC-ERR" : "MC", "Minecraft", line);
    }

    public string GetSnapshotText()
    {
        lock (_lock)
        {
            if (_lines.Count == 0) return string.Empty;
            var sb = new StringBuilder();
            foreach (var line in _lines)
            {
                sb.AppendLine(line);
            }
            return sb.ToString();
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _lines.Clear();
            try
            {
                File.WriteAllText(_logFilePath, string.Empty);
            }
            catch
            {
                // Ignore file access errors during clear
            }
        }

        Cleared?.Invoke();
    }

    private void WriteLine(string level, string source, string message)
    {
        var formatted = $"[{DateTime.Now:HH:mm:ss}] [{level}] [{source}] {message}";

        lock (_lock)
        {
            _lines.Add(formatted);
            if (_lines.Count > MaxBufferedLines)
            {
                _lines.RemoveRange(0, _lines.Count - MaxBufferedLines);
            }

            try
            {
                File.AppendAllText(_logFilePath, formatted + Environment.NewLine);
            }
            catch
            {
                // Keep in-memory logging working even if disk write fails
            }
        }

        LineAdded?.Invoke(formatted);
    }

    private void TryWriteHeader()
    {
        try
        {
            File.WriteAllText(
                _logFilePath,
                $"=== Romchic Launcher Log ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ==={Environment.NewLine}");
        }
        catch
        {
            // Ignore
        }
    }
}
