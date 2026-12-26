using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using RomchicLauncher.Services;

namespace RomchicLauncher;

public partial class LogWindow : Window
{
    private readonly LauncherLogService _logService;

    public LogWindow() : this(new LauncherLogService(Path.GetTempPath()))
    {
    }

    public LogWindow(LauncherLogService logService)
    {
        InitializeComponent();
        _logService = logService;

        LogFilePathText.Text = $"File: {_logService.LogFilePath}";
        LogTextBox.Text = _logService.GetSnapshotText();
        ScrollToEndIfEnabled();

        _logService.LineAdded += OnLineAdded;
        _logService.Cleared += OnLogCleared;
        Closed += OnWindowClosed;
    }

    private void OnLineAdded(string line)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var current = LogTextBox.Text ?? string.Empty;
            LogTextBox.Text = string.IsNullOrEmpty(current)
                ? line + Environment.NewLine
                : current + line + Environment.NewLine;

            ScrollToEndIfEnabled();
        });
    }

    private void OnLogCleared()
    {
        Dispatcher.UIThread.Post(() =>
        {
            LogTextBox.Text = string.Empty;
        });
    }

    private void ScrollToEndIfEnabled()
    {
        if (AutoScrollCheck.IsChecked == true && !string.IsNullOrEmpty(LogTextBox.Text))
        {
            LogTextBox.CaretIndex = LogTextBox.Text.Length;
        }
    }

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard != null)
        {
            await clipboard.SetTextAsync(LogTextBox.Text ?? string.Empty);
        }
    }

    private void OnClearClick(object? sender, RoutedEventArgs e)
    {
        _logService.Clear();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _logService.LineAdded -= OnLineAdded;
        _logService.Cleared -= OnLogCleared;
    }
}
