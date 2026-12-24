using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Platform.Storage;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

public sealed class WslView : ScrollViewer
{
    readonly Settings _settings = Session.Settings;
    readonly List<Button> _commands = new();
    readonly TextBlock _root = Ui.Note("");
    readonly ComboBox _distro = new() { MinWidth = 210, PlaceholderText = "Дистрибутив" };
    readonly TextBox _name = new() { MinWidth = 200, PlaceholderText = "Имя нового дистрибутива" };
    readonly TextBox _username = new() { MinWidth = 170, PlaceholderText = "Пользователь Linux" };
    readonly TextBox _shell = new() { Width = 160, Text = "/bin/bash" };
    readonly TextBox _password = new() { MinWidth = 170, PasswordChar = '●', PlaceholderText = "Пароль (необязательно)" };
    readonly CheckBox _sudo = new() { Content = "Группа sudo / wheel" };
    readonly CheckBox _defaultUser = new() { Content = "Пользователь по умолчанию" };
    readonly TextBox _extra = new() { MinWidth = 210, PlaceholderText = "Имена пакетов" };
    readonly TextBox _mirror = new() { MinWidth = 210, PlaceholderText = "Зеркало Ubuntu (URL)" };
    readonly ComboBox _upgrade = new() { ItemsSource = new[] { "update", "upgrade", "full-upgrade" }, SelectedIndex = 0 };
    readonly CheckBox _ipv4 = new() { Content = "IPv4 для APT" };
    readonly CheckBox _recommends = new() { Content = "Рекомендуемые пакеты" };
    readonly CheckBox _allowShutdown = new() { Content = Lang.T("При блокировке VHDX разрешить остановку всех дистрибутивов") };
    readonly CheckBox _updateBeforeRestore = new() { Content = Lang.T("Обновить движок перед восстановлением") };
    readonly NumericUpDown _retries = new() { Minimum = 0, Maximum = 20, Value = 3, FormatString = "0", Classes = { "compact" } };
    readonly NumericUpDown _timeout = new() { Minimum = 1, Maximum = 300, Value = 20, FormatString = "0", Classes = { "compact" } };
    Window? Owner => TopLevel.GetTopLevel(this) as Window;

    public WslView(string page)
    {
        Content = page switch { "distros" => Distros(), "linux" => Linux(), "hypervisor" => Hypervisor(), _ => Engine() };
        if (Content is Control control) control.Margin = new Thickness(18, 14);
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Session.Refresh += Refresh;
        Session.BusyChanged += Refresh;
        AttachedToVisualTree += (_, _) => Refresh();
    }

    StackPanel Engine() => Ui.VStack(12, Ui.Text("ДВИЖОК WSL", "big"),
        Ui.Card("ПАПКА WSL", Ui.VStack(8, _root, Ui.Wrap(
            Button("ВЫБРАТЬ ПАПКУ", PickRootAsync), Button("ВЕРНУТЬ WSL ИЗ ПАПКИ", RestoreAsync)), _updateBeforeRestore)),
        Ui.Card("ДВИЖОК", Ui.Wrap(
            Button("СОСТОЯНИЕ", () => Run("СОСТОЯНИЕ", async ct =>
            {
                await HypervisorKit.StatusAsync(ct);
                await WslKit.RunAsync(ct, "--version");
                await WslKit.RunAsync(ct, "--status");
            })),
            Button("ВКЛЮЧИТЬ WSL", EnableAsync),
            Button("ОБНОВИТЬ WSL", UpdateAsync),
            Button("ОСТАНОВИТЬ WSL", () => Confirm("ОСТАНОВИТЬ WSL", "Завершить все дистрибутивы и работающие в них задачи?", ct => WslKit.RunAsync(ct, "--shutdown"))))),
        Ui.Card("НАСТРОЙКИ WSL", Ui.Wrap(
            Button("ВЕРНУТЬ .WSLCONFIG", () => PutConfigAsync(capture: false)),
            Button("СОХРАНИТЬ .WSLCONFIG", () => PutConfigAsync(capture: true)),
            Button("ПРЕСЕТ 8 ГБ / 4 CPU", () => Confirm("ПРЕСЕТ 8 ГБ / 4 CPU",
                "Сохранить прежний .wslconfig и применить пресет? Изменения вступят в силу после перезапуска WSL.", _ =>
                {
                    WslKit.ApplyHostPreset();
                    return Task.CompletedTask;
                })))));

