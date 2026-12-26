using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.Auth.Microsoft;
using CmlLib.Core.Installer.Forge;
using CmlLib.Core.ProcessBuilder;
using CmlLib.Core.Version;
using CmlLib.Core.VersionLoader;
using RomchicLauncher.Models;

namespace RomchicLauncher.Services;

public sealed class GameLaunchService
{
    public string BaseDataDir { get; }
    public string InstanceDir { get; }
    public LauncherLogService? LogService { get; set; }

    public GameLaunchService()
    {
        string root = OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
            : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        if (string.IsNullOrWhiteSpace(root))
        {
            root = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        BaseDataDir = Path.Combine(root, "RomchicLauncher");
        InstanceDir = GetInstanceDir(LauncherDefaults.Current.DefaultInstance);
        foreach (var preset in LauncherDefaults.Current.Presets)
        {
            Directory.CreateDirectory(GetInstanceDir(preset.McVersion));
        }
    }

    public static string NormalizeInstanceId(string? instanceId)
    {
        var trimmed = instanceId?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return LauncherDefaults.Current.DefaultInstance;
        foreach (var c in Path.GetInvalidFileNameChars())
        {
            trimmed = trimmed.Replace(c, '_');
        }
        return trimmed;
    }

    public static (string LoaderType, string LoaderVersion) ResolveLoader(
        LauncherConfig config,
        PackManifest? manifest,
        string? instanceId = null)
    {
        var mcVer = NormalizeInstanceId(instanceId ?? config.SelectedInstance);
        var preset = LauncherDefaults.Current.FindPreset(mcVer);

        string? customOverride = mcVer switch
        {
            "1.20.1" => config.CustomForgeVersion?.Trim(),
            "1.21.1" => config.CustomNeoForgeVersion?.Trim(),
            _ => config.CustomLoaderVersion?.Trim()
        };

        if (!string.IsNullOrWhiteSpace(customOverride))
        {
            if (string.Equals(customOverride, "vanilla", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(customOverride, "none", StringComparison.OrdinalIgnoreCase))
            {
                return ("vanilla", "");
            }

            if (customOverride.StartsWith("forge:", StringComparison.OrdinalIgnoreCase))
                return ("forge", customOverride["forge:".Length..].Trim());
            if (customOverride.StartsWith("neoforge:", StringComparison.OrdinalIgnoreCase))
                return ("neoforge", customOverride["neoforge:".Length..].Trim());
            if (customOverride.StartsWith("fabric:", StringComparison.OrdinalIgnoreCase))
                return ("fabric", customOverride["fabric:".Length..].Trim());

            if (preset != null && !string.Equals(preset.LoaderType, "vanilla", StringComparison.OrdinalIgnoreCase))
                return (preset.LoaderType.Trim().ToLowerInvariant(), customOverride);

            if (mcVer == "1.20.1") return ("forge", customOverride);
            if (mcVer == "1.21.1") return ("neoforge", customOverride);
        }

        if (preset != null)
        {
            var lt = (preset.LoaderType ?? "vanilla").Trim().ToLowerInvariant();
            if (lt == "vanilla" || lt == "none") return ("vanilla", "");
            var manifestVer = lt == "forge" ? manifest?.ForgeVersion : manifest?.NeoForgeVersion;
            var ver = !string.IsNullOrWhiteSpace(preset.LoaderVersion)
                ? preset.LoaderVersion.Trim()
                : (!string.IsNullOrWhiteSpace(manifestVer) ? manifestVer.Trim() : "");
            return (lt, ver);
        }

        if (mcVer == "1.20.1")
        {
            var ver = !string.IsNullOrWhiteSpace(manifest?.ForgeVersion) ? manifest.ForgeVersion.Trim() : "47.3.0";
            return ("forge", ver);
        }

        if (mcVer == "1.21.1")
        {
            var ver = !string.IsNullOrWhiteSpace(manifest?.NeoForgeVersion) ? manifest.NeoForgeVersion.Trim() : "21.1.265";
            return ("neoforge", ver);
        }

        return ("vanilla", "");
    }

    public static string FormatLoaderLabel(string loaderType, string loaderVersion) => loaderType switch
    {
        "forge" => $"Forge {loaderVersion}",
        "neoforge" => $"NeoForge {loaderVersion}",
        "fabric" => string.IsNullOrWhiteSpace(loaderVersion) ? "Fabric (latest)" : $"Fabric {loaderVersion}",
        _ => "Vanilla"
    };

    public string GetInstanceDir(string? instanceId)
    {
        var normalized = NormalizeInstanceId(instanceId);
        var dir = Path.Combine(BaseDataDir, "instances", $"main-{normalized}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public async Task<MSession> AuthenticateAsync(LauncherConfig config, IProgress<string>? status = null)
    {
        if (!config.OnlineMode)
        {
            var user = string.IsNullOrWhiteSpace(config.OfflineUsername) ? "Player" : config.OfflineUsername.Trim();
            var msg = $"Using Offline Mode as {user}...";
            LogService?.Info("Auth", msg);
            status?.Report(msg);
            return MSession.CreateOfflineSession(user);
        }

        LogService?.Info("Auth", "Signing in with Microsoft...");
        status?.Report("Signing in with Microsoft...");
        var loginHandler = JELoginHandlerBuilder.BuildDefault();
        var session = await loginHandler.Authenticate();
        LogService?.Info("Auth", $"Microsoft sign-in succeeded for {session.Username}.");
        return session;
    }

    public async Task<Process> PrepareAndLaunchAsync(
        LauncherConfig config,
        MSession session,
        string? loaderVersionOverride = null,
        IProgress<string>? status = null,
        IProgress<double>? progressPercent = null,
        string? loaderTypeOverride = null)
    {
        var mcVersionId = NormalizeInstanceId(config.SelectedInstance);
        var instanceDir = GetInstanceDir(mcVersionId);
        var mcPath = new MinecraftPath(instanceDir);
        var httpClient = CreateHttpClient(LogService);
        var launcher = new MinecraftLauncher(MinecraftLauncherParameters.CreateDefault(mcPath, httpClient));

        launcher.FileProgressChanged += (_, args) =>
        {
            status?.Report($"[{args.ProgressedTasks}/{args.TotalTasks}] {args.Name}");
            if (args.TotalTasks > 0)
            {
                progressPercent?.Report((double)args.ProgressedTasks / args.TotalTasks * 100.0);
            }
        };

        var resolved = ResolveLoader(config, null, mcVersionId);
        var loaderType = string.IsNullOrWhiteSpace(loaderTypeOverride) ? resolved.LoaderType : loaderTypeOverride.Trim().ToLowerInvariant();
        var loaderVer = string.IsNullOrWhiteSpace(loaderVersionOverride) ? resolved.LoaderVersion : loaderVersionOverride.Trim();

        var activeLauncher = launcher;
        string installedVersionName;
        if (loaderType == "vanilla")
        {
            installedVersionName = mcVersionId;
            status?.Report($"Verifying Minecraft {mcVersionId} (Vanilla)...");
            LogService?.Info("Launch", $"Verifying Minecraft {mcVersionId} (Vanilla)...");
            try
            {
                await activeLauncher.InstallAsync(mcVersionId);
            }
            catch (Exception ex) when (IsNetworkException(ex) && File.Exists(mcPath.GetVersionJsonPath(mcVersionId)))
            {
                LogService?.Info("Launch", $"Mojang metadata unreachable ({ex.Message}); launching {mcVersionId} from local cache.");
                activeLauncher = CreateLocalLauncher(mcPath, httpClient);
            }
        }
        else if (loaderType == "fabric")
        {
            installedVersionName = await EnsureFabricInstalledAsync(mcPath, mcVersionId, loaderVer, status, LogService);
            status?.Report($"Verifying {installedVersionName} files & libraries...");
            LogService?.Info("Launch", $"Verifying {installedVersionName} files & libraries...");
            try
            {
                await activeLauncher.InstallAsync(installedVersionName);
            }
            catch (Exception ex) when (IsNetworkException(ex) && File.Exists(mcPath.GetVersionJsonPath(installedVersionName)))
            {
                LogService?.Info("Launch", $"Mojang metadata unreachable ({ex.Message}); launching {installedVersionName} from local cache.");
                activeLauncher = CreateLocalLauncher(mcPath, httpClient);
            }
        }
        else
        {
            var expectedVersionId = loaderType == "forge"
                ? $"{mcVersionId}-forge-{loaderVer}"
                : $"neoforge-{loaderVer}";

            installedVersionName = expectedVersionId;
            if (!File.Exists(mcPath.GetVersionJsonPath(expectedVersionId)))
            {
                var baseMsg = $"Verifying Minecraft {mcVersionId} & Java runtime...";
                status?.Report(baseMsg);
                LogService?.Info("Launch", baseMsg);

                IVersion mcVersion;
                try
                {
                    mcVersion = await activeLauncher.GetVersionAsync(mcVersionId);
                    await activeLauncher.InstallAsync(mcVersion);
                }
                catch (Exception ex) when (IsNetworkException(ex) && File.Exists(mcPath.GetVersionJsonPath(mcVersionId)))
                {
                    LogService?.Info("Launch", $"Mojang metadata unreachable ({ex.Message}); using local {mcVersionId} cache.");
                    activeLauncher = CreateLocalLauncher(mcPath, httpClient);
                    mcVersion = await activeLauncher.GetVersionAsync(mcVersionId);
                }

                if (loaderType == "forge")
                {
                    status?.Report($"Installing Forge {loaderVer} for {mcVersionId}...");
                    LogService?.Info("Launch", $"Installing Forge {loaderVer} for {mcVersionId}...");
                    var forgeInstaller = new ForgeInstaller(activeLauncher);
                    installedVersionName = await forgeInstaller.Install(mcVersionId, loaderVer, new ForgeInstallOptions
                    {
                        SkipIfAlreadyInstalled = true,
                        InstallerOutput = status
                    });
                    LogService?.Info("Forge", $"Forge version ready: {installedVersionName}");
                }
                else
                {
                    status?.Report($"Installing NeoForge {loaderVer}...");
                    LogService?.Info("Launch", $"Installing NeoForge {loaderVer}...");
                    installedVersionName = await EnsureNeoForgeInstalledAsync(activeLauncher, mcPath, mcVersion, loaderVer, status, LogService);
                }
            }
            else
            {
                LogService?.Info("Launch", $"Found installed version: {expectedVersionId}");
            }

            status?.Report($"Verifying {installedVersionName} files & libraries...");
            LogService?.Info("Launch", $"Verifying {installedVersionName} files & libraries...");
            try
            {
                await activeLauncher.InstallAsync(installedVersionName);
            }
            catch (Exception ex) when (IsNetworkException(ex) && File.Exists(mcPath.GetVersionJsonPath(installedVersionName)))
            {
                LogService?.Info("Launch", $"Mojang servers unreachable ({ex.Message}); launching {installedVersionName} from local cache.");
                activeLauncher = CreateLocalLauncher(mcPath, httpClient);
            }
        }

        status?.Report("Building launch command...");
        LogService?.Info("Launch", $"Building launch command for {installedVersionName} (RAM={Math.Clamp(config.RamMb, 2048, 32768)} MB)...");
        var launchOption = new MLaunchOption
        {
            Session = session,
            MaximumRamMb = Math.Clamp(config.RamMb, 2048, 32768)
        };

        if (config.AutoConnectOnLaunch && !string.IsNullOrWhiteSpace(config.MinecraftServerIp))
        {
            launchOption.ServerIp = config.MinecraftServerIp.Trim();
            launchOption.ServerPort = config.MinecraftServerPort > 0 ? config.MinecraftServerPort : 25565;
            LogService?.Info("Launch", $"Auto-connect enabled: {launchOption.ServerIp}:{launchOption.ServerPort}");
        }

        var process = await activeLauncher.BuildProcessAsync(installedVersionName, launchOption)
            ?? throw new InvalidOperationException("Failed to create Minecraft process.");

        process.StartInfo.UseShellExecute = false;
        process.StartInfo.RedirectStandardOutput = true;
        process.StartInfo.RedirectStandardError = true;
        process.EnableRaisingEvents = true;

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data != null) LogService?.GameOutput(e.Data, isError: false);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data != null) LogService?.GameOutput(e.Data, isError: true);
        };
        process.Exited += (_, _) =>
        {
            try
            {
                LogService?.Info("Launch", $"Minecraft process exited with code {process.ExitCode}.");
            }
            catch
            {
                // Ignore if process already disposed
            }
        };

        LogService?.Info("Launch", $"Starting: {process.StartInfo.FileName} {process.StartInfo.Arguments}");
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }

    private static async Task<string> EnsureNeoForgeInstalledAsync(
        MinecraftLauncher launcher,
        MinecraftPath mcPath,
        IVersion mcVersion,
        string neoForgeVersion,
        IProgress<string>? status,
        LauncherLogService? logService)
    {
        var versionId = $"neoforge-{neoForgeVersion}";
        var versionJsonPath = mcPath.GetVersionJsonPath(versionId);
        if (File.Exists(versionJsonPath))
        {
            logService?.Info("NeoForge", $"Found existing version manifest: {versionJsonPath}");
            return versionId;
        }

        var profilesPath = Path.Combine(mcPath.BasePath, "launcher_profiles.json");
        if (!File.Exists(profilesPath))
        {
            await File.WriteAllTextAsync(profilesPath, "{\"profiles\":{}}");
        }

        var installerUrl = $"https://maven.neoforged.net/releases/net/neoforged/neoforge/{neoForgeVersion}/neoforge-{neoForgeVersion}-installer.jar";
        var tempInstaller = Path.Combine(Path.GetTempPath(), $"neoforge-{neoForgeVersion}-installer.jar");

        try
        {
            status?.Report($"Downloading NeoForge {neoForgeVersion} installer...");
            logService?.Info("NeoForge", $"Downloading installer from {installerUrl}");
            using (var http = CreateHttpClient(logService))
            {
                using var response = await http.GetAsync(installerUrl, HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();
                await using var fs = File.Create(tempInstaller);
                await response.Content.CopyToAsync(fs);
            }

            var javaPath = launcher.GetJavaPath(mcVersion) ?? launcher.GetDefaultJavaPath() ?? "java";
            status?.Report($"Running NeoForge {neoForgeVersion} installer...");
            logService?.Info("NeoForge", $"Running: {javaPath} -jar \"{tempInstaller}\" --installClient \"{mcPath.BasePath}\"");

            var psi = new ProcessStartInfo
            {
                FileName = javaPath,
                Arguments = $"-jar \"{tempInstaller}\" --installClient \"{mcPath.BasePath}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi)
                ?? throw new InvalidOperationException("Failed to start NeoForge installer.");
            var stdoutTask = proc.StandardOutput.ReadToEndAsync();
            var stderrTask = proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();

            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            if (!string.IsNullOrWhiteSpace(stdout)) logService?.Info("NeoForge", stdout.TrimEnd());
            if (!string.IsNullOrWhiteSpace(stderr)) logService?.Error("NeoForge", stderr.TrimEnd());

            if (proc.ExitCode != 0)
            {
                throw new InvalidOperationException($"NeoForge installer failed (exit code {proc.ExitCode}): {stderr}");
            }
        }
        finally
        {
            if (File.Exists(tempInstaller))
            {
                try { File.Delete(tempInstaller); } catch { }
            }
        }

        return versionId;
    }

    private static async Task<string> EnsureFabricInstalledAsync(
        MinecraftPath mcPath,
        string mcVersionId,
        string fabricLoaderVersion,
        IProgress<string>? status,
        LauncherLogService? logService)
    {
        using var http = CreateHttpClient(logService);

        if (string.IsNullOrWhiteSpace(fabricLoaderVersion) ||
            string.Equals(fabricLoaderVersion, "latest", StringComparison.OrdinalIgnoreCase))
        {
            status?.Report($"Resolving latest Fabric loader for {mcVersionId}...");
            var metaUrl = $"https://meta.fabricmc.net/v2/versions/loader/{Uri.EscapeDataString(mcVersionId)}";
            logService?.Info("Fabric", $"Querying {metaUrl}");
            var json = await http.GetStringAsync(metaUrl);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
            {
                throw new InvalidOperationException($"No Fabric loader versions found for Minecraft {mcVersionId}.");
            }

            fabricLoaderVersion = doc.RootElement[0].GetProperty("loader").GetProperty("version").GetString()
                ?? throw new InvalidOperationException("Failed to read Fabric loader version from Meta API.");
        }

        var versionId = $"fabric-loader-{fabricLoaderVersion}-{mcVersionId}";
        var versionJsonPath = mcPath.GetVersionJsonPath(versionId);
        if (File.Exists(versionJsonPath))
        {
            logService?.Info("Fabric", $"Found existing Fabric profile: {versionJsonPath}");
            return versionId;
        }

        var profileUrl = $"https://meta.fabricmc.net/v2/versions/loader/{Uri.EscapeDataString(mcVersionId)}/{Uri.EscapeDataString(fabricLoaderVersion)}/profile/json";
        status?.Report($"Downloading Fabric {fabricLoaderVersion} profile for {mcVersionId}...");
        logService?.Info("Fabric", $"Downloading profile from {profileUrl}");

        var profileJson = await http.GetStringAsync(profileUrl);
        Directory.CreateDirectory(Path.GetDirectoryName(versionJsonPath)!);
        await File.WriteAllTextAsync(versionJsonPath, profileJson);
        logService?.Info("Fabric", $"Saved Fabric profile: {versionJsonPath}");
        return versionId;
    }

    private static MinecraftLauncher CreateLocalLauncher(MinecraftPath mcPath, HttpClient httpClient)
    {
        var parameters = MinecraftLauncherParameters.CreateDefault(mcPath, httpClient);
        parameters.VersionLoader = new LocalJsonVersionLoader(mcPath);
        return new MinecraftLauncher(parameters);
    }

    private static bool IsNetworkException(Exception ex)
    {
        for (var cur = ex; cur != null; cur = cur.InnerException)
        {
            if (cur is HttpRequestException or TaskCanceledException or SocketException)
            {
                return true;
            }
        }
        return false;
    }

    public static HttpClient CreateHttpClient(LauncherLogService? log = null)
    {
        if (BypassDeadLocalProxy(log))
        {
            return new HttpClient(new SocketsHttpHandler { UseProxy = false });
        }

        return new HttpClient();
    }

    public static bool BypassDeadLocalProxy(LauncherLogService? log = null)
    {
        try
        {
            var probeUri = new Uri("https://launchermeta.mojang.com");
            var proxyUri = HttpClient.DefaultProxy.GetProxy(probeUri);
            if (proxyUri == null || proxyUri == probeUri)
            {
                return false;
            }

            if (proxyUri.IsLoopback)
            {
                using var tcp = new TcpClient();
                var connectTask = tcp.ConnectAsync(proxyUri.Host, proxyUri.Port);
                if (!connectTask.Wait(TimeSpan.FromMilliseconds(300)) || !tcp.Connected)
                {
                    HttpClient.DefaultProxy = new WebProxy();
                    log?.Info("Network", $"System proxy {proxyUri.Authority} is unreachable; bypassing proxy for direct connection.");
                    return true;
                }
            }
        }
        catch
        {
            HttpClient.DefaultProxy = new WebProxy();
            log?.Info("Network", "System proxy check failed; bypassing proxy for direct connection.");
            return true;
        }

        return false;
    }
}
