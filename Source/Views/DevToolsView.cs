using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;
using Microsoft.Win32;

namespace AudionSystemManager.Views;

public sealed class DevToolsView : ScrollViewer
{
    sealed record Package(string Name, string Id, bool Default = false, string? Arguments = null);

    static readonly Package[] Packages =
    {
        new(".NET SDK 10 LTS", "Microsoft.DotNet.SDK.10", true),
        new("Node.js LTS", "OpenJS.NodeJS.LTS", true),
        new("uv", "astral-sh.uv", true),
        new("ripgrep", "BurntSushi.ripgrep.MSVC", true),
        new("fd", "sharkdp.fd", true),
        new("fzf", "junegunn.fzf", true),
        new("jq", "jqlang.jq", true),
        new("bat", "sharkdp.bat", true),
        new(".NET SDK 11", "Microsoft.DotNet.SDK.11"),
        new("Rustup", "Rustlang.Rustup"),
        new("Visual Studio Build Tools · C++", "Microsoft.VisualStudio.BuildTools", false,
            "--passive --wait --norestart --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"),
        new("WinMerge", "WinMerge.WinMerge"),
        new("JetBrains Mono Nerd Font", "DEVCOM.JetBrainsMonoNerdFont"),
    };

    readonly Dictionary<Package, CheckBox> _choices = new();
    readonly Button _install;

    public DevToolsView()
    {
        var standard = Ui.VStack(2);
        var optional = Ui.VStack(2);
        foreach (var package in Packages)
        {
            var check = new CheckBox { Content = package.Name, IsChecked = package.Default };
            ToolTip.SetTip(check, package.Id);
            _choices[package] = check;
            (package.Default ? standard : optional).Children.Add(check);
            check.IsCheckedChanged += (_, _) => Refresh();
        }
        _install = Ui.Btn("УСТАНОВИТЬ ВЫБРАННЫЕ", () => _ = InstallAsync(), "run");
        var choices = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 10 };
        var extra = Ui.Card("ПО ЖЕЛАНИЮ", optional);
        Grid.SetColumn(extra, 1);
        choices.Children.Add(Ui.Card("ОСНОВНОЕ", standard));
        choices.Children.Add(extra);
        var settings = Ui.Card("SMART APP CONTROL", Ui.Note(SmartAppControl()));
        Content = Ui.VStack(10, Ui.Text("ИНСТРУМЕНТЫ РАЗРАБОТКИ", "big"), Ui.Wrap(_install), choices, settings);
        ((Control)Content).Margin = new Thickness(18, 14);
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Session.BusyChanged += Refresh;
        Refresh();
    }

    static string SmartAppControl()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\CI\Policy");
        return key?.GetValue("VerifiedAndReputablePolicyState") switch
        {
            1 => "Включён. Windows может заблокировать неподписанную сборку.",
            2 => "В режиме оценки.",
            0 => "Выключен.",
            _ => "Состояние не определено.",
        };
    }

    void Refresh()
    {
        foreach (var check in _choices.Values) check.IsEnabled = !Session.Busy;
        _install.IsEnabled = !Session.Busy && _choices.Values.Any(c => c.IsChecked == true);
    }

    async Task InstallAsync()
    {
        var packages = _choices.Where(p => p.Value.IsChecked == true).Select(p => p.Key).ToArray();
        var owner = TopLevel.GetTopLevel(this) as Window;
        if (owner == null || !await Dialogs.Confirm(owner, string.Join("\n", packages.Select(p => p.Name)), "УСТАНОВИТЬ ВЫБРАННЫЕ")) return;
        await Session.RunAsync(Lang.T("ИНСТРУМЕНТЫ РАЗРАБОТКИ"), async (progress, stop, cancel) =>
        {
            var winget = TerminalKit.Winget() ?? throw new InvalidOperationException(Lang.T("WinGet не найден: поставьте «Установщик приложений» из Магазина Windows"));
            var failed = new List<string>();
            foreach (var package in packages)
            {
                cancel.ThrowIfCancellationRequested();
                stop(false);
                var args = new List<string> { "install", "--id", package.Id, "--exact", "--source", "winget", "--accept-source-agreements",
                    "--accept-package-agreements", "--disable-interactivity" };
                if (package.Arguments != null) args.AddRange(new[] { "--override", package.Arguments });
                Log.Step(package.Name);
                var result = await Exec.RunAsync(winget, args, Log.Raw);
                stop(true);
                if (!result.Ok) failed.Add(package.Name);
            }
            if (failed.Count > 0) throw new InvalidOperationException(Lang.F("Установка завершилась ошибкой у {0}.", string.Join(", ", failed)));
        });
    }
}