    StackPanel Distros()
    {
        var online = new AutoCompleteBox { ItemsSource = WslKit.OnlineDistros, Text = "Debian", MinWidth = 210,
            PlaceholderText = Lang.T("Имя из каталога WSL") };
        return Ui.VStack(12, Ui.Text("ДИСТРИБУТИВЫ", "big"),
            Ui.Card("УСТАНОВКА", Ui.VStack(8, _root, Ui.Wrap(online,
                Button("ДОСТУПНЫЕ ДИСТРИБУТИВЫ", () => Run("ДОСТУПНЫЕ ДИСТРИБУТИВЫ", ct => WslKit.RunAsync(ct, "--list", "--online")))),
                Ui.Wrap(_name, Button("УСТАНОВИТЬ", () =>
                    {
                        var source = online.Text?.Trim() ?? "";
                        var name = NewName();
                        if (name.Length == 0) name = source;
                        return Confirm("УСТАНОВИТЬ", Lang.F("Установить {0} с именем {1} без первого запуска?", source, name),
                            ct => WslKit.InstallAsync(_settings, source, name, ct));
                    }),
                    Button("ИМПОРТИРОВАТЬ ФАЙЛ", ImportAsync)))),
            Ui.Card("УСТАНОВЛЕННЫЕ ДИСТРИБУТИВЫ", Ui.VStack(8, _distro, _allowShutdown, Ui.Wrap(
                Button("КОПИЯ TAR", () => Selected("КОПИЯ TAR", async (d, ct) => Log.Ok(await WslKit.ExportAsync(_settings, d, false, ct)))),
                Button("КОПИЯ VHDX", () => Selected("КОПИЯ VHDX", async (d, ct) => Log.Ok(await WslKit.ExportAsync(_settings, d, true, ct, _allowShutdown.IsChecked == true)),
                    "Остановить выбранный дистрибутив и создать копию VHDX?")),
                Button("КЛОНИРОВАТЬ", () =>
                {
                    var targetName = NewName();
                    return Selected("КЛОНИРОВАТЬ", (d, ct) => WslKit.CloneAsync(_settings, d, targetName, ct));
                }),
                Button("ПЕРЕНЕСТИ В ПАПКУ WSL", () => Selected("ПЕРЕНЕСТИ В ПАПКУ WSL", (d, ct) => WslKit.MoveAsync(_settings, d, ct, _allowShutdown.IsChecked == true), "Переместить диск и остановить выбранный дистрибутив?")),
                Button("ОСТАНОВИТЬ", () => Selected("ОСТАНОВИТЬ", (d, ct) => WslKit.RunAsync(ct, "--terminate", d.Name))),
                Button("ПО УМОЛЧАНИЮ", () => Selected("ПО УМОЛЧАНИЮ", (d, ct) => WslKit.RunAsync(ct, "--set-default", d.Name))),
                Button("УДАЛИТЬ ПОСЛЕ КОПИИ", () => Selected("УДАЛИТЬ ПОСЛЕ КОПИИ", (d, ct) => WslKit.RemoveAsync(_settings, d, ct, _allowShutdown.IsChecked == true), "Создать копию VHDX и удалить зарегистрированный дистрибутив?"), "danger")))));
    }

