using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

/// <summary>
/// TERMINAL. For the system: the Windows Terminal of the Store (installed or updated through WinGet when it is missing or old) and the Audion
/// settings put into every installed one. Portable: the zip of the release with .portable beside it, its settings in its own folder.
/// </summary>
public sealed class TerminalView : KitView
{
    sealed record Target(string Kind, string Path, bool Exists, long Size, DateTime Changed, int Backups);
    sealed record Snapshot(KitState System, KitState Portable, bool Preview, List<Target> Targets, Target PortableSettings, bool Marker, string Summary,
        string Default, bool FontNf, bool FontPl);

    readonly (Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text) _sysInstalled = Light(), _sysLatest = Light(), _porInstalled = Light(), _porLatest = Light();
    readonly TextBlock _porFile = Ui.Text(""), _summary = Ui.Note(""), _porMarker = Ui.Text(""), _porSettings = Ui.Text("");
    readonly StackPanel _targets = new() { Spacing = 4 };
    readonly List<Button> _busyButtons = new();
    readonly Button _sysStart, _porStart, _winget, _apply, _deploy, _applyPortable, _remove;
    readonly ToggleButton _preset, _presetSystem;
    readonly Ui.ChipGroup _default;
    readonly TextBlock _defaultNote = Ui.Note("");
    readonly (Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text) _font = Light();
    readonly Button _fontInstall, _capture;

