using RomchicLauncher.Services;
using RomchicLauncher.Terminal;
#if INCLUDE_GUI
using Avalonia;
#endif

namespace RomchicLauncher;

internal sealed class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        GameLaunchService.BypassDeadLocalProxy();
        var launchService = new GameLaunchService();
        var configService = new ConfigService(launchService.BaseDataDir);
        var syncService = new ModpackSyncService();
        var skinService = new SkinUploadService();

        var argSet = new HashSet<string>(args.Select(a => a.Trim().ToLowerInvariant()));

        if (argSet.Contains("--help") || argSet.Contains("-h"))
        {
            PrintUsage();
            return 0;
        }

        if (argSet.Contains("--gui"))
        {
            return LaunchOptionalGui(args);
        }

        var terminal = new TerminalUi(launchService, configService, syncService, skinService);

        if (argSet.Contains("--sync"))
        {
            return terminal.RunHeadlessSyncAsync().GetAwaiter().GetResult();
        }

        if (argSet.Contains("--play"))
        {
            return terminal.RunHeadlessPlayAsync().GetAwaiter().GetResult();
        }

        // Default: Interactive Terminal Launcher
        bool openGuiAfterExit = terminal.RunInteractiveAsync().GetAwaiter().GetResult();
        if (openGuiAfterExit)
        {
            return LaunchOptionalGui(Array.Empty<string>());
        }

        return 0;
    }

    private static int LaunchOptionalGui(string[] args)
    {
#if INCLUDE_GUI
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
#else
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("[!] GUI add-on is not compiled into this binary (built with IncludeGui=false).");
        Console.ResetColor();
        return 1;
#endif
    }

#if INCLUDE_GUI
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
#endif

    private static void PrintUsage()
    {
        Console.WriteLine("Romchic Launcher — MC 1.21.1 NeoForge");
        Console.WriteLine("Usage: RomchicLauncher [option]");
        Console.WriteLine("  (no args)   Launch interactive terminal UI");
        Console.WriteLine("  --play      Sync modpack from LAN and launch Minecraft directly");
        Console.WriteLine("  --sync      Sync modpack from LAN and exit");
        Console.WriteLine("  --gui       Launch optional graphical UI (if included in build)");
        Console.WriteLine("  --help      Show this help message");
    }
}
