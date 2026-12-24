using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

internal sealed class ScenarioInstallView : ScrollViewer
{
    readonly List<(CheckBox Choice, Func<Task<bool>> Install)> _steps = new();
    readonly Button _install;
    bool _running;

    public ScenarioInstallView(Action<string> open)
    {
        _install = Ui.Btn("УСТАНОВИТЬ ВЫБРАННОЕ ПО ПОРЯДКУ", () => _ = InstallAsync(), "run");
        var environment = Ui.Wrap(Standard("PowerShell 7", "pwsh"), Standard("Windows Terminal", "terminal"),
            Standard("Python", "python"), Standard("Git", "git"), Ui.Btn("ИНСТРУМЕНТЫ", () => open("dev-tools")));
        var ide = new List<Control> { Standard("VS Code", "vscode") };
        ide.AddRange(IdeKit.Products.Select(product => Add(product.Name, () =>
            Run(product.Name, (progress, stop, ct) => IdeKit.InstallAsync(product,
                product.Portable.Length != 0 && Session.Settings.Mode(product.Id) == "portable", progress, stop, ct)))));
        ide.Add(Standard("AI CLI", "ai"));
        ide.Add(Add("OpenCode", () => Run("OpenCode", LocalAiKit.InstallOpenCodeAsync)));
        var tools = Ui.VStack(10, Ui.Text("УСТАНОВКА ПО ШАГАМ", "big"), _install,
            Ui.Card("СРЕДА", environment),
            Ui.Card("IDE И AI-АГЕНТЫ", Ui.Wrap(ide.ToArray())),
            Ui.Card("LOCAL AI", Ui.Wrap(
                Add("Strata Desktop + CLI", () => Run("Strata Desktop", StrataDesktop.Install)),
                Add("Strata Terminal", () => Run("Strata Terminal", (p, _, ct) => LocalAiKit.InstallTerminalAsync(p, ct))),
                Add("Lemonade", () => Run("Lemonade", (p, stop, ct) => IdeKit.InstallAsync(LightAiKit.Lemonade, false, p, stop, ct))),
                Add("OpenVINO GenAI", () => Run("OpenVINO GenAI", (_, _, ct) => LightAiKit.InstallOpenVinoAsync(Session.Settings, ct))),
                Add("llama.cpp", () => Run("llama.cpp", LlamaUpdate.Update)),
                Ui.Btn("СЕРВЕР BASALT", () => open("basalt-server")))),
            Ui.Card("WSL И ПЕРЕНОС", Ui.Wrap(Ui.Btn("ДВИЖОК WSL", () => open("wsl-engine")),
                Ui.Btn("ДИСТРИБУТИВЫ", () => open("wsl-distros")), Ui.Btn("ПАМЯТЬ И СЕССИИ", () => open("ai-transfer")))));
        tools.Margin = new Thickness(18, 14);
        Content = tools;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Session.BusyChanged += Refresh;
        Refresh();
    }

    Control Standard(string name, string id) => Add(name, () => Actions.InstallAsync(id));

    Control Add(string label, Func<Task<bool>> install)
    {
        var choice = new CheckBox { Content = Ui.Text(label), Margin = new Thickness(0, 0, 12, 4) };
        choice.IsCheckedChanged += (_, _) => Refresh();
        _steps.Add((choice, install));
        return choice;
    }

    static Task<bool> Run(string title, Func<Progress, Action<bool>, CancellationToken, Task> install) =>
        Session.RunAsync(title, install);

    void Refresh()
    {
        _install.IsEnabled = !_running && !Session.Busy && _steps.Any(step => step.Choice.IsChecked == true);
        foreach (var step in _steps) step.Choice.IsEnabled = !_running && !Session.Busy;
    }

    async Task InstallAsync()
    {
        if (_running || Session.Busy || TopLevel.GetTopLevel(this) is not Window owner) return;
        var plan = _steps.Where(step => step.Choice.IsChecked == true).ToArray();
        var summary = Lang.T("Запустить установки по порядку? Шаги используют текущие настройки разделов.") +
            "\n\n" + string.Join("\n", plan.Select(item => ((TextBlock)item.Choice.Content!).Text));
        if (plan.Length == 0 || !await Dialogs.Confirm(owner, summary, "УСТАНОВИТЬ ВЫБРАННОЕ ПО ПОРЯДКУ")) return;
        _running = true;
        Refresh();
        try
        {
            foreach (var item in plan)
            {
                if (!await item.Install()) return;
                item.Choice.IsChecked = false;
            }
        }
        finally { _running = false; Refresh(); }
    }
}