    public TerminalView() : base(TerminalKit.Id,
        "Магазин Windows, настройки Audion", "Windows Terminal из Магазина Windows (на Windows 11 он уже есть; нет его или он старый — ставится и обновляется через WinGet) и настройки Audion во всех найденных терминалах: схема Audion с оранжевым курсором, русский интерфейс, три сочетания клавиш.",
        "zip в папку, настройки рядом", "Портативный Windows Terminal: zip релиза с GitHub распаковывается в папку, рядом с WindowsTerminal.exe кладётся файл .portable — и терминал держит настройки в settings\\ рядом с собой, ничего не пишет в профиль.")
    {
        var s = Session.Settings;
        Button B(string text, Action click, string? classes, string tip) { var b = Ui.Btn(text, click, classes, tip); _busyButtons.Add(b); return b; }
        var check = Ui.Btn("ПРОВЕРИТЬ", () => _ = Versions.CheckAsync(true), "small", "Спросить WinGet, какая версия последняя. Ответ хранится шесть часов.");
        var releases = Links(("РЕЛИЗЫ", "https://github.com/microsoft/terminal/releases", "Релизы Windows Terminal на GitHub.", "brand:github"));

        // ------------------------------------------------ for the system
        _sysStart = Ui.Btn("ЗАПУСТИТЬ", () => Actions.Start(Id), "small", "Открыть установленный Windows Terminal.");
        _winget = B("УСТАНОВИТЬ", () => _ = WingetAsync(), "small", "Поставить Windows Terminal через WinGet (тот же пакет, что в Магазине; для пользователя, без прав администратора) или обновить его, если вышла новая версия.");
        SystemPanel.Children.Add(Ui.Card("СОСТОЯНИЕ", Ui.VStack(8,
                Row("Установлено:", _sysInstalled.Dot, _sysInstalled.Text, _sysStart, _winget),
                Row("Последняя:", _sysLatest.Dot, _sysLatest.Text, check)),
            "Windows Terminal из Магазина: какая версия стоит и какая последняя в WinGet. Обновляет его Магазин; кнопка рядом ставит или обновляет его через WinGet.",
            right: releases));

        _apply = B("ПЕРЕНЕСТИ НАСТРОЙКИ", () => Session.Quick(Lang.T("Windows Terminal: перенос настроек"), TerminalKit.ApplySystem), "run",
            "Кладёт файл настроек Audion во все найденные терминалы — из Магазина и распакованный. Прежние настройки откладываются рядом с датой в имени: вернуть их можно обычным копированием. " +
            "Сначала файл проверяется на правильность JSON: подложить сломанный — значит получить терминал с настройками по умолчанию и не понять почему.");
        var edit = Ui.Btn("ОТКРЫТЬ ФАЙЛ", () => { if (File.Exists(TerminalKit.Preset)) Exec.OpenText(TerminalKit.Preset); }, "small",
            "Открыть файл настроек Audion (Presets\\Terminal\\settings.json) в Блокноте: что в нём, то и переносится.");
        _capture = B("ВЗЯТЬ С МАШИНЫ", () => Session.Quick(Lang.T("Windows Terminal: беру настройки с машины"), TerminalKit.Capture), "small",
            "Настройки Windows Terminal этой машины (из Магазина, иначе распакованного) становятся набором — так набор не отстаёт от того, что поменяли в самом терминале. Прежний набор откладывается рядом с датой в имени.");
        _presetSystem = SettingsBox("Настройки автора: схема, клавиши и шрифт Audion", PresetTip,
            () => s.Option("terminal.preset", true), on => s.SetOption("terminal.preset", on, true));
        SystemPanel.Children.Add(Right(Ui.Card("НАСТРОЙКИ AUDION", Ui.VStack(8, Ui.HStack(10, Ui.Text("В файле:", "caption"), _summary, edit), _targets, _presetSystem, Ui.Wrap(_apply, _capture)),
            "Файл Presets\\Terminal\\settings.json: схема Audion (оранжевый курсор #FF9807), русский интерфейс, три сочетания клавиш, профиль PowerShell по умолчанию. Шрифт — Cascadia Mono, как в самом терминале. " +
            "Терминал держит настройки в разных местах в зависимости от того, откуда он поставлен; файл кладётся во все найденные.")));

        _default = new Ui.ChipGroup(TerminalKit.Defaults.Select(d => (d.Id, d.Label, (string?)d.Tip)), TerminalKit.DefaultTerminal(), true);
        _default.Changed += id => Session.Quick(Lang.T("Терминал по умолчанию"), () => TerminalKit.SetDefaultTerminal(id));
        SystemPanel.Children.Add(Ui.Card("ТЕРМИНАЛ ПО УМОЛЧАНИЮ", Ui.VStack(8, _default.Panel, _defaultNote),
            "Windows 11: в каком окне открываются консольные программы — cmd, PowerShell, установщики, всё, что запускается без своего окна. Хранится в реестре пользователя (HKCU\\Console\\%%Startup), прав не нужно. Портативный Windows Terminal терминалом по умолчанию стать не может: Windows находит его по регистрации установленного пакета."));

        // ------------------------------------------------ portable
        PortablePanel.Children.Add(Right(FolderCard("terminal.portable", () => TerminalKit.PortableDir(s), Paths.PortableDefault("Terminal"),
            "Папка портативного Windows Terminal. Подходит пустая папка или папка, где он уже развёрнут. Пусто — Portable\\Terminal рядом с программой.")));
        _porStart = Ui.Btn("ЗАПУСТИТЬ", () => Actions.Start(Id), "small", "Открыть портативный Windows Terminal.");
        var check2 = Ui.Btn("ПРОВЕРИТЬ", () => _ = Versions.CheckAsync(true), "small", "Спросить GitHub, какая версия последняя.");
        var porDownload = B("СКАЧАТЬ ZIP", () => { if (Portable) _ = Actions.DownloadAsync(Id); }, "small", "Скачать zip последней версии (x64) с GitHub в папку Download.");
        var downloads = Ui.Btn("ПАПКА ЗАГРУЗОК", () => Exec.Open(Paths.Downloads), "small", "Открыть папку Download.");
        _preset = SettingsBox("Настройки автора: схема, клавиши и шрифт Audion", PresetTip,
            () => s.Option("terminal.preset", true), on => s.SetOption("terminal.preset", on, true));
        _deploy = B("РАЗВЕРНУТЬ", () => _ = Actions.InstallAsync(Id), "run",
            "Распаковывает самый свежий zip из Download (нет его — сначала скачивает) в папку выше и включает портативный режим (файл .portable). settings\\ и .portable при обновлении остаются.");
        _applyPortable = B("ПЕРЕНЕСТИ НАСТРОЙКИ", () => Session.Quick(Lang.T("Портативный Windows Terminal: перенос настроек"), () => TerminalKit.ApplyPortable(s)), "small",
            "Положить настройки Audion в портативный терминал сейчас; прежние откладываются рядом с датой в имени.");
        PortableRemoval = _remove = B("В КОРЗИНУ", () => _ = RemoveFolderAsync(TerminalKit.PortableDir(s), "WindowsTerminal.exe", "WindowsTerminal", "OpenConsole"), "danger",
            "Переместить папку портативного Windows Terminal в Корзину вместе с его настройками.");
        PortablePanel.Children.Add(Ui.Card("СОСТОЯНИЕ", Ui.VStack(8,
                Row("Развёрнуто:", _porInstalled.Dot, _porInstalled.Text, _porStart),
                Row("Режим:", null, _porMarker),
                Row("Настройки:", null, _porSettings, _applyPortable),
                Row("Последняя:", _porLatest.Dot, _porLatest.Text, check2),
                Row("Загрузки:", null, _porFile, porDownload, downloads)),
            "Портативный Windows Terminal в папке выше: версия, портативный режим, его настройки и zip в Download.",
            right: Links(("РЕЛИЗЫ", "https://github.com/microsoft/terminal/releases", "Релизы Windows Terminal на GitHub.", "brand:github"))));
        PortablePanel.Children.Add(DeployCard(_preset, Ui.Wrap(_deploy)));

        // ------------------------------------------------ shared: the font
        _fontInstall = B("УСТАНОВИТЬ ШРИФТ", () => _ = Session.RunAsync(Lang.T("Шрифт Cascadia: установить"), async (progress, _, cancel) => await TerminalKit.InstallFontAsync(progress, cancel)), "run",
            "Скачивает последний релиз Cascadia с GitHub и ставит для пользователя (без прав администратора) Cascadia Code и Cascadia Mono с вариантами NF (Nerd Font — значки в строке приглашения и списках файлов) и PL (Powerline). Начертание, которое уже есть в Windows (в Windows 11 — Cascadia Mono), не трогается; те же файлы повторно не ставятся.");
        SharedPanel.Children.Add(Ui.Card("ШРИФТ", Ui.VStack(8, Row("Cascadia NF:", _font.Dot, _font.Text, _fontInstall)),
            "Шрифт терминала со значками: Cascadia Code NF и Cascadia Mono NF от Microsoft. Выбирается в профиле Windows Terminal (Шрифт) или в его настройках.",
            right: Links(("РЕЛИЗЫ", "https://github.com/microsoft/cascadia-code/releases", "Релизы Cascadia на GitHub.", "brand:github"))));
    }