    StackPanel Linux()
    {
        foreach (var field in new[] { _username, _password, _extra, _mirror }) field.PlaceholderText = Lang.T(field.PlaceholderText!);
        foreach (var check in new[] { _sudo, _defaultUser, _ipv4, _recommends }) check.Content = Lang.T((string)check.Content!);
        return Ui.VStack(12, Ui.Text("НАСТРОЙКА LINUX", "big"), _distro,
            Ui.Card("ПОЛЬЗОВАТЕЛЬ LINUX", Ui.VStack(8,
                OptionsRow(_username, _shell, _password),
                OptionsRow(_sudo, _defaultUser, Button("СОХРАНИТЬ ПОЛЬЗОВАТЕЛЯ", AccountAsync)))),
            Ui.Card("ПАКЕТЫ", Ui.VStack(8,
                OptionsRow(_upgrade, Button("ОБНОВИТЬ", () => RunPackages("ОБНОВИТЬ ПАКЕТЫ", ""))),
                OptionsRow(Ui.VStack(0, _ipv4, _recommends), LabeledNumber("Повторы APT", _retries), LabeledNumber("Тайм-аут APT, с", _timeout)),
                _mirror,
                Ui.Wrap(LinuxButton("БАЗОВЫЙ", "base"), LinuxButton("МЕДИА", "media"), LinuxButton("КОНТЕЙНЕРЫ", "containers"), LinuxButton("СИНХРОНИЗАЦИЯ", "sync")),
                OptionsRow(_extra, Button("УСТАНОВИТЬ ПАКЕТЫ", () => RunPackages("УСТАНОВИТЬ ПАКЕТЫ", "", _extra.Text))))),
            Ui.Card("ПРЕСЕТЫ ОБОЛОЧКИ", Ui.Wrap(PresetButton("Micro", "micro"), PresetButton("Midnight Commander", "mc"),
                PresetButton("Neovim Lite", "neovim"), PresetButton("LazyVim", "lazyvim"))));
    }

    static WrapPanel OptionsRow(params Control[] controls)
    {
        var row = Ui.Wrap(controls);
        row.ItemSpacing = 8;
        row.LineSpacing = 4;
        foreach (var control in controls) control.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        return row;
    }

    static StackPanel LabeledNumber(string label, NumericUpDown input)
    {
        input.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        Avalonia.Automation.AutomationProperties.SetName(input, Lang.T(label));
        return Ui.VStack(3, Ui.Note(label), input);
    }

    Task AccountAsync()
    {
        var username = _username.Text?.Trim() ?? "";
        var shell = _shell.Text?.Trim() ?? "";
        var password = _password.Text;
        _password.Clear();
        var admin = _sudo.IsChecked == true;
        var primary = _defaultUser.IsChecked == true;
        return Selected("СОХРАНИТЬ ПОЛЬЗОВАТЕЛЯ", (d, ct) => WslLinuxKit.AccountAsync(d, username, shell, admin, primary, password, ct),
            primary ? "Настроить пользователя и перезапустить выбранный дистрибутив?" : "Настроить пользователя выбранного дистрибутива?");
    }

    Task RunPackages(string title, string set, string? extra = null)
    {
        var upgrade = _upgrade.SelectedItem as string;
        var options = new WslLinuxKit.PackageOptions(upgrade is "upgrade" or "full-upgrade" ? upgrade : "none",
            _ipv4.IsChecked == true, (int)(_retries.Value ?? 3), (int)(_timeout.Value ?? 20), _mirror.Text, _recommends.IsChecked == true);
        return Selected(title, (d, ct) => WslLinuxKit.PackagesAsync(d, set, extra, options, ct),
            "Применить выбранные операции с пакетами в этом дистрибутиве?");
    }

    Button PresetButton(string title, string preset) => Button(title, () => Selected(title,
        (d, ct) => WslKit.LinuxPresetAsync(d, preset, ct), "Применить пресет в профиле пользователя дистрибутива?"));

    Button LinuxButton(string title, string set) => Button(title, () => RunPackages(title, set));

