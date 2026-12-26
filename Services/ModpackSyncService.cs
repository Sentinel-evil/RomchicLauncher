using System.Security.Cryptography;
using System.Text.Json;
using RomchicLauncher.Models;

namespace RomchicLauncher.Services;

public sealed class ModpackSyncService
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public async Task<PackManifest> FetchManifestAsync(string lanBaseUrl, CancellationToken ct = default)
    {
        var baseUrl = lanBaseUrl.TrimEnd('/');
        var json = await _http.GetStringAsync($"{baseUrl}/manifest.json", ct);
        return JsonSerializer.Deserialize<PackManifest>(json)
               ?? throw new InvalidOperationException("Received empty manifest.json from LAN server.");
    }

    public async Task SyncAsync(
        string lanBaseUrl,
        string instanceDir,
        PackManifest manifest,
        IDictionary<string, bool> optionalChoices,
        IProgress<string>? status = null,
        CancellationToken ct = default)
    {
        var baseUrl = lanBaseUrl.TrimEnd('/');
        var modsDir = Path.Combine(instanceDir, "mods");
        Directory.CreateDirectory(modsDir);

        var expectedActiveJars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var expectedDisabledJars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Sync required mods
        foreach (var req in manifest.RequiredMods)
        {
            expectedActiveJars.Add(req.FileName);
            var target = Path.Combine(modsDir, req.FileName);
            var disabledPath = target + ".disabled";
            if (File.Exists(disabledPath)) File.Delete(disabledPath);

            if (!await FileMatchesSha256Async(target, req.Sha256, ct))
            {
                status?.Report($"Downloading required mod: {req.FileName}...");
                await DownloadFileAsync($"{baseUrl}/{req.Url.TrimStart('/')}", target, ct);
            }
        }

        // 2. Sync optional client-side mods according to player selections
        foreach (var opt in manifest.OptionalMods)
        {
            bool enabled = optionalChoices.TryGetValue(opt.FileName, out var chosen)
                ? chosen
                : opt.DefaultEnabled;

            var enabledPath = Path.Combine(modsDir, opt.FileName);
            var disabledPath = enabledPath + ".disabled";

            if (enabled)
            {
                expectedActiveJars.Add(opt.FileName);
                if (File.Exists(disabledPath) && await FileMatchesSha256Async(disabledPath, opt.Sha256, ct))
                {
                    if (File.Exists(enabledPath)) File.Delete(enabledPath);
                    File.Move(disabledPath, enabledPath);
                }
                else
                {
                    if (File.Exists(disabledPath)) File.Delete(disabledPath);
                    if (!await FileMatchesSha256Async(enabledPath, opt.Sha256, ct))
                    {
                        status?.Report($"Downloading optional mod: {opt.DisplayName}...");
                        await DownloadFileAsync($"{baseUrl}/{opt.Url.TrimStart('/')}", enabledPath, ct);
                    }
                }
            }
            else
            {
                expectedDisabledJars.Add(opt.FileName + ".disabled");
                if (File.Exists(enabledPath) && await FileMatchesSha256Async(enabledPath, opt.Sha256, ct))
                {
                    if (File.Exists(disabledPath)) File.Delete(disabledPath);
                    File.Move(enabledPath, disabledPath);
                }
                else if (!await FileMatchesSha256Async(disabledPath, opt.Sha256, ct))
                {
                    status?.Report($"Caching optional mod (disabled): {opt.DisplayName}...");
                    await DownloadFileAsync($"{baseUrl}/{opt.Url.TrimStart('/')}", disabledPath, ct);
                }
            }
        }

        // 3. Remove any unauthorized/outdated JARs so RomchicGuard never disconnects the player
        foreach (var existingFile in Directory.GetFiles(modsDir))
        {
            var name = Path.GetFileName(existingFile);
            if (name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) && !expectedActiveJars.Contains(name))
            {
                status?.Report($"Removing unlisted mod: {name}");
                File.Delete(existingFile);
            }
            else if (name.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase) && !expectedDisabledJars.Contains(name))
            {
                File.Delete(existingFile);
            }
        }

        // 4. Sync config/resource overrides while preserving player-specific files
        var preservedRelativePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "options.txt",
            "config/romchicguard/keys.json"
        };

        foreach (var ovr in manifest.Overrides)
        {
            var normalizedRel = ovr.TargetPath.Replace('\\', '/').TrimStart('/');
            if (preservedRelativePaths.Contains(normalizedRel)) continue;

            var destPath = Path.Combine(instanceDir, normalizedRel.Replace('/', Path.DirectorySeparatorChar));
            if (!await FileMatchesSha256Async(destPath, ovr.Sha256, ct))
            {
                status?.Report($"Syncing config: {normalizedRel}");
                Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
                await DownloadFileAsync($"{baseUrl}/{ovr.Url.TrimStart('/')}", destPath, ct);
            }
        }
    }

    public static void ApplyOptionalModToggles(string instanceDir, PackManifest manifest, IDictionary<string, bool> optionalChoices)
    {
        var modsDir = Path.Combine(instanceDir, "mods");
        if (!Directory.Exists(modsDir)) return;

        foreach (var opt in manifest.OptionalMods)
        {
            bool enabled = optionalChoices.TryGetValue(opt.FileName, out var chosen)
                ? chosen
                : opt.DefaultEnabled;

            var enabledPath = Path.Combine(modsDir, opt.FileName);
            var disabledPath = enabledPath + ".disabled";

            if (enabled && File.Exists(disabledPath))
            {
                if (File.Exists(enabledPath)) File.Delete(enabledPath);
                File.Move(disabledPath, enabledPath);
            }
            else if (!enabled && File.Exists(enabledPath))
            {
                if (File.Exists(disabledPath)) File.Delete(disabledPath);
                File.Move(enabledPath, disabledPath);
            }
        }
    }

    private async Task DownloadFileAsync(string url, string destination, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var tempFile = destination + ".tmp";
        await using (var remote = await _http.GetStreamAsync(url, ct))
        await using (var local = File.Create(tempFile))
        {
            await remote.CopyToAsync(local, ct);
        }
        File.Move(tempFile, destination, overwrite: true);
    }

    private static async Task<bool> FileMatchesSha256Async(string filePath, string expectedSha256, CancellationToken ct)
    {
        if (!File.Exists(filePath)) return false;
        await using var stream = File.OpenRead(filePath);
        var hashBytes = await SHA256.HashDataAsync(stream, ct);
        var actualHex = Convert.ToHexString(hashBytes).ToLowerInvariant();
        return string.Equals(actualHex, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
