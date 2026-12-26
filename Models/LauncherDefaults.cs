using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RomchicLauncher.Models;

public sealed class VersionPreset
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("mcVersion")]
    public string McVersion { get; set; } = "1.21.1";

    [JsonPropertyName("loaderType")]
    public string LoaderType { get; set; } = "neoforge"; // "neoforge", "forge", or "vanilla"

    [JsonPropertyName("loaderVersion")]
    public string LoaderVersion { get; set; } = "";
}

public sealed class LauncherDefaults
{
    [JsonPropertyName("launcherTitle")]
    public string LauncherTitle { get; set; } = "ROMCHIC LAUNCHER";

    [JsonPropertyName("packName")]
    public string PackName { get; set; } = "Romchic Story Pack";

    [JsonPropertyName("defaultInstance")]
    public string DefaultInstance { get; set; } = "1.21.1";

    [JsonPropertyName("defaultLanBaseUrl")]
    public string DefaultLanBaseUrl { get; set; } = "http://192.168.1.50:8080";

    [JsonPropertyName("defaultServerIp")]
    public string DefaultServerIp { get; set; } = "192.168.1.50";

    [JsonPropertyName("defaultServerPort")]
    public int DefaultServerPort { get; set; } = 25565;

    [JsonPropertyName("defaultAutoConnect")]
    public bool DefaultAutoConnect { get; set; } = true;

    [JsonPropertyName("defaultOnlineMode")]
    public bool DefaultOnlineMode { get; set; } = false;

    [JsonPropertyName("defaultOfflineUsername")]
    public string DefaultOfflineUsername { get; set; } = "Player";

    [JsonPropertyName("microsoftClientId")]
    public string MicrosoftClientId { get; set; } = "";

    [JsonPropertyName("defaultRamMb")]
    public int DefaultRamMb { get; set; } = 4096;

    [JsonPropertyName("defaultDebugMode")]
    public bool DefaultDebugMode { get; set; } = false;

    [JsonPropertyName("presets")]
    public List<VersionPreset> Presets { get; set; } = new();

    private static readonly Lazy<LauncherDefaults> LazyCurrent = new(LoadEmbedded);

    public static LauncherDefaults Current => LazyCurrent.Value;

    public VersionPreset? FindPreset(string? mcVersion)
    {
        if (string.IsNullOrWhiteSpace(mcVersion)) return null;
        return Presets.FirstOrDefault(p =>
            string.Equals(p.McVersion?.Trim(), mcVersion.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static LauncherDefaults LoadEmbedded()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            var resName = asm.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("launcher-defaults.json", StringComparison.OrdinalIgnoreCase));

            if (resName != null)
            {
                using var stream = asm.GetManifestResourceStream(resName);
                if (stream != null)
                {
                    var loaded = JsonSerializer.Deserialize<LauncherDefaults>(stream);
                    if (loaded != null)
                    {
                        EnsureFallbackPresets(loaded);
                        return loaded;
                    }
                }
            }
        }
        catch
        {
            // Fall back to hard-coded defaults if resource cannot be parsed
        }

        var fallback = new LauncherDefaults();
        EnsureFallbackPresets(fallback);
        return fallback;
    }

    private static void EnsureFallbackPresets(LauncherDefaults d)
    {
        if (d.Presets == null || d.Presets.Count == 0)
        {
            d.Presets = new List<VersionPreset>
            {
                new() { Name = "1.21.1 (NeoForge)", McVersion = "1.21.1", LoaderType = "neoforge", LoaderVersion = "21.1.265" },
                new() { Name = "1.20.1 (Forge)", McVersion = "1.20.1", LoaderType = "forge", LoaderVersion = "47.3.0" }
            };
        }
    }
}
