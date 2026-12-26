using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using RomchicLauncher.Models;
using RomchicLauncher.Services;

namespace RomchicLauncher;

public partial class MainWindow : Window
{
    private readonly GameLaunchService _launchService = new();
    private readonly ConfigService _configService;
    private readonly ModpackSyncService _syncService = new();
    private readonly SkinUploadService _skinService = new();
    private readonly LauncherLogService _logService;

    private LauncherConfig _config = new();
    private PackManifest? _manifest;
    private LogWindow? _logWindow;
    private bool _isBusy;
    private bool _isLoadingUi;

    private string CurrentInstanceId => GameLaunchService.NormalizeInstanceId(_config.SelectedInstance);
    private string CurrentInstanceDir => _launchService.GetInstanceDir(CurrentInstanceId);

    public MainWindow()
    {
        InitializeComponent();

        _configService = new ConfigService(_launchService.BaseDataDir);
        _logService = new LauncherLogService(_launchService.BaseDataDir);
        _launchService.LogService = _logService;

        var title = string.IsNullOrWhiteSpace(LauncherDefaults.Current.LauncherTitle)
            ? "ROMCHIC LAUNCHER"
            : LauncherDefaults.Current.LauncherTitle.Trim();
        LauncherTitleText.Text = title;
        Title = $"{title} [GUI]";
        PopulateInstancePresets();

        LoadConfigAndCachedManifest();
        _logService.Info("Launcher", $"GUI initialized. Instance: {CurrentInstanceDir}");

        Opened += (_, _) =>
        {
            if (_config.DebugMode)
            {
                OpenLogWindow();
            }
        };
        Closed += (_, _) => _logWindow?.Close();
    }

    private void LoadConfigAndCachedManifest()
    {
        _isLoadingUi = true;
        try
        {
            _config = _configService.LoadConfig();

            OnlineModeToggle.IsChecked = _config.OnlineMode;
            UsernameBox.Text = _config.OfflineUsername;
            LanUrlBox.Text = _config.LanBaseUrl;
            ServerIpBox.Text = _config.MinecraftServerIp;
            ServerPortBox.Text = (_config.MinecraftServerPort is >= 1 and <= 65535 ? _config.MinecraftServerPort : 25565).ToString();
            RamBox.Text = _config.RamMb.ToString();
            AutoConnectCheck.IsChecked = _config.AutoConnectOnLaunch;
            DebugModeCheck.IsChecked = _config.DebugMode;
            _config.SelectedInstance = GameLaunchService.NormalizeInstanceId(_config.SelectedInstance);
            McVersionBox.Text = _config.SelectedInstance;
            SyncInstanceSelectorFromVersion(_config.SelectedInstance);
            SyncLoaderBoxFromConfig(_config.SelectedInstance);
            UpdateInstanceUi();
            UpdateAuthUiState();
        }
        finally
        {
            _isLoadingUi = false;
        }

        if (!string.IsNullOrWhiteSpace(_config.CustomSkinLocalPath) && File.Exists(_config.CustomSkinLocalPath))
        {
            SetSkinPreviewFromFile(_config.CustomSkinLocalPath);
            SkinStatusText.Text = $"Custom PNG active: {Path.GetFileName(_config.CustomSkinLocalPath)}";
        }

        _manifest = _configService.LoadCachedManifest(CurrentInstanceId);
        if (_manifest != null)
        {
            RenderOptionalModsList();
        }
    }

    private void SetSkinPreviewFromFile(string filePath)
    {
        var bytes = File.ReadAllBytes(filePath);
        using var ms = new MemoryStream(bytes);
        SkinPreviewImage.Source = new Bitmap(ms);
    }

