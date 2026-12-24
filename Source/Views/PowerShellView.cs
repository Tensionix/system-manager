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
/// POWERSHELL 7. For the system: the MSI of the release with the options WinGet does not give, the choice kept by the package for the
/// next versions. Portable: the zip of the same release in a folder.
/// </summary>
public sealed class PowerShellView : KitView
{
    sealed record Snapshot(KitState System, KitState Portable, Dictionary<string, bool> Enabled, Dictionary<string, string> Recorded, string Profile, bool ProfileSame, bool PresetThere, string? InPath);

    readonly (Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text) _sysInstalled = Light(), _sysLatest = Light(), _porInstalled = Light(), _porLatest = Light();
    readonly TextBlock _sysFile = Ui.Text(""), _porFile = Ui.Text(""), _optionsNote = Ui.Note("");
    readonly (Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text) _profile = Light();
    readonly Button _profileApply, _profileCapture;
    readonly Dictionary<string, ToggleButton> _chips = new();
    readonly TextBlock _inPath = Ui.Text("");
    readonly List<Button> _busyButtons = new();
    readonly Button _sysStart, _porStart, _install, _reinstall, _deploy, _remove;
    Snapshot? _snap;

    public PowerShellView() : base(PowerShellKit.Id,
        "LTS через MSI для всей машины", "PowerShell 7 LTS для всей машины. Обновляется в своём канале через Microsoft Update. При установке Windows спросит права администратора.",
        "zip в папку, без установки", "Портативный PowerShell 7: zip того же релиза распаковывается в папку. Ничего не ставится и не требует прав; папку можно унести на другую машину.")
    {
        var s = Session.Settings;
        Button B(string text, Action click, string? classes, string tip) { var b = Ui.Btn(text, click, classes, tip); _busyButtons.Add(b); return b; }

        // ------------------------------------------------ for the system
        _sysStart = Ui.Btn("ЗАПУСТИТЬ", () => Actions.Start(Id), "small", "Открыть установленный PowerShell 7 в отдельном окне консоли.");
        var sysFolder = Ui.Btn("ПАПКА", () => Open(Path.GetDirectoryName(PowerShellKit.SystemExe)!), "small", "Открыть папку установленного PowerShell 7.");
        var check = Ui.Btn("ПРОВЕРИТЬ", () => _ = Versions.CheckAsync(true), "small", "Сверить версию с каналом PowerShell LTS.");
        var sysDownload = B("СКАЧАТЬ MSI", () => _ = DownloadAsync(false), "small", "Скачать MSI PowerShell LTS и сверить SHA-256 с опубликованной суммой.");
        var downloads = Ui.Btn("ПАПКА ЗАГРУЗОК", () => Exec.Open(Paths.Downloads), "small", "Открыть папку Download: установщики и архивы, которые скачала программа.");
        SystemPanel.Children.Add(Ui.Card("СОСТОЯНИЕ", Ui.VStack(8,
                Row("Установлено:", _sysInstalled.Dot, _sysInstalled.Text, _sysStart, sysFolder),
                Row("Последняя:", _sysLatest.Dot, _sysLatest.Text, check),
                Row("Загрузки:", null, _sysFile, sysDownload, downloads)),
            "Системная установка использует MSI из канала LTS. У актуального выпуска через Store и портативного ZIP свой канал.",
            right: Links(("РЕЛИЗЫ", "https://github.com/PowerShell/PowerShell/releases", "Релизы PowerShell на GitHub.", "brand:github"))));

        var chips = new WrapPanel();
        foreach (var o in PowerShellKit.Options)
        {
            var option = o;
            var chip = OptionChip(o.Label, o.Tip, () => _snap != null && PowerShellKit.Wanted(s, option, _snap.Recorded),
                on => s.SetOption("pwsh." + option.Id, on, PowerShellKit.DefaultOf(option, _snap?.Recorded ?? new())));
            _chips[o.Id] = chip;
            if (o.Id != "path") chips.Children.Add(chip);
        }
        SystemPanel.Children.Add(Right(Ui.Card("POWERSHELL И PATH", Ui.VStack(8,
            Row("pwsh в PATH:", null, _inPath), _chips["path"]),
            "Фактический результат поиска pwsh.exe по PATH новой консоли. Отметка применяется при установке или переустановке MSI.")));
        _install = B("УСТАНОВИТЬ", () => _ = Actions.InstallAsync(Id), "run",
            "Ставит PowerShell 7 из самого свежего MSI в Download (нет его — сначала скачивает) с отмеченными опциями. Та же версия уже стоит — доустанавливает опции к ней (REINSTALL=ALL). Всё уже так — ничего не делает.\n" +
            "msiexec работает с правами администратора: Windows спросит их.");
        _reinstall = B("ПЕРЕУСТАНОВИТЬ", () => _ = Actions.InstallAsync(Id, true), "warn", "То же, но и тогда, когда версия и опции уже такие: пакет ставится заново поверх.");
        SystemPanel.Children.Add(Right(Ui.Card("ОПЦИИ УСТАНОВКИ", Ui.VStack(8, chips, _optionsNote, Ui.Wrap(_install, _reinstall)),
            "Опции — публичные свойства MSI; их имена прочитаны из самого пакета, а не выдуманы. Выбор переживает обновления: пакет хранит его в PREVIOUS_* и подставляет при следующей установке — " +
            "кто бы её ни делал, Microsoft Update или WinGet. Что включено сейчас, программа читает там, куда пишет сам установщик: HKLM\\SOFTWARE\\Microsoft\\PowerShellCore\\InstallerProperties.")));

        // ------------------------------------------------ portable
        PortablePanel.Children.Add(Right(FolderCard("pwsh.portable", () => PowerShellKit.PortableDir(s), Paths.PortableDefault("PowerShell"),
            "Папка портативного PowerShell. Подходит пустая папка или папка, где он уже развёрнут. Пусто — Portable\\PowerShell рядом с программой.")));
        _porStart = Ui.Btn("ЗАПУСТИТЬ", () => Actions.Start(Id), "small", "Открыть портативный PowerShell в отдельном окне консоли.");
        var check2 = Ui.Btn("ПРОВЕРИТЬ", () => _ = Versions.CheckAsync(true), "small", "Спросить GitHub, какая версия последняя. Ответ хранится шесть часов.");
        var porDownload = B("СКАЧАТЬ ZIP", () => _ = DownloadAsync(true), "small", "Скачать zip последней версии в папку Download, со сверкой суммы SHA-256 из релиза.");
        var downloads2 = Ui.Btn("ПАПКА ЗАГРУЗОК", () => Exec.Open(Paths.Downloads), "small", "Открыть папку Download.");
        _deploy = B("РАЗВЕРНУТЬ", () => _ = Actions.InstallAsync(Id), "run",
            "Распаковывает самый свежий zip из Download (нет его — сначала скачивает) в папку выше. Прежняя сборка в этой папке заменяется целиком; запущенную заменить нельзя.");
        PortableRemoval = _remove = B("В КОРЗИНУ", () => _ = RemoveFolderAsync(PowerShellKit.PortableDir(s), "pwsh.exe", "pwsh"), "danger", "Переместить папку портативного PowerShell в Корзину.");
        PortablePanel.Children.Add(Ui.Card("СОСТОЯНИЕ", Ui.VStack(8,
                Row("Развёрнуто:", _porInstalled.Dot, _porInstalled.Text, _porStart),
                Row("Последняя:", _porLatest.Dot, _porLatest.Text, check2),
                Row("Загрузки:", null, _porFile, porDownload, downloads2)),
            "Портативный PowerShell 7 в папке выше: что там лежит, какая версия последняя и какой zip в Download.",
            right: Links(("РЕЛИЗЫ", "https://github.com/PowerShell/PowerShell/releases", "Релизы PowerShell на GitHub.", "brand:github"))));
        PortablePanel.Children.Add(DeployCard(
            Ui.Note("Портативной сборке не нужны ни установка, ни права администратора. Профиль и модули пользователя она берёт из «Документов», как и установленная; в PATH её нет — запуск полным путём или кнопкой ЗАПУСТИТЬ."),
            Ui.Wrap(_deploy)));

        // ------------------------------------------------ shared: the profile
        _profileApply = B("ПЕРЕНЕСТИ ПРОФИЛЬ", () => Session.Quick(Lang.T("PowerShell: профиль Audion"), PowerShellKit.ApplyProfile), "run",
            "Кладёт профиль Audion (Presets\\PowerShell) в Documents\\PowerShell\\Microsoft.PowerShell_profile.ps1. Прежний профиль откладывается рядом с датой в имени. Действует в новых окнах PowerShell 7 — и установленного, и портативного.");
        _profileCapture = B("ВЗЯТЬ С МАШИНЫ", () => Session.Quick(Lang.T("PowerShell: беру профиль с машины"), PowerShellKit.CaptureProfile), "small",
            "Профиль PowerShell 7 этой машины становится набором. Прежний набор откладывается рядом с датой в имени.");
        var openPreset = Ui.Btn("ОТКРЫТЬ ФАЙЛ", () => { if (File.Exists(PowerShellKit.PresetProfile)) Exec.OpenText(PowerShellKit.PresetProfile); }, "small", "Открыть профиль набора в Блокноте.");
        var openProfile = Ui.Btn("ОТКРЫТЬ ПРОФИЛЬ", () => { if (File.Exists(PowerShellKit.ProfilePath)) Exec.OpenText(PowerShellKit.ProfilePath); else Session.Notify(Lang.T("Профиля на этой машине нет"), Level.Note); }, "small",
            "Открыть профиль этой машины в Блокноте.");
        var profileBox = SettingsBox("Настройки автора: профиль Audion",
            "При установке и развёртывании класть профиль Audion (Presets\\PowerShell) в Documents\\PowerShell; прежний откладывается рядом с датой в имени. Снять — PowerShell 7 ставится чистым, профиль на машине не трогается.",
            () => s.Option("pwsh.profile", true), on => s.SetOption("pwsh.profile", on, true));
        SharedPanel.Children.Add(Right(Ui.Card("ПРОФИЛЬ POWERSHELL", Ui.VStack(8,
                Row("Профиль:", _profile.Dot, _profile.Text),
                profileBox,
                Ui.Wrap(_profileApply, _profileCapture, openPreset, openProfile)),
            "Профиль PowerShell 7 — скрипт, который выполняется в начале каждого окна: кодировка UTF-8, подсказки PSReadLine из истории списком, поиск по истории стрелками. Общий для установленного и портативного PowerShell.")));
    }