    static string Id => TerminalKit.Id;

    const string PresetTip = "При установке и развёртывании класть настройки Audion (Presets\\Terminal\\settings.json) — во все найденные терминалы или в портативный (settings\\settings.json рядом с ним). " +
        "Снять — терминал ставится чистым, со своими настройками по умолчанию; то, что уже лежит, не трогается.";

    async System.Threading.Tasks.Task WingetAsync() =>
        await Session.RunAsync(Lang.T("Windows Terminal: WinGet"), async (progress, _, cancel) => await TerminalKit.InstallAsync(progress, cancel));

    static Target Look(string kind, string path)
    {
        var info = new FileInfo(path);
        var backups = 0;
        try { backups = Directory.Exists(info.DirectoryName) ? Directory.EnumerateFiles(info.DirectoryName!, "settings.json.*.bak").Count() : 0; } catch { }
        return new Target(kind, path, info.Exists, info.Exists ? info.Length : 0, info.Exists ? info.LastWriteTime : default, backups);
    }

    protected override object Read()
    {
        var s = Session.Settings;
        var system = TerminalKit.State(PowerShellView.Clone(s, "system"));
        var portable = TerminalKit.State(PowerShellView.Clone(s, "portable"));
        var targets = TerminalKit.Targets().Select(t => Look(t.Kind, t.Path)).ToList();
        return new Snapshot(system, portable, TerminalKit.Packages().Any(p => p.Preview), targets, Look("Портативный", TerminalKit.PortableSettings(s)),
            File.Exists(Path.Combine(TerminalKit.PortableDir(s), ".portable")), TerminalKit.PresetSummary(),
            TerminalKit.DefaultTerminal(), TerminalKit.FontInstalled("Cascadia Code NF"), TerminalKit.FontInstalled("Cascadia Code PL"));
    }