    private void SaveConfigFromUi()
    {
        _config.OnlineMode = OnlineModeToggle.IsChecked == true;
        _config.OfflineUsername = string.IsNullOrWhiteSpace(UsernameBox.Text) ? "Player" : UsernameBox.Text.Trim();
        _config.LanBaseUrl = string.IsNullOrWhiteSpace(LanUrlBox.Text) ? "http://192.168.1.50:8080" : LanUrlBox.Text.Trim();

        var rawServer = ServerIpBox.Text?.Trim() ?? "";
        if (rawServer.Contains(':'))
        {
            var parts = rawServer.Split(':', 2);
            _config.MinecraftServerIp = parts[0].Trim();
            if (int.TryParse(parts[1].Trim(), out var inlinePort) && inlinePort is >= 1 and <= 65535)
            {
                _config.MinecraftServerPort = inlinePort;
                ServerPortBox.Text = inlinePort.ToString();
            }
            ServerIpBox.Text = _config.MinecraftServerIp;
        }
        else
        {
            _config.MinecraftServerIp = rawServer;
            if (int.TryParse(ServerPortBox.Text?.Trim(), out var port) && port is >= 1 and <= 65535)
            {
                _config.MinecraftServerPort = port;
            }
            else
            {
                _config.MinecraftServerPort = 25565;
            }
        }

        _config.AutoConnectOnLaunch = AutoConnectCheck.IsChecked == true;
        _config.DebugMode = DebugModeCheck.IsChecked == true;

        var mcVer = GameLaunchService.NormalizeInstanceId(McVersionBox.Text);
        _config.SelectedInstance = mcVer;

        var loaderText = LoaderVersionBox.Text?.Trim();
        var loaderVal = string.IsNullOrWhiteSpace(loaderText) || loaderText.Equals("default", StringComparison.OrdinalIgnoreCase)
            ? null
            : loaderText;
        if (mcVer == "1.20.1") _config.CustomForgeVersion = loaderVal;
        else if (mcVer == "1.21.1") _config.CustomNeoForgeVersion = loaderVal;
        else _config.CustomLoaderVersion = loaderVal;

        if (int.TryParse(RamBox.Text, out var ram)) _config.RamMb = ram;

        _configService.SaveConfig(_config);
    }

    private void RenderOptionalModsList()
    {
        OptionalModsPanel.Children.Clear();
        if (_manifest == null || _manifest.OptionalMods.Count == 0)
        {
            OptionalModsPanel.Children.Add(new TextBlock
            {
                Text = "No optional client-side mods listed in manifest.json.",
                Foreground = Brushes.Gray,
                FontSize = 12
            });
            return;
        }

        foreach (var opt in _manifest.OptionalMods)
        {
            bool isEnabled = _config.OptionalModChoices.TryGetValue(opt.FileName, out var saved)
                ? saved
                : opt.DefaultEnabled;
            _config.OptionalModChoices[opt.FileName] = isEnabled;

            var cb = new CheckBox
            {
                IsChecked = isEnabled,
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = opt.DisplayName, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                        new TextBlock { Text = opt.Description, FontSize = 11, Foreground = Brushes.LightGray, TextWrapping = TextWrapping.Wrap }
                    }
                }
            };

            cb.IsCheckedChanged += (_, _) =>
            {
                _config.OptionalModChoices[opt.FileName] = cb.IsChecked == true;
                SaveConfigFromUi();
                if (_manifest != null)
                {
                    ModpackSyncService.ApplyOptionalModToggles(CurrentInstanceDir, _manifest, _config.OptionalModChoices);
                    StatusText.Text = $"Toggled {opt.DisplayName}: {(cb.IsChecked == true ? "Enabled" : "Disabled")}";
                }
            };

