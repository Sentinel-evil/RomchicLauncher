using RomchicLauncher.Models;
using RomchicLauncher.Services;

namespace RomchicLauncher.Terminal;

public sealed class TerminalUi
{
    private readonly GameLaunchService _launchService;
    private readonly ConfigService _configService;
    private readonly ModpackSyncService _syncService;
    private readonly SkinUploadService _skinService;
    private readonly LauncherLogService _logService;

    private LauncherConfig _config;
    private PackManifest? _manifest;
    private string _lastStatus = "Ready. Type 'play' to sync & launch MC 1.21.1 NeoForge.";
    private ConsoleColor _lastStatusColor = ConsoleColor.Gray;

    private string CurrentInstanceId => GameLaunchService.NormalizeInstanceId(_config.SelectedInstance);
    private string CurrentInstanceDir => _launchService.GetInstanceDir(CurrentInstanceId);

    public TerminalUi(
        GameLaunchService launchService,
        ConfigService configService,
        ModpackSyncService syncService,
        SkinUploadService skinService)
    {
        _launchService = launchService;
        _configService = configService;
        _syncService = syncService;
        _skinService = skinService;
        _logService = new LauncherLogService(_launchService.BaseDataDir);
        _launchService.LogService = _logService;

        _config = _configService.LoadConfig();
        _manifest = _configService.LoadCachedManifest(CurrentInstanceId);
        _logService.Info("Terminal", "Terminal UI initialized.");
    }

    public async Task<bool> RunInteractiveAsync()
    {
        Console.Title = "Romchic Launcher [Terminal] — MC 1.21.1 NeoForge";

        // Auto-fetch manifest on startup if LAN server is reachable
        await TryRefreshManifestSilentlyAsync();

        while (true)
        {
            RenderDashboard();
            WriteColored("romchic> ", ConsoleColor.Green);

            var line = Console.ReadLine();
            if (line == null) return false;

            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed)) continue;

            // Shorthand: typing a number toggles that optional mod directly
            if (int.TryParse(trimmed, out int quickModIndex))
            {
                ToggleOptionalMod(quickModIndex);
                continue;
            }

            var parts = trimmed.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            var cmd = parts[0].ToLowerInvariant();
            var arg = parts.Length > 1 ? parts[1].Trim() : "";

