using System.Text.Json;
using RomchicLauncher.Models;

namespace RomchicLauncher.Services;

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public string ConfigPath { get; }
    public string CachedManifestPath { get; }

    public ConfigService(string baseDataDir)
    {
        Directory.CreateDirectory(baseDataDir);
        ConfigPath = Path.Combine(baseDataDir, "launcher.json");
        CachedManifestPath = Path.Combine(baseDataDir, "manifest.cached.json");
    }

    public LauncherConfig LoadConfig()
    {
        if (!File.Exists(ConfigPath))
        {
            var fresh = new LauncherConfig();
            SaveConfig(fresh);
            return fresh;
        }

        try
        {
            return JsonSerializer.Deserialize<LauncherConfig>(File.ReadAllText(ConfigPath)) ?? new LauncherConfig();
        }
        catch
        {
            return new LauncherConfig();
        }
    }

    public void SaveConfig(LauncherConfig config)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(config, JsonOpts));
    }

    public PackManifest? LoadCachedManifest(string? instanceId = null)
    {
        var path = GetManifestCachePath(instanceId);
        if (!File.Exists(path) && (instanceId == null || instanceId == "1.21.1"))
        {
            path = CachedManifestPath;
        }
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<PackManifest>(File.ReadAllText(path));
        }
        catch
        {
            return null;
        }
    }

    public void SaveCachedManifest(PackManifest manifest, string? instanceId = null)
    {
        var path = GetManifestCachePath(instanceId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(manifest, JsonOpts));
    }

    private string GetManifestCachePath(string? instanceId)
    {
        if (string.IsNullOrWhiteSpace(instanceId) || instanceId == "1.21.1")
        {
            return CachedManifestPath;
        }

        var dir = Path.GetDirectoryName(CachedManifestPath)!;
        return Path.Combine(dir, $"manifest.{instanceId}.cached.json");
    }
}