    StackPanel Hypervisor() => Ui.VStack(12, Ui.Text("ГИПЕРВИЗОР", "big"),
        Ui.Card("ДИАГНОСТИКА", Ui.Wrap(Button("СОСТОЯНИЕ", () => Run("СОСТОЯНИЕ", HypervisorKit.StatusAsync)))),
        Ui.Card("РЕЖИМЫ", Ui.VStack(8, Ui.Note("После изменения режима Windows потребуется перезагрузить. Выбор влияет на WSL 2, Hyper-V, Sandbox и сторонние ВМ."), Ui.Wrap(
            HostButton("WSL И HYPER-V", "wsl"), HostButton("СОСУЩЕСТВОВАНИЕ", "coexist"), HostButton("СТОРОННИЕ ВМ", "native-vm")))),
        Ui.Card("КОМПОНЕНТЫ", Ui.Wrap(HostButton("ВКЛЮЧИТЬ HYPER-V", "hyperv-on"), HostButton("ВЫКЛЮЧИТЬ HYPER-V", "hyperv-off"),
            HostButton("ВКЛЮЧИТЬ SANDBOX", "sandbox-on"), HostButton("ВЫКЛЮЧИТЬ SANDBOX", "sandbox-off"), HostButton("ВЕРНУТЬ КАК БЫЛО", "restore"))));

    Button HostButton(string text, string action) => Button(text, async () =>
    {
        if (Owner is not { } owner || Environment.ProcessPath is not { } app) return;
        if (!await Dialogs.Confirm(owner, Lang.F("Применить «{0}»? Windows спросит права администратора. Закрой виртуальные машины перед изменением.", Lang.T(text)), text, true)) return;
        await Session.RunAsync(Lang.T(text), async (_, stop, _) =>
        {
            stop(false);
            if (await Exec.RunElevatedAsync(app, "--hypervisor " + action) != 0)
                throw new InvalidOperationException(Lang.T("Настройки гипервизора не применены. Подробности в журнале."));
            Log.Info(Lang.T("Сохрани работу и перезагрузи Windows, чтобы применить изменения."));
        });
    });

    Button Button(string text, Func<Task> click, string style = "small")
    {
        var button = Ui.Btn(text, () => _ = click(), style);
        _commands.Add(button);
        return button;
    }

    internal void Refresh()
    {
        if (!IsEffectivelyVisible) return;
        foreach (var button in _commands) button.IsEnabled = !Session.Busy;
        _root.Text = WslKit.Root(_settings);
        var selected = _distro.SelectedItem as string;
        var distros = WslKit.Distros().Select(d => d.Name).ToArray();
        _distro.ItemsSource = distros;
        _distro.SelectedItem = distros.Contains(selected) ? selected : distros.FirstOrDefault();
    }