    static string Id => PowerShellKit.Id;

    static void Open(string folder) { if (Directory.Exists(folder)) Exec.Open(folder); else Session.Notify(Lang.F("Папки нет: {0}", folder), Level.Note); }

    async System.Threading.Tasks.Task DownloadAsync(bool portable)
    {
        if (Portable != portable) return;
        await Actions.DownloadAsync(Id);
    }

    protected override object Read()
    {
        var s = Session.Settings;
        var portableMode = s.Mode(Id);
        // both modes are shown from one reading: the state of the other mode is read as if it were chosen
        var system = PowerShellKit.State(Clone(s, "system"));
        var portable = PowerShellKit.State(Clone(s, "portable"));
        var profile = PowerShellKit.ProfilePath;
        var there = File.Exists(PowerShellKit.PresetProfile);
        var same = there && File.Exists(profile) && File.ReadAllText(profile) == File.ReadAllText(PowerShellKit.PresetProfile);
        var text = File.Exists(profile) ? Lang.F("{0} · {1}, изменён {2:dd.MM.yyyy HH:mm}", profile, Kit.Size(new FileInfo(profile).Length), File.GetLastWriteTime(profile)) : Lang.F("нет: {0}", profile);
        return new Snapshot(system, portable, PowerShellKit.Enabled(), PowerShellKit.Recorded(), text, same, there, Exec.Which("pwsh.exe"));
    }

