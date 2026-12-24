using System;
using Avalonia;
using AudionSystemManager.Core;

namespace AudionSystemManager;

class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--basalt-worker"]) return Kits.BasaltServerKit.RunWorkerAsync().GetAwaiter().GetResult();
        if (args is ["--basalt-worker", "--at-logon"]) return Kits.BasaltServerKit.RunWorkerAsync(true).GetAwaiter().GetResult();
        if (args is ["--apply-python-path", var line]) return PythonPath.ApplyForMachine(line);
        if (args is ["--hypervisor", var action]) return Kits.HypervisorKit.ChangeAsync(action).GetAwaiter().GetResult();
        // The command line (--state, --latest, --run) runs with no window and ends here.
        if (Cli.TryRun(args, out var exit)) return exit;
        // Development aid: --shots <folder> takes a picture of every page (both modes, both languages, both themes) and exits.
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "--shots") DevShots.Dir = args[i + 1];
        // The window runs as the user: what needs administrator rights (an install for the whole machine) asks UAC for itself, at that
        // moment and for that program only - as the kits always did. Downloads, portable builds and settings need none.
        // One program per folder: a second start shows the window of the one that runs and ends.
        if (DevShots.Dir == null && !SingleInstance.Claim()) return 0;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            // JetBrains Mono (SIL OFL) ships inside the program like Inter: the font of the whole window, with Cyrillic.
            .ConfigureFonts(fonts => fonts.AddFontCollection(new Avalonia.Media.Fonts.EmbeddedFontCollection(
                new Uri("fonts:JetBrainsMono"), new Uri("avares://AudionSystemManager/Assets/Fonts/JetBrainsMono"))))
            // Drop-downs and tooltips are drawn inside the window, not as separate native windows: a window capture shows them too.
            .With(new Win32PlatformOptions { OverlayPopups = true })
            .LogToTrace();
}