    async Task PickRootAsync()
    {
        if (Owner is not { } owner) return;
        var picked = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Lang.T("ПАПКА WSL") });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        Session.Quick(Lang.T("ПАПКА WSL"), () =>
            _settings.SetFolder("wsl.root", WslKit.ValidateRoot(path, Path.GetPathRoot(Environment.SystemDirectory)!)));
    }

    async Task ImportAsync()
    {
        if (Owner is not { } owner) return;
        var name = NewName();
        if (!WslKit.IsDistroName(name))
        {
            Session.Notify(Lang.T("Укажи новое имя дистрибутива."), Level.Note);
            return;
        }
        var picked = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Lang.T("ИМПОРТИРОВАТЬ ФАЙЛ"),
            FileTypeFilter = new[] { new FilePickerFileType("WSL") { Patterns = new[] { "*.wsl", "*.tar", "*.tar.gz", "*.tar.xz", "*.vhd", "*.vhdx" } } },
        });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is { } path)
            await Confirm("ИМПОРТИРОВАТЬ ФАЙЛ", Lang.F("Импортировать образ под именем {0}?\n{1}", name, path),
                ct => WslKit.ImportAsync(_settings, name, path, ct));
    }

    string NewName() => _name.Text?.Trim() ?? "";

    async Task RestoreAsync()
    {
        if (Owner is not { } owner) return;
        List<WslKit.Distro> plan;
        try { plan = WslKit.PlanRegister(_settings); }
        catch (Exception ex) { Session.Notify(ex.Message, Level.Bad); return; }
        if (plan.Count == 0 && !WslKit.HasSavedConfig(_settings))
        {
            await Dialogs.Info(owner, Lang.T("В папке WSL нет незарегистрированных дисков или сохранённых настроек."));
            return;
        }
        var text = Lang.T("Проверить движок, зарегистрировать эти диски и вернуть сохранённые настройки WSL?") +
            "\n\n" + string.Join('\n', plan.Select(d => d.Disk));
        if (!await Dialogs.Confirm(owner, text, "ВЕРНУТЬ WSL ИЗ ПАПКИ")) return;
        var update = _updateBeforeRestore.IsChecked == true;
        await Session.RunAsync(Lang.T("ВЕРНУТЬ WSL ИЗ ПАПКИ"), async (progress, stop, ct) =>
        {
            try { await WslKit.RunAsync(ct, "--status"); }
            catch (InvalidOperationException)
            {
                stop(false);
                var code = await EnableEngineAsync();
                if (code is not (0 or 3010)) throw new InvalidOperationException(Lang.F("WSL завершился с кодом {0}.", code));
                Log.Info(Lang.T("Перезагрузи Windows и повтори восстановление WSL."));
                return;
            }
            if (update && !await WslKit.UpdateAsync(progress, stop, ct)) return;
            await WslKit.RegisterAsync(_settings, plan, ct);
            await WslKit.RestoreHostConfigAsync(_settings, ct);
        });
    }

    Task PutConfigAsync(bool capture) => Confirm(capture ? "СОХРАНИТЬ .WSLCONFIG" : "ВЕРНУТЬ .WSLCONFIG",
        capture ? "Сохранить текущий .wslconfig и дистрибутив по умолчанию в папке WSL?"
            : "Восстановить настройки из папки WSL? Текущий .wslconfig будет сохранён рядом.", ct =>
        {
            if (!capture) return WslKit.RestoreHostConfigAsync(_settings, ct);
            WslKit.SaveHostConfig(_settings);
            return Task.CompletedTask;
        });

    Task UpdateAsync() => Session.RunAsync(Lang.T("ОБНОВИТЬ WSL"), async (progress, stop, ct) =>
    {
        await WslKit.UpdateAsync(progress, stop, ct);
    });

    static Task<int> EnableEngineAsync() =>
        Exec.RunElevatedAsync(Path.Combine(Environment.SystemDirectory, "wsl.exe"), "--install --no-distribution");

    async Task EnableAsync()
    {
        if (Owner is not { } owner || !await Dialogs.Confirm(owner, Lang.T("Включить WSL без установки дистрибутива? Windows спросит права администратора."), "ВКЛЮЧИТЬ WSL")) return;
        await Session.RunAsync(Lang.T("ВКЛЮЧИТЬ WSL"), async (_, stop, _) =>
        {
            stop(false);
            var code = await EnableEngineAsync();
            if (code is not (0 or 3010)) throw new InvalidOperationException(Lang.F("WSL завершился с кодом {0}.", code));
            Log.Info(Lang.T("Если Windows предлагает перезагрузку, сохрани работу и перезагрузи компьютер."));
        });
    }

    Task Selected(string title, Func<WslKit.Distro, CancellationToken, Task> work, string? prompt = null)
    {
        var found = WslKit.Distros().FirstOrDefault(d => d.Name == _distro.SelectedItem as string);
        if (found is null) { Session.Notify(Lang.T("Выбери установленный дистрибутив."), Level.Note); return Task.CompletedTask; }
        return prompt is null ? Run(title, ct => work(found, ct)) : Confirm(title, prompt + "\n" + found.Name, ct => work(found, ct));
    }

    async Task Confirm(string title, string prompt, Func<CancellationToken, Task> action)
    {
        if (Owner is { } owner && await Dialogs.Confirm(owner, Lang.T(prompt), title)) await Run(title, action);
    }

    Task Run(string title, Func<CancellationToken, Task> action) => Session.RunAsync(Lang.T(title), (_, _, ct) => action(ct));
}