            OptionalModsPanel.Children.Add(cb);
        }
    }

    private void OnOnlineModeChanged(object? sender, RoutedEventArgs e) => UpdateAuthUiState();

    private void PopulateInstancePresets()
    {
        InstanceSelector.Items.Clear();
        foreach (var preset in LauncherDefaults.Current.Presets)
        {
            var label = string.IsNullOrWhiteSpace(preset.Name)
                ? $"{preset.McVersion} ({GameLaunchService.FormatLoaderLabel(preset.LoaderType, preset.LoaderVersion)})"
                : preset.Name;
            InstanceSelector.Items.Add(new ComboBoxItem { Content = label, Tag = preset.McVersion });
        }
        InstanceSelector.Items.Add(new ComboBoxItem { Content = "Custom Version", Tag = "custom" });
    }

    private void OnInstanceChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingUi) return;

        var selectedTag = (InstanceSelector.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        if (!string.IsNullOrWhiteSpace(selectedTag) && selectedTag != "custom")
        {
            _isLoadingUi = true;
            try
            {
                _config.SelectedInstance = selectedTag;
                McVersionBox.Text = selectedTag;
                SyncLoaderBoxFromConfig(selectedTag);
            }
            finally
            {
                _isLoadingUi = false;
            }
        }
        else
        {
            // Custom selected — focus the MC Version box so user can type any version
            McVersionBox.Focus();
            return;
        }

        SaveConfigFromUi();
        _manifest = _configService.LoadCachedManifest(CurrentInstanceId);
        UpdateInstanceUi();
        RenderOptionalModsList();
        _logService.Info("Launcher", $"Switched instance to {CurrentInstanceId} ({CurrentInstanceDir}).");
    }

    private void OnVersionEdited(object? sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;

        var mcVer = GameLaunchService.NormalizeInstanceId(McVersionBox.Text);
        _isLoadingUi = true;
        try
        {
            McVersionBox.Text = mcVer;
            SyncInstanceSelectorFromVersion(mcVer);
        }
        finally
        {
            _isLoadingUi = false;
        }

        SaveConfigFromUi();
        _manifest = _configService.LoadCachedManifest(CurrentInstanceId);
        UpdateInstanceUi();
        RenderOptionalModsList();
        var (loaderType, loaderVer) = GameLaunchService.ResolveLoader(_config, _manifest, CurrentInstanceId);
        _logService.Info("Launcher", $"Version updated to MC {CurrentInstanceId} ({GameLaunchService.FormatLoaderLabel(loaderType, loaderVer)}).");
    }

    private void SyncInstanceSelectorFromVersion(string mcVer)
    {
        for (int i = 0; i < InstanceSelector.Items.Count; i++)
        {
            if (InstanceSelector.Items[i] is ComboBoxItem item &&
                string.Equals(item.Tag?.ToString(), mcVer, StringComparison.OrdinalIgnoreCase))
            {
                InstanceSelector.SelectedIndex = i;
                return;
            }
        }
        InstanceSelector.SelectedIndex = InstanceSelector.Items.Count - 1;
    }

    private void SyncLoaderBoxFromConfig(string mcVer)
    {
        LoaderVersionBox.Text = mcVer switch
        {
            "1.20.1" => _config.CustomForgeVersion ?? "",
            "1.21.1" => _config.CustomNeoForgeVersion ?? "",
            _ => _config.CustomLoaderVersion ?? ""
        };
    }

    private void UpdateInstanceUi()
    {
        var id = CurrentInstanceId;
        var (loaderType, loaderVer) = GameLaunchService.ResolveLoader(_config, _manifest, id);
        var loaderLabel = GameLaunchService.FormatLoaderLabel(loaderType, loaderVer);
        InstancePathText.Text = $"Instance: {CurrentInstanceDir}";
        PlayButton.Content = $"PLAY {id}";
        StatusText.Text = $"Ready. First launch will automatically set up MC {id} ({loaderLabel}).";
    }

    private void OnDebugModeChanged(object? sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;
        SaveConfigFromUi();
        _logService.Info("Launcher", $"Debug Mode {(_config.DebugMode ? "enabled" : "disabled")}.");
        if (_config.DebugMode)
        {
            OpenLogWindow();
        }
    }

    private void OnOpenLogClick(object? sender, RoutedEventArgs e)
    {
        OpenLogWindow();
    }

    private void OpenLogWindow()
    {
        if (_logWindow == null)
        {
            _logWindow = new LogWindow(_logService);
            _logWindow.Closed += (_, _) => _logWindow = null;
            _logWindow.Show();
        }
        else
        {
            _logWindow.Activate();
        }
    }

    private void UpdateAuthUiState()
    {
        bool online = OnlineModeToggle.IsChecked == true;
        OfflinePanel.IsVisible = !online;
        OnlineHintText.IsVisible = online;
    }

    private async void OnInstallPackClick(object? sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        SetBusy(true);
        SaveConfigFromUi();
        if (_config.DebugMode) OpenLogWindow();

        try
        {
            var progress = new Progress<string>(msg =>
            {
                StatusText.Text = msg;
                _logService.Info("Sync", msg);
            });
            StatusText.Text = "Fetching manifest.json from LAN server...";
            _logService.Info("Sync", $"Fetching manifest.json from {_config.LanBaseUrl}");
            _manifest = await _syncService.FetchManifestAsync(_config.LanBaseUrl);
            _configService.SaveCachedManifest(_manifest, CurrentInstanceId);

            RenderOptionalModsList();
            await _syncService.SyncAsync(_config.LanBaseUrl, CurrentInstanceDir, _manifest, _config.OptionalModChoices, progress);
            SaveConfigFromUi();

            LaunchProgress.Value = 100;
            var doneMsg = $"Synced '{_manifest.PackName}' ({_manifest.RequiredMods.Count} required, {_manifest.OptionalMods.Count} optional mods).";
            StatusText.Text = doneMsg;
            _logService.Info("Sync", doneMsg);
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Sync failed: {ex.Message}";
            _logService.Error("Sync", ex.ToString());
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnUploadSkinClick(object? sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        SaveConfigFromUi();

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select 64x64 Minecraft Skin PNG",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("PNG Image") { Patterns = new[] { "*.png" } }
            }
        });

        if (files.Count == 0) return;
        var localPath = files[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(localPath)) return;

        SetBusy(true);
        try
        {
            StatusText.Text = "Uploading skin PNG to LAN server...";
            await _skinService.UploadSkinAsync(_config.LanBaseUrl, _config.OfflineUsername, localPath);

            var cachedSkin = Path.Combine(_launchService.BaseDataDir, "custom_skin.png");
            File.Copy(localPath, cachedSkin, overwrite: true);
            _config.CustomSkinLocalPath = cachedSkin;
            SaveConfigFromUi();

            SetSkinPreviewFromFile(cachedSkin);
            SkinStatusText.Text = $"Uploaded custom skin for '{_config.OfflineUsername}'!";
            StatusText.Text = "Custom skin uploaded. Rejoin the server to apply.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Skin upload error: {ex.Message}";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnResetSkinClick(object? sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        SaveConfigFromUi();
        SetBusy(true);

        try
        {
            await _skinService.DeleteCustomSkinAsync(_config.LanBaseUrl, _config.OfflineUsername);
            _config.CustomSkinLocalPath = null;
            SaveConfigFromUi();

            SkinPreviewImage.Source = null;
            SkinStatusText.Text = "Default: Auto-loads Mojang skin by username";
            StatusText.Text = "Custom skin cleared; server will use Mojang username skin.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Reset failed: {ex.Message}";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnPlayClick(object? sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        SetBusy(true);
        SaveConfigFromUi();
        if (_config.DebugMode) OpenLogWindow();

        try
        {
            var status = new Progress<string>(msg =>
            {
                StatusText.Text = msg;
                if (!msg.StartsWith('['))
                {
                    _logService.Info("Play", msg);
                }
            });
            var pct = new Progress<double>(val => LaunchProgress.Value = val);

            // Auto-sync modpack before launch if reachable on LAN
            try
            {
                _logService.Info("Sync", $"Checking modpack manifest at {_config.LanBaseUrl}");
                _manifest = await _syncService.FetchManifestAsync(_config.LanBaseUrl);
                _configService.SaveCachedManifest(_manifest, CurrentInstanceId);
                RenderOptionalModsList();
                await _syncService.SyncAsync(_config.LanBaseUrl, CurrentInstanceDir, _manifest, _config.OptionalModChoices, status);
                SaveConfigFromUi();
            }
            catch (Exception syncEx)
            {
                _logService.Error("Sync", $"Auto-sync skipped/failed: {syncEx.Message}");
                if (_manifest != null)
                {
                    ModpackSyncService.ApplyOptionalModToggles(CurrentInstanceDir, _manifest, _config.OptionalModChoices);
                }
            }

            var session = await _launchService.AuthenticateAsync(_config, status);
            var instanceId = CurrentInstanceId;
            var (loaderType, loaderVer) = GameLaunchService.ResolveLoader(_config, _manifest, instanceId);
            var loaderLabel = GameLaunchService.FormatLoaderLabel(loaderType, loaderVer);

            await _launchService.PrepareAndLaunchAsync(_config, session, loaderVer, status, pct, loaderType);

            LaunchProgress.Value = 100;
            var launchedMsg = $"Launched Minecraft {instanceId} ({loaderLabel}) as {session.Username}!";
            StatusText.Text = launchedMsg;
            _logService.Info("Play", launchedMsg);
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Launch failed: {ex.Message}";
            _logService.Error("Play", ex.ToString());
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        _isBusy = busy;
        PlayButton.IsEnabled = !busy;
        InstallPackButton.IsEnabled = !busy;
    }
}