            switch (cmd)
            {
                case "play":
                case "p":
                case "start":
                    await ExecutePlayAsync();
                    break;

                case "sync":
                case "s":
                case "install":
                    await ExecuteSyncAsync();
                    break;

                case "toggle":
                case "t":
                case "mod":
                    if (int.TryParse(arg, out int idx))
                        ToggleOptionalMod(idx);
                    else
                        SetStatus("Usage: toggle <number>  (or just type the mod number)", ConsoleColor.Yellow);
                    break;

                case "user":
                case "u":
                case "name":
                    if (string.IsNullOrWhiteSpace(arg))
                    {
                        SetStatus("Usage: user <MinecraftUsername>", ConsoleColor.Yellow);
                    }
                    else
                    {
                        _config.OfflineUsername = arg;
                        _configService.SaveConfig(_config);
                        SetStatus($"Offline username set to '{_config.OfflineUsername}'.", ConsoleColor.Cyan);
                    }
                    break;

                case "mode":
                    if (arg.Equals("online", StringComparison.OrdinalIgnoreCase) || arg.Equals("on", StringComparison.OrdinalIgnoreCase))
                    {
                        _config.OnlineMode = true;
                        _configService.SaveConfig(_config);
                        SetStatus("Switched to ONLINE mode (Microsoft Account).", ConsoleColor.Cyan);
                    }
                    else if (arg.Equals("offline", StringComparison.OrdinalIgnoreCase) || arg.Equals("off", StringComparison.OrdinalIgnoreCase))
                    {
                        _config.OnlineMode = false;
                        _configService.SaveConfig(_config);
                        SetStatus("Switched to OFFLINE mode.", ConsoleColor.Cyan);
                    }
                    else
                    {
                        SetStatus("Usage: mode <offline|online>", ConsoleColor.Yellow);
                    }
                    break;

                case "skin":
                    await HandleSkinCommandAsync(arg);
                    break;

                case "lan":
                    if (string.IsNullOrWhiteSpace(arg))
                        SetStatus("Usage: lan http://192.168.x.x:8080", ConsoleColor.Yellow);
                    else
                    {
                        _config.LanBaseUrl = arg;
                        _configService.SaveConfig(_config);
                        SetStatus($"LAN Modpack URL set to '{_config.LanBaseUrl}'.", ConsoleColor.Cyan);
                    }
                    break;

                case "server":
                    if (string.IsNullOrWhiteSpace(arg))
                        SetStatus("Usage: server <ip[:port]>  (e.g. server 192.168.1.50:25565)", ConsoleColor.Yellow);
                    else
                    {
                        var hp = arg.Split(':', 2);
                        _config.MinecraftServerIp = hp[0].Trim();
                        if (hp.Length > 1)
                        {
                            if (int.TryParse(hp[1].Trim(), out int port) && port is >= 1 and <= 65535)
                            {
                                _config.MinecraftServerPort = port;
                            }
                            else
                            {
                                SetStatus("Invalid port. Must be a number between 1 and 65535.", ConsoleColor.Yellow);
                                break;
                            }
                        }
                        _configService.SaveConfig(_config);
                        SetStatus($"Server set to {_config.MinecraftServerIp}:{_config.MinecraftServerPort}.", ConsoleColor.Cyan);
                    }
                    break;

                case "port":
                    if (int.TryParse(arg, out int serverPort) && serverPort is >= 1 and <= 65535)
                    {
                        _config.MinecraftServerPort = serverPort;
                        _configService.SaveConfig(_config);
                        SetStatus($"Server port set to {_config.MinecraftServerPort} ({_config.MinecraftServerIp}:{_config.MinecraftServerPort}).", ConsoleColor.Cyan);
                    }
                    else
                    {
                        SetStatus("Usage: port <1-65535>  (e.g. port 25565)", ConsoleColor.Yellow);
                    }
                    break;

                case "ram":
                    if (int.TryParse(arg, out int mb) && mb >= 2048)
                    {
                        _config.RamMb = mb;
                        _configService.SaveConfig(_config);
                        SetStatus($"Max RAM set to {_config.RamMb} MB.", ConsoleColor.Cyan);
                    }
                    else
                    {
                        SetStatus("Usage: ram <megabytes>  (minimum 2048, e.g. ram 4096)", ConsoleColor.Yellow);
                    }
                    break;

                case "autoconnect":
                    _config.AutoConnectOnLaunch = !_config.AutoConnectOnLaunch;
                    _configService.SaveConfig(_config);
                    SetStatus($"Auto-connect on launch: {(_config.AutoConnectOnLaunch ? "ON" : "OFF")}", ConsoleColor.Cyan);
                    break;

                case "debug":
                    _config.DebugMode = !_config.DebugMode;
                    _configService.SaveConfig(_config);
                    _logService.Info("Terminal", $"Debug Mode {(_config.DebugMode ? "ON" : "OFF")}.");
                    SetStatus($"Debug Mode: {(_config.DebugMode ? "ON" : "OFF")} | Log: {_logService.LogFilePath}", ConsoleColor.Cyan);
                    break;

                case "instance":
                case "ver":
                case "version":
                case "v":
                    if (string.IsNullOrWhiteSpace(arg))
                    {
                        var presets = LauncherDefaults.Current.Presets;
                        int presetIdx = presets.FindIndex(p => string.Equals(p.McVersion, CurrentInstanceId, StringComparison.OrdinalIgnoreCase));
                        var nextPreset = presets[(presetIdx + 1) % presets.Count];
                        _config.SelectedInstance = nextPreset.McVersion;
                        _configService.SaveConfig(_config);
                        _manifest = _configService.LoadCachedManifest(CurrentInstanceId);
                        var (lt, lv) = GameLaunchService.ResolveLoader(_config, _manifest, CurrentInstanceId);
                        SetStatus($"Switched to MC {CurrentInstanceId} ({GameLaunchService.FormatLoaderLabel(lt, lv)}). Tip: use 'version <mc>' for any version.", ConsoleColor.Cyan);
                    }
                    else
                    {
                        _config.SelectedInstance = GameLaunchService.NormalizeInstanceId(arg);
                        _configService.SaveConfig(_config);
                        _manifest = _configService.LoadCachedManifest(CurrentInstanceId);
                        var (lt, lv) = GameLaunchService.ResolveLoader(_config, _manifest, CurrentInstanceId);
                        SetStatus($"Version set to MC {CurrentInstanceId} ({GameLaunchService.FormatLoaderLabel(lt, lv)}).", ConsoleColor.Cyan);
                    }
                    break;

                case "loader":
                    if (string.IsNullOrWhiteSpace(arg))
                    {
                        var (lt, lv) = GameLaunchService.ResolveLoader(_config, _manifest, CurrentInstanceId);
                        SetStatus($"Current loader: {GameLaunchService.FormatLoaderLabel(lt, lv)}. Usage: loader <version|vanilla|default>", ConsoleColor.Yellow);
                    }
                    else
                    {
                        var val = arg.Equals("default", StringComparison.OrdinalIgnoreCase) ? null : arg.Trim();
                        var id = CurrentInstanceId;
                        if (id == "1.20.1") _config.CustomForgeVersion = val;
                        else if (id == "1.21.1") _config.CustomNeoForgeVersion = val;
                        else _config.CustomLoaderVersion = val;

                        _configService.SaveConfig(_config);
                        var (lt, lv) = GameLaunchService.ResolveLoader(_config, _manifest, id);
                        SetStatus($"Loader for MC {id} set to {GameLaunchService.FormatLoaderLabel(lt, lv)}.", ConsoleColor.Cyan);
                    }
                    break;

                case "gui":
#if INCLUDE_GUI
                    return true;
#else
                    SetStatus("GUI add-on is not compiled into this binary (IncludeGui=false).", ConsoleColor.Yellow);
                    break;
#endif

                case "help":
                case "?":
                    SetStatus("Commands: play | sync | version <1.21.1|1.20.1|...> | loader <ver|vanilla|default> | server <ip[:port]> | port <#> | ram <mb> | user <name> | mode <off|on> | skin <png|reset> | lan <url> | toggle <#> | debug | gui | quit", ConsoleColor.Gray);
                    break;

                case "quit":
                case "exit":
                case "q":
                    return false;

                default:
                    SetStatus($"Unknown command '{cmd}'. Type 'help' for commands.", ConsoleColor.Yellow);
                    break;
            }
        }
    }

    public async Task<int> RunHeadlessSyncAsync()
    {
        Console.WriteLine("[RomchicLauncher] Syncing modpack from LAN...");
        await ExecuteSyncAsync();
        Console.WriteLine(_lastStatus);
        return _lastStatusColor == ConsoleColor.Red ? 1 : 0;
    }

    public async Task<int> RunHeadlessPlayAsync()
    {
        var (lt, lv) = GameLaunchService.ResolveLoader(_config, _manifest, CurrentInstanceId);
        Console.WriteLine($"[RomchicLauncher] Preparing MC {CurrentInstanceId} ({GameLaunchService.FormatLoaderLabel(lt, lv)})...");
        await ExecutePlayAsync();
        Console.WriteLine(_lastStatus);
        return _lastStatusColor == ConsoleColor.Red ? 1 : 0;
    }

    private void RenderDashboard()
    {
        try { Console.Clear(); } catch { /* Ignore when stdout is redirected */ }

        const int width = 76;
        string border = new('─', width - 2);

        var instId = CurrentInstanceId;
        var (loaderType, loaderVer) = GameLaunchService.ResolveLoader(_config, _manifest, instId);
        string loaderLabel = GameLaunchService.FormatLoaderLabel(loaderType, loaderVer);
        string brand = string.IsNullOrWhiteSpace(LauncherDefaults.Current.LauncherTitle)
            ? "ROMCHIC LAUNCHER"
            : LauncherDefaults.Current.LauncherTitle.Trim().ToUpperInvariant();
        string headerTitle = $"{brand} // MC {instId} {loaderLabel.ToUpperInvariant()} TERMINAL";
        if (headerTitle.Length > 72) headerTitle = headerTitle[..72];

        try { Console.Title = $"{brand} [Terminal] — MC {instId} ({loaderLabel})"; } catch { }

        WriteLineColored($"┌{border}┐", ConsoleColor.DarkCyan);
        WriteLineColored($"│ {headerTitle,-72} │", ConsoleColor.Cyan);
        WriteLineColored($"├{border}┤", ConsoleColor.DarkCyan);

        string account = _config.OnlineMode
            ? "ONLINE (Microsoft Account)"
            : $"OFFLINE ({_config.OfflineUsername})";
        string skin = !string.IsNullOrWhiteSpace(_config.CustomSkinLocalPath)
            ? $"Custom PNG ({Path.GetFileName(_config.CustomSkinLocalPath)})"
            : "Mojang Username Auto-Skin";

        PrintRow("VERSION", $"MC {instId} ({loaderLabel})", width);
        PrintRow("INSTANCE", CurrentInstanceDir, width);
        PrintRow("ACCOUNT", account, width);
        PrintRow("SKIN", skin, width);
        PrintRow("LAN PACK", _config.LanBaseUrl, width);
        PrintRow("SERVER", $"{_config.MinecraftServerIp}:{_config.MinecraftServerPort} (Auto-Join: {(_config.AutoConnectOnLaunch ? "ON" : "OFF")}) | RAM: {_config.RamMb} MB | Debug: {(_config.DebugMode ? "ON" : "OFF")}", width);

        WriteLineColored($"├{border}┤", ConsoleColor.DarkCyan);
        WriteLineColored($"│ {"OPTIONAL CLIENT-SIDE MODS (type number or 'toggle <#>' to switch)",-72} │", ConsoleColor.White);

        if (_manifest == null || _manifest.OptionalMods.Count == 0)
        {
            WriteLineColored($"│   {"(None loaded — run 'sync' to fetch manifest.json from LAN)",-70} │", ConsoleColor.DarkGray);
        }
        else
        {
            for (int i = 0; i < _manifest.OptionalMods.Count; i++)
            {
                var opt = _manifest.OptionalMods[i];
                bool enabled = _config.OptionalModChoices.TryGetValue(opt.FileName, out var saved)
                    ? saved
                    : opt.DefaultEnabled;

                string mark = enabled ? "[x]" : "[ ]";
                string label = $"[{i + 1}] {mark} {opt.DisplayName} — {opt.Description}";
                if (label.Length > width - 6) label = label[..(width - 9)] + "...";

                WriteColored("│   ", ConsoleColor.DarkCyan);
                WriteColored($"{label,-70}", enabled ? ConsoleColor.Green : ConsoleColor.DarkGray);
                WriteLineColored(" │", ConsoleColor.DarkCyan);
            }
        }

        WriteLineColored($"├{border}┤", ConsoleColor.DarkCyan);
        WriteLineColored($"│ {"COMMANDS: play | sync | version <ver> | loader <ver|vanilla> | toggle <#>",-72} │", ConsoleColor.DarkGray);
        WriteLineColored($"│ {"          server <ip[:port]> | port <#> | ram <mb> | user <name> | debug",-72} │", ConsoleColor.DarkGray);
#if INCLUDE_GUI
        WriteLineColored($"│ {"          mode <off|on> | skin <png|reset> | lan <url> | gui | quit",-72} │", ConsoleColor.DarkGray);
#else
        WriteLineColored($"│ {"          mode <off|on> | skin <png|reset> | lan <url> | quit",-72} │", ConsoleColor.DarkGray);
#endif
        WriteLineColored($"└{border}┘", ConsoleColor.DarkCyan);
        Console.WriteLine();

        WriteColored("STATUS: ", ConsoleColor.DarkGray);
        WriteLineColored(_lastStatus, _lastStatusColor);
        Console.WriteLine();
    }

    private void ToggleOptionalMod(int oneBasedIndex)
    {
        if (_manifest == null || oneBasedIndex < 1 || oneBasedIndex > _manifest.OptionalMods.Count)
        {
            SetStatus($"Invalid mod number '{oneBasedIndex}'.", ConsoleColor.Yellow);
            return;
        }

        var mod = _manifest.OptionalMods[oneBasedIndex - 1];
        bool current = _config.OptionalModChoices.TryGetValue(mod.FileName, out var saved)
            ? saved
            : mod.DefaultEnabled;
        bool next = !current;

        _config.OptionalModChoices[mod.FileName] = next;
        _configService.SaveConfig(_config);
        ModpackSyncService.ApplyOptionalModToggles(CurrentInstanceDir, _manifest, _config.OptionalModChoices);

        SetStatus($"{mod.DisplayName}: {(next ? "ENABLED" : "DISABLED")}", next ? ConsoleColor.Green : ConsoleColor.Yellow);
    }

    private async Task HandleSkinCommandAsync(string arg)
    {
        if (string.IsNullOrWhiteSpace(arg))
        {
            SetStatus("Usage: skin <path/to/skin.png>  OR  skin reset", ConsoleColor.Yellow);
            return;
        }

        if (arg.Equals("reset", StringComparison.OrdinalIgnoreCase) || arg.Equals("clear", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                await _skinService.DeleteCustomSkinAsync(_config.LanBaseUrl, _config.OfflineUsername);
                _config.CustomSkinLocalPath = null;
                _configService.SaveConfig(_config);
                SetStatus("Custom skin cleared; server will use Mojang username skin.", ConsoleColor.Green);
            }
            catch (Exception ex)
            {
                SetStatus($"Skin reset failed: {ex.Message}", ConsoleColor.Red);
            }
            return;
        }

        var path = arg.Trim('"');
        if (!File.Exists(path))
        {
            SetStatus($"File not found: {path}", ConsoleColor.Red);
            return;
        }

        try
        {
            PrintProgressLine("Uploading skin PNG to LAN server...", 50);
            await _skinService.UploadSkinAsync(_config.LanBaseUrl, _config.OfflineUsername, path);

            var cachedSkin = Path.Combine(_launchService.BaseDataDir, "custom_skin.png");
            File.Copy(path, cachedSkin, overwrite: true);
            _config.CustomSkinLocalPath = cachedSkin;
            _configService.SaveConfig(_config);

            SetStatus($"Uploaded custom skin for '{_config.OfflineUsername}'. Rejoin server to apply.", ConsoleColor.Green);
        }
        catch (Exception ex)
        {
            SetStatus($"Skin upload failed: {ex.Message}", ConsoleColor.Red);
        }
    }

    private async Task TryRefreshManifestSilentlyAsync()
    {
        try
        {
            _manifest = await _syncService.FetchManifestAsync(_config.LanBaseUrl);
            _configService.SaveCachedManifest(_manifest);
            EnsureOptionalDefaults();
        }
        catch
        {
            // Offline or LAN server not started yet; keep cached manifest
        }
    }

    private async Task ExecuteSyncAsync()
    {
        try
        {
            var progress = new Progress<string>(msg => PrintProgressLine(msg, -1));
            PrintProgressLine("Fetching manifest.json from LAN server...", 10);

            _manifest = await _syncService.FetchManifestAsync(_config.LanBaseUrl);
            _configService.SaveCachedManifest(_manifest, CurrentInstanceId);
            EnsureOptionalDefaults();

            await _syncService.SyncAsync(_config.LanBaseUrl, CurrentInstanceDir, _manifest, _config.OptionalModChoices, progress);
            _configService.SaveConfig(_config);
            ClearProgressLine();

            SetStatus($"Synced '{_manifest.PackName}' ({_manifest.RequiredMods.Count} required, {_manifest.OptionalMods.Count} optional mods).", ConsoleColor.Green);
        }
        catch (Exception ex)
        {
            ClearProgressLine();
            SetStatus($"Sync failed: {ex.Message}", ConsoleColor.Red);
        }
    }

    private async Task ExecutePlayAsync()
    {
        try
        {
            var status = new Progress<string>(msg => PrintProgressLine(msg, -1));
            var pct = new Progress<double>(val => PrintProgressLine("Downloading game files...", val));

            // 1. Auto-sync pack from LAN if reachable
            try
            {
                PrintProgressLine("Checking LAN modpack updates...", 5);
                _manifest = await _syncService.FetchManifestAsync(_config.LanBaseUrl);
                _configService.SaveCachedManifest(_manifest, CurrentInstanceId);
                EnsureOptionalDefaults();
                await _syncService.SyncAsync(_config.LanBaseUrl, CurrentInstanceDir, _manifest, _config.OptionalModChoices, status);
                _configService.SaveConfig(_config);
            }
            catch
            {
                if (_manifest != null)
                {
                    ModpackSyncService.ApplyOptionalModToggles(CurrentInstanceDir, _manifest, _config.OptionalModChoices);
                }
            }

            // 2. Authenticate (Offline or Online Microsoft)
            var session = await _launchService.AuthenticateAsync(_config, status);

            // 3. Provision MC + Loader + Java & launch
            var instId = CurrentInstanceId;
            var (loaderType, loaderVer) = GameLaunchService.ResolveLoader(_config, _manifest, instId);
            var loaderLabel = GameLaunchService.FormatLoaderLabel(loaderType, loaderVer);
            await _launchService.PrepareAndLaunchAsync(_config, session, loaderVer, status, pct, loaderType);

            ClearProgressLine();
            SetStatus($"Minecraft {instId} ({loaderLabel}) launched as {session.Username}!", ConsoleColor.Green);
        }
        catch (Exception ex)
        {
            ClearProgressLine();
            SetStatus($"Launch failed: {ex.Message}", ConsoleColor.Red);
        }
    }

    private void EnsureOptionalDefaults()
    {
        if (_manifest == null) return;
        foreach (var opt in _manifest.OptionalMods)
        {
            if (!_config.OptionalModChoices.ContainsKey(opt.FileName))
            {
                _config.OptionalModChoices[opt.FileName] = opt.DefaultEnabled;
            }
        }
    }

    private void SetStatus(string text, ConsoleColor color)
    {
        _lastStatus = text;
        _lastStatusColor = color;
    }

    private static void PrintRow(string key, string value, int totalWidth)
    {
        string content = $"{key,-10}: {value}";
        if (content.Length > totalWidth - 4) content = content[..(totalWidth - 7)] + "...";
        WriteColored("│ ", ConsoleColor.DarkCyan);
        WriteColored($"{content,-72}", ConsoleColor.Gray);
        WriteLineColored(" │", ConsoleColor.DarkCyan);
    }

    private static void PrintProgressLine(string text, double percent)
    {
        string bar = "";
        if (percent >= 0)
        {
            int filled = Math.Clamp((int)Math.Round(percent / 5.0), 0, 20);
            bar = $"[{new string('█', filled)}{new string('░', 20 - filled)}] {percent,5:0.0}% ";
        }

        string line = $"\r{bar}{text}";
        if (line.Length > 78) line = line[..75] + "...";
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.Write(line.PadRight(78));
        Console.ResetColor();
    }

    private static void ClearProgressLine()
    {
        Console.Write("\r" + new string(' ', 78) + "\r");
    }

    private static void WriteColored(string text, ConsoleColor color)
    {
        Console.ForegroundColor = color;
        Console.Write(text);
        Console.ResetColor();
    }

    private static void WriteLineColored(string text, ConsoleColor color)
    {
        Console.ForegroundColor = color;
        Console.WriteLine(text);
        Console.ResetColor();
    }
}
