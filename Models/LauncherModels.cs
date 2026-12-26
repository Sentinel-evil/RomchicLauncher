using System.Text.Json.Serialization;

namespace RomchicLauncher.Models;

public sealed class LauncherConfig
{
    public string LanBaseUrl { get; set; } = LauncherDefaults.Current.DefaultLanBaseUrl;
    public string MinecraftServerIp { get; set; } = LauncherDefaults.Current.DefaultServerIp;
    public int MinecraftServerPort { get; set; } = LauncherDefaults.Current.DefaultServerPort;
    public bool AutoConnectOnLaunch { get; set; } = LauncherDefaults.Current.DefaultAutoConnect;

    public bool OnlineMode { get; set; } = LauncherDefaults.Current.DefaultOnlineMode;
    public string OfflineUsername { get; set; } = LauncherDefaults.Current.DefaultOfflineUsername;
    public string MicrosoftClientId { get; set; } = LauncherDefaults.Current.MicrosoftClientId;

    public string SelectedInstance { get; set; } = LauncherDefaults.Current.DefaultInstance;
    public string? CustomNeoForgeVersion { get; set; }
    public string? CustomForgeVersion { get; set; }
    public string? CustomLoaderVersion { get; set; }
    public int RamMb { get; set; } = LauncherDefaults.Current.DefaultRamMb;
    public bool DebugMode { get; set; } = LauncherDefaults.Current.DefaultDebugMode;
    public string? CustomSkinLocalPath { get; set; }
    public Dictionary<string, bool> OptionalModChoices { get; set; } = new();
}

public sealed class PackManifest
{
    [JsonPropertyName("packName")]
    public string PackName { get; set; } = "Romchic Story Pack";

    [JsonPropertyName("minecraftVersion")]
    public string MinecraftVersion { get; set; } = "1.21.1";

    [JsonPropertyName("neoForgeVersion")]
    public string NeoForgeVersion { get; set; } = "21.1.265";

    [JsonPropertyName("forgeVersion")]
    public string? ForgeVersion { get; set; }

    [JsonPropertyName("requiredMods")]
    public List<PackFileEntry> RequiredMods { get; set; } = new();

    [JsonPropertyName("optionalMods")]
    public List<OptionalModEntry> OptionalMods { get; set; } = new();

    [JsonPropertyName("overrides")]
    public List<OverrideFileEntry> Overrides { get; set; } = new();
}

public sealed class PackFileEntry
{
    [JsonPropertyName("fileName")]
    public string FileName { get; set; } = "";

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = "";

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("url")]
    public string Url { get; set; } = "";
}

public sealed class OptionalModEntry
{
    [JsonPropertyName("fileName")]
    public string FileName { get; set; } = "";

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "";

    [JsonPropertyName("description")]
    public string Description { get; set; } = "";

    [JsonPropertyName("defaultEnabled")]
    public bool DefaultEnabled { get; set; } = true;

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = "";

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("url")]
    public string Url { get; set; } = "";
}

public sealed class OverrideFileEntry
{
    [JsonPropertyName("targetPath")]
    public string TargetPath { get; set; } = "";

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = "";

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("url")]
    public string Url { get; set; } = "";
}