    /// <summary>The settings with another mode of this section: the state of the mode not chosen is read the same way.</summary>
    internal static Settings Clone(Settings s, string mode)
    {
        var copy = new Settings { Folders = s.Folders, Options = s.Options, VsCodeKind = s.VsCodeKind, PythonLine = s.PythonLine, PythonPrimary = s.PythonPrimary, ExtensionsOn = s.ExtensionsOn, ExtensionsOff = s.ExtensionsOff };
        foreach (var (k, v) in s.Modes) copy.Modes[k] = v;
        copy.Modes[PowerShellKit.Id] = copy.Modes[TerminalKit.Id] = copy.Modes[PythonKit.Id] = copy.Modes[VsCodeKit.Id] = mode;
        return copy;
    }

    protected override void Show(object snapshot)
    {
        var snap = (Snapshot)snapshot;
        _snap = snap;
        var s = Session.Settings;
        void Paint((Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text) light, string ink, string text) { Ui.SetDot(light.Dot, ink); light.Text.Text = text; }

        Paint(_sysInstalled, VersionInk(snap.System), InstalledText(snap.System, "не установлен"));
        Paint(_sysLatest, snap.System.Latest.Length == 0 ? "CrumbInk" : "SeaInk", LatestText(snap.System, "LTS, MSI"));
        _inPath.Text = snap.InPath ?? Lang.T("нет");
        _sysFile.Text = DownloadedText(snap.System);
        Paint(_porInstalled, VersionInk(snap.Portable), InstalledText(snap.Portable, "не развёрнут"));
        Paint(_porLatest, snap.Portable.Latest.Length == 0 ? "CrumbInk" : "SeaInk", LatestText(snap.Portable, "GitHub"));
        _porFile.Text = DownloadedText(snap.Portable);

        var changes = new List<string>();
        foreach (var o in PowerShellKit.Options)
        {
            var wanted = PowerShellKit.Wanted(s, o, snap.Recorded);
            var now = snap.Enabled.TryGetValue(o.Id, out var e) && e;
            _chips[o.Id].IsChecked = wanted;
            ToolTip.SetTip(_chips[o.Id], Lang.T(o.Tip) + "\n\n" + (snap.System.Installed ? Lang.F("Сейчас: {0}.", now ? Lang.T("включено") : Lang.T("выключено")) : Lang.T("PowerShell 7 ещё не установлен.")));
            if (snap.System.Installed && wanted != now) changes.Add(Lang.T(o.Label) + (wanted ? " +" : " −"));
        }
        var on = snap.Enabled.Count(x => x.Value);
        _optionsNote.Text = !snap.System.Installed ? Lang.T("Опции применятся при установке.")
            : changes.Count == 0 ? Lang.F("Сейчас включено {0} из {1} — так, как отмечено.", on, PowerShellKit.Options.Length)
            : Lang.F("Сейчас включено {0} из {1}. УСТАНОВИТЬ изменит: {2}", on, PowerShellKit.Options.Length, string.Join(", ", changes));

        foreach (var b in _busyButtons) b.IsEnabled = Free;
        foreach (var c in _chips.Values) c.IsEnabled = Free;
        _sysStart.IsEnabled = snap.System.Installed;
        _porStart.IsEnabled = snap.Portable.Installed;
        _remove.IsEnabled = Free && Directory.Exists(PowerShellKit.PortableDir(s));
        Ui.SetLabel(_install, Lang.T(!snap.System.Installed ? "УСТАНОВИТЬ" : snap.System.Newer == true ? "ОБНОВИТЬ" : "УСТАНОВИТЬ"));
        Ui.SetLabel(_deploy, Lang.T(!snap.Portable.Installed ? "РАЗВЕРНУТЬ" : snap.Portable.Newer == true ? "ОБНОВИТЬ" : "РАЗВЕРНУТЬ ЗАНОВО"));
        Ui.SetDot(_profile.Dot, snap.ProfileSame ? "Run" : "CrumbInk");
        _profile.Text.Text = snap.Profile + (snap.ProfileSame ? Lang.T(" · как в наборе") : "");
        _profileApply.IsEnabled = Free && snap.PresetThere;
        _profileCapture.IsEnabled = Free && File.Exists(PowerShellKit.ProfilePath);
    }
}
