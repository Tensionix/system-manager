using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using AudionSystemManager.Views;

namespace AudionSystemManager;

/// <summary>
/// A development aid: the program draws its own window into pictures - every section in both modes, the tools, in Russian and English,
/// dark and light - so the layout can be looked at without a screen grabber. Started with --shots &lt;folder&gt;. AUDION_SHOT_ONLY=pwsh,about
/// takes only those pages (Russian, dark); AUDION_SHOT_SIZE=1280x860 sets the size of the window; AUDION_SHOT_THEME=dark,light the themes.
/// The modes chosen in the settings are put back at the end.
/// </summary>
public static class DevShots
{
    public static string? Dir { get; set; }

    public static async Task RunAsync(MainWindow window)
    {
        try { await CaptureAsync(window); }
        catch (Exception ex)
        {
            try { File.WriteAllText(Path.Combine(Dir!, "capture-error.txt"), ex.GetType().Name + Environment.NewLine + ex.StackTrace); }
            finally { window.Close(); }
        }
    }

    static async Task CaptureAsync(MainWindow window)
    {
        Directory.CreateDirectory(Dir!);
        if (Environment.GetEnvironmentVariable("AUDION_SHOT_SIZE") is { } size && size.Split('x') is [var w, var h] && double.TryParse(w, out var width) && double.TryParse(h, out var height))
        { window.Width = width; window.Height = height; }
        var only = Environment.GetEnvironmentVariable("AUDION_SHOT_ONLY")?.Split(',');
        var themes = Environment.GetEnvironmentVariable("AUDION_SHOT_THEME") is { Length: > 0 } list ? list.Split(',') : new[] { "dark" };
        var modes = Session.Settings.Modes.ToDictionary(p => p.Key, p => p.Value);
        await Task.Delay(1500);
        // AUDION_SHOT_JOURNAL=1: the pages of AUDION_SHOT_ONLY with the journal open (the splitter above it)
        var journalToo = Environment.GetEnvironmentVariable("AUDION_SHOT_JOURNAL") == "1";
        var wantedLanguage = Environment.GetEnvironmentVariable("AUDION_SHOT_LANG") == "en" ? "en" : "ru";
        var passes = only != null ? themes.Select(t => (wantedLanguage, t, journalToo)).ToArray()
            : new[] { ("ru", "dark", false), ("en", "dark", false), ("ru", "light", false), ("ru", "dark", true) };
        foreach (var (lang, theme, journal) in passes)
        {
            window.ApplyLanguage(lang); window.ApplyTheme(theme); window.ShowJournal(journal);
            await Task.Delay(500);
            foreach (var id in window.PageIds)
            {
                if (only != null && !only.Contains(id)) continue;
                var kit = Actions.Kits.Contains(id);
                foreach (var mode in kit ? new[] { "system", "portable" } : new[] { "" })
                {
                    window.Go(id);
                    if (kit) window.SetMode(id, mode);
                    if (id == "ai-transfer" && Environment.GetEnvironmentVariable("AUDION_SHOT_RECOVERY") == "1")
                        window.GetVisualDescendants().OfType<AiTransferView>().FirstOrDefault()?.PreviewRecovery();
                    await Task.Delay(id == "strata-models" ? 3500 : 1200);
                    if(id=="local-servers" && Environment.GetEnvironmentVariable("AUDION_SHOT_BENCH")=="1")
                    {
                        window.GetVisualDescendants().OfType<LocalServersView>().FirstOrDefault(x=>x.IsEffectivelyVisible)?.PreviewBenchmark();
                        await Task.Delay(350);
                    }
                    if (id is "local-agent" or "local-servers" && Environment.GetEnvironmentVariable("AUDION_SHOT_TASKS")=="1")
                    {
                        var picker=window.GetVisualDescendants().OfType<Avalonia.Controls.ComboBox>()
                            .Single(b=>b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetAutomationId(b)=="local-task");
                        for(int i=0;i<picker.ItemCount;i++)
                        {
                            picker.SelectedIndex=i;
                            await Task.Delay(350);
                            Save(window,Path.Combine(Dir!,$"{id}-{Kits.LocalTask.All[i].Id}-{lang}-{theme}.png"));
                        }
                    }
                    if (id is "local-agent" or "portable-kit" && Environment.GetEnvironmentVariable("AUDION_SHOT_FAMILIES")=="1")
                    {
                        var tabs=window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>()
                            .Where(b=>b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetAutomationId(b)?.StartsWith("model-family-")==true).ToArray();
                        var active=tabs.FirstOrDefault(b=>b.IsChecked==true);
                        foreach(var tab in tabs)
                        {
                            tab.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                            await Task.Delay(180);
                            var key=Avalonia.Automation.AutomationProperties.GetAutomationId(tab);
                            Save(window,Path.Combine(Dir!,$"{id}-{key}-{lang}-{theme}.png"));
                        }
                        active?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                        await Task.Delay(180);
                    }
                    Save(window, Path.Combine(Dir!, $"{id}{(mode.Length > 0 ? "-" + mode : "")}-{lang}-{theme}{(journal ? "-journal" : "")}.png"));
                }
            }
            if (only != null && Environment.GetEnvironmentVariable("AUDION_SHOT_HOVER") == "1")
            {
                // Sample both layers without moving the user's mouse or invoking a command.
                var targets = window.GetVisualDescendants().OfType<NavigationLight>()
                    .Select(layer => (layer, button: layer.GetVisualParent()!.GetVisualDescendants()
                        .OfType<Avalonia.Controls.Primitives.ToggleButton>()
                        .FirstOrDefault(b => b.IsEffectivelyVisible && b.IsChecked != true && b.Bounds.Width > 60)))
                    .Where(pair => pair.button != null).ToArray();
                foreach (var (layer, button) in targets) layer.Enter(button!, new Point(button!.Bounds.Width / 2, button.Bounds.Height / 2));
                await Task.Delay(225);
                Save(window, Path.Combine(Dir!, $"hover-{lang}-{theme}.png"));
                await Task.Delay(400);
                Save(window, Path.Combine(Dir!, $"held-{lang}-{theme}.png"));
                await Task.Delay(240);
                Save(window, Path.Combine(Dir!, $"still-{lang}-{theme}.png"));
                foreach (var (layer, button) in targets) layer.Leave(button!);
                await Task.Delay(210);
                Save(window, Path.Combine(Dir!, $"exit-{lang}-{theme}.png"));
                foreach (var (layer, button) in targets) layer.Enter(button!, default);
                await Task.Delay(30);
                foreach (var (layer, button) in targets) layer.Leave(button!);
                await Task.Delay(230);
                Save(window, Path.Combine(Dir!, $"pass-{lang}-{theme}.png"));
            }
            // Exercise the real footer and journal without downloading or installing anything.
            if (only != null && Environment.GetEnvironmentVariable("AUDION_SHOT_PROGRESS") == "1")
            {
                await Session.RunAsync("Strata Desktop · UI test", async (progress, stop, ct) =>
                {
                    progress("download", 63 * 1048576, 100 * 1048576);
                    await Task.Delay(500, ct);
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => Save(window, Path.Combine(Dir!, $"download-{lang}-{theme}.png")));
                    stop(false);
                    progress("install", 0, 0);
                    await Task.Delay(500, ct);
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => Save(window, Path.Combine(Dir!, $"install-{lang}-{theme}.png")));
                });
            }
            // The window of the choice of VS Code is a dialog, not a page: only when asked by name.
            if (only?.Contains("python-removal") == true)
            {
                var choice = Views.PythonView.RemovalDialog("3.12", out _);
                choice.Show(window);
                await Task.Delay(400);
                Save(choice, Path.Combine(Dir!, $"python-removal-{lang}-{theme}.png"));
                choice.Close();
            }
            if (only?.Contains("vscode-choice") == true)
            {
                var choice = Views.ExtensionsWindow.ForShot(window);
                choice.Show(window);
                await Task.Delay(1200);
                Save(choice, Path.Combine(Dir!, $"vscode-choice-{lang}-{theme}.png"));
                choice.Close();
            }
        }
        foreach (var id in Actions.Kits) Session.Settings.Modes[id] = modes.TryGetValue(id, out var m) ? m : "system";
        Session.Settings.Save();
        window.Close();
    }

    static void Save(Avalonia.Controls.Window window, string path)
    {
        var scale = window.RenderScaling;
        var size = new PixelSize(Math.Max(1, (int)(window.Bounds.Width * scale)), Math.Max(1, (int)(window.Bounds.Height * scale)));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        bitmap.Render(window);
        var frame = window.FrameSize ?? window.ClientSize;
        File.AppendAllLines(Path.Combine(Path.GetDirectoryName(path)!, "window-bounds.tsv"), new[]
        {
            FormattableString.Invariant($"{Path.GetFileName(path)}\t{scale}\t{size.Width}\t{size.Height}\t{Math.Ceiling(frame.Width * scale)}\t{Math.Ceiling(frame.Height * scale)}")
        });
#pragma warning disable CS0618
        using var stream = File.Create(path);
        bitmap.Save(stream);
#pragma warning restore CS0618
    }
}