    static string Describe(Target t) => !t.Exists ? Lang.T("файла пока нет")
        : Lang.F("{0}, изменён {1:dd.MM.yyyy HH:mm}{2}", Kit.Size(t.Size), t.Changed, t.Backups > 0 ? Lang.F(", отложенных копий: {0}", t.Backups) : "");

    protected override void Show(object snapshot)
    {
        var snap = (Snapshot)snapshot;
        var s = Session.Settings;
        void Paint((Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text) light, string ink, string text) { Ui.SetDot(light.Dot, ink); light.Text.Text = text; }

        Paint(_sysInstalled, VersionInk(snap.System), InstalledText(snap.System, "не установлен") + (snap.Preview ? Lang.T(" · есть и Preview") : ""));
        Paint(_sysLatest, snap.System.Latest.Length == 0 ? "CrumbInk" : "SeaInk", LatestText(snap.System, "WinGet"));
        _summary.Text = snap.Summary;
        _targets.Children.Clear();
        if (snap.Targets.Count == 0) _targets.Children.Add(Ui.Note("Windows Terminal не найден: поставьте его кнопкой УСТАНОВИТЬ выше."));
        foreach (var t in snap.Targets)
        {
            _targets.Children.Add(Row(Lang.T(t.Kind) + ":", Ui.Dot(t.Exists ? "Run" : "CrumbInk"), Ui.Text(Describe(t)), Ui.Btn("ПАПКА", () => Exec.Open(Path.GetDirectoryName(t.Path)!), "small", t.Path)));
        }
        Lang.Walk(_targets);
        // WinGet only when it has work: Windows Terminal is missing, or a newer one is out (the Store usually updates it before that)
        Ui.SetLabel(_winget, Lang.T(!snap.System.Installed ? "УСТАНОВИТЬ" : "ОБНОВИТЬ"));
        _winget.IsVisible = !snap.System.Installed || snap.System.Newer == true;

        Paint(_porInstalled, VersionInk(snap.Portable), InstalledText(snap.Portable, "не развёрнут"));
        Paint(_porLatest, snap.Portable.Latest.Length == 0 ? "CrumbInk" : "SeaInk", LatestText(snap.Portable, "GitHub"));
        _porFile.Text = DownloadedText(snap.Portable);
        _porMarker.Text = !snap.Portable.Installed ? "—" : snap.Marker ? Lang.T("портативный: файл .portable на месте") : Lang.T("файла .portable нет — настройки уйдут в профиль");
        _porSettings.Text = !snap.Portable.Installed ? "—" : Describe(snap.PortableSettings);

        foreach (var b in _busyButtons) b.IsEnabled = Free;
        _sysStart.IsEnabled = snap.System.Installed;
        _apply.IsEnabled = Free && snap.Targets.Count > 0;
        _porStart.IsEnabled = snap.Portable.Installed;
        _applyPortable.IsEnabled = Free && snap.Portable.Installed;
        _remove.IsEnabled = Free && Directory.Exists(TerminalKit.PortableDir(s));
        _preset.IsChecked = _presetSystem.IsChecked = s.Option("terminal.preset", true);
        Ui.SetLabel(_deploy, Lang.T(!snap.Portable.Installed ? "РАЗВЕРНУТЬ" : snap.Portable.Newer == true ? "ОБНОВИТЬ" : "РАЗВЕРНУТЬ ЗАНОВО"));
        if (snap.Default.Length > 0) _default.Select(snap.Default, false); else _default.Clear();
        _default.SetEnabled(Free);
        _defaultNote.Text = snap.Default.Length > 0 ? "" : Lang.T("Сейчас выбран другой терминал (например, Windows Terminal Preview).");
        _defaultNote.IsVisible = _defaultNote.Text.Length > 0;
        _capture.IsEnabled = Free && snap.Targets.Any(t => t.Exists);
        Ui.SetDot(_font.Dot, snap.FontNf ? "Run" : "CrumbInk");
        _font.Text.Text = snap.FontNf ? (snap.FontPl ? Lang.T("установлен (NF и PL)") : Lang.T("установлен")) : Lang.T("не установлен");
        Ui.SetLabel(_fontInstall, Lang.T(snap.FontNf ? "ОБНОВИТЬ" : "УСТАНОВИТЬ ШРИФТ"));
    }
}
