using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

/// <summary>
/// GIT. For the system: the Git for Windows installer with the choices of its wizard; portable: PortableGit in a folder. Shared: GitHub CLI
/// (installed in the mode of the page, with its sign-in) and the Audion settings of Git.
/// </summary>
public sealed class GitView : KitView
{
    sealed record Snapshot(KitState System, KitState Portable, string GhExe, string GhVersion, string GhLatest, bool GhSigned,
        List<(string Key, string Value)> Preset, Dictionary<string, string> Global, string Git);

    readonly (Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text) _sysInstalled = Light(), _sysLatest = Light(), _porInstalled = Light(), _porLatest = Light(),
        _gh = Light(), _ghSigned = Light();
    readonly TextBlock _sysFile = Ui.Text(""), _porFile = Ui.Text(""), _presetNote = Ui.Note("");
    readonly StackPanel _keys = new() { Spacing = 2 };
    readonly List<Button> _busyButtons = new();
    readonly List<ToggleButton> _chips = new();
    readonly Button _sysStart, _install, _reinstall, _porStart, _deploy, _remove, _ghInstall, _ghIn, _ghOut, _apply, _capture;

    public GitView() : base(GitKit.Id,
        "Git for Windows для всей машины", "Git for Windows из релиза на GitHub для всей машины — с галочками мастера установщика: Git в PATH, редактор VS Code, ветка main, менеджер паролей, сертификаты Windows, меню Проводника. Нужны права администратора: Windows спросит их при установке.",
        "PortableGit в папку", "Портативный Git: самораспаковывающийся PortableGit того же релиза — Git, Git Bash и всё нужное в одной папке, ничего не ставится и не требует прав.")
    {
        var s = Session.Settings;
        Button B(string text, Action click, string? classes, string tip) { var b = Ui.Btn(text, click, classes, tip); _busyButtons.Add(b); return b; }
        var releases = Links(("РЕЛИЗЫ", "https://github.com/git-for-windows/git/releases", "Релизы Git for Windows на GitHub.", "brand:github"));

        // ------------------------------------------------ for the system
        _sysStart = Ui.Btn("ЗАПУСТИТЬ", () => Actions.Start(Id), "small", "Открыть Git Bash установленного Git.");
        var check = Ui.Btn("ПРОВЕРИТЬ", () => _ = Versions.CheckAsync(true), "small", "Спросить GitHub, какая версия последняя. Ответ хранится шесть часов.");
        var sysDownload = B("СКАЧАТЬ УСТАНОВЩИК", () => { if (!Portable) _ = Actions.DownloadAsync(Id); }, "small", "Скачать установщик Git for Windows (Git-…-64-bit.exe) последней версии в папку Download, со сверкой суммы SHA-256 из релиза.");
        var downloads = Ui.Btn("ПАПКА ЗАГРУЗОК", () => Exec.Open(Paths.Downloads), "small", "Открыть папку Download.");
        SystemPanel.Children.Add(Ui.Card("СОСТОЯНИЕ", Ui.VStack(8,
                Row("Установлено:", _sysInstalled.Dot, _sysInstalled.Text, _sysStart),
                Row("Последняя:", _sysLatest.Dot, _sysLatest.Text, check),
                Row("Загрузки:", null, _sysFile, sysDownload, downloads)),
            "Git на машине, последняя версия Git for Windows на GitHub и установщик в Download.", right: releases));

        var choices = new WrapPanel();
        foreach (var c in GitKit.Choices)
        {
            var choice = c;
            var chip = OptionChip(c.Label, c.Tip, () => GitKit.Wanted(s, choice), on => s.SetOption("git." + choice.Id, on, choice.OnByDefault));
            _chips.Add(chip); choices.Children.Add(chip);
        }
        _install = B("УСТАНОВИТЬ", () => _ = Actions.InstallAsync(Id), "run",
            "Ставит Git for Windows из самого свежего установщика в Download (нет его — сначала скачивает) с отмеченными галочками мастера, затем кладёт настройки Audion. Последняя версия уже стоит — установщик не запускается. Windows спросит права администратора.");
        _reinstall = B("ПЕРЕУСТАНОВИТЬ", () => _ = Actions.InstallAsync(Id, true), "warn", "То же, но установщик запускается и тогда, когда эта версия уже стоит: так меняются галочки мастера у стоящего Git.");
        SystemPanel.Children.Add(Right(Ui.Card("УСТАНОВКА", Ui.VStack(8, choices, Ui.Wrap(_install, _reinstall)),
            "Установщик Git for Windows — Inno Setup; каждая страница его мастера задаётся ключом /o:Имя=Значение (имена — из его install.iss), компоненты — /COMPONENTS. Остальное как предлагает мастер: OpenSSH, MinTTY, git pull со слиянием.")));

        // ------------------------------------------------ portable
        PortablePanel.Children.Add(Right(FolderCard("git.portable", () => GitKit.PortableDir(s), Paths.PortableDefault("Git"),
            "Папка портативного Git. Подходит пустая папка или папка, где он уже развёрнут. Пусто — Portable\\Git рядом с программой.")));
        _porStart = Ui.Btn("ЗАПУСТИТЬ", () => Actions.Start(Id), "small", "Открыть Git Bash портативного Git.");
        var check2 = Ui.Btn("ПРОВЕРИТЬ", () => _ = Versions.CheckAsync(true), "small", "Спросить GitHub, какая версия последняя.");
        var porDownload = B("СКАЧАТЬ", () => { if (Portable) _ = Actions.DownloadAsync(Id); }, "small", "Скачать PortableGit (…-64-bit.7z.exe) последней версии в папку Download, со сверкой суммы SHA-256.");
        var downloads2 = Ui.Btn("ПАПКА ЗАГРУЗОК", () => Exec.Open(Paths.Downloads), "small", "Открыть папку Download.");
        _deploy = B("РАЗВЕРНУТЬ", () => _ = Actions.InstallAsync(Id), "run",
            "Распаковывает самый свежий PortableGit из Download (нет его — сначала скачивает) рядом с папкой выше и ставит на её место, затем кладёт настройки Audion. Запущенный Git заменить нельзя.");
        PortableRemoval = _remove = B("В КОРЗИНУ", () => _ = RemoveFolderAsync(GitKit.PortableDir(s), "git-bash.exe", "git", "bash", "mintty"), "danger", "Переместить папку портативного Git в Корзину.");
        PortablePanel.Children.Add(Ui.Card("СОСТОЯНИЕ", Ui.VStack(8,
                Row("Развёрнуто:", _porInstalled.Dot, _porInstalled.Text, _porStart),
                Row("Последняя:", _porLatest.Dot, _porLatest.Text, check2),
                Row("Загрузки:", null, _porFile, porDownload, downloads2)),
            "Портативный Git в папке выше, последняя версия на GitHub и PortableGit в Download.",
            right: Links(("РЕЛИЗЫ", "https://github.com/git-for-windows/git/releases", "Релизы Git for Windows на GitHub.", "brand:github"))));
        PortablePanel.Children.Add(DeployCard(
            Ui.Note("Портативный Git не в PATH: запуск — git-bash.exe в его папке или полным путём к cmd\\git.exe. Глобальные настройки (~\\.gitconfig) у него общие с установленным."),
            Ui.Wrap(_deploy)));

        // ------------------------------------------------ shared: GitHub CLI, the settings of Git
        _ghInstall = B("УСТАНОВИТЬ", () => _ = Session.RunAsync(Lang.T("GitHub CLI: установить"), async (progress, stoppable, cancel) => await GhKit.InstallAsync(s, progress, stoppable, cancel)), "run",
            "Ставит GitHub CLI в режиме этой страницы: в систему — MSI релиза (Windows спросит права администратора), портативно — zip в Portable\\GitHub CLI. Файл сверяется с суммами релиза. Последняя версия уже стоит — ничего не делает.");
        _ghIn = B("ВОЙТИ", () => { if (GhKit.SignIn(s)) Session.Notify(Lang.T("GitHub CLI: вход открыт в отдельном окне — нажмите Enter, введите код в браузере."), Level.Note); }, "small link",
            "Вход в GitHub через браузер (OAuth): в отдельном окне консоли gh покажет одноразовый код и попросит нажать Enter, в браузере код вводится на github.com/login/device. Git после этого ходит на GitHub по HTTPS с этим входом.");
        _ghOut = B("ВЫЙТИ", () => GhKit.SignOut(s), "small", "Выход из GitHub в GitHub CLI (gh auth logout) — в отдельном окне: gh может спросить, из какой учётной записи выйти.");
        SharedPanel.Children.Add(Ui.Card("GITHUB CLI", Ui.VStack(8,
                Row("Установлено:", _gh.Dot, _gh.Text, _ghInstall),
                Row("Вход:", _ghSigned.Dot, _ghSigned.Text, _ghIn, _ghOut)),
            "GitHub CLI (gh): репозитории, pull request, релизы и действия GitHub из консоли. Ставится в режиме этой страницы; вход — OAuth в браузере.",
            right: Links(("CLI.GITHUB.COM", "https://cli.github.com", "GitHub CLI: руководство.", "brand:github"))));

        _apply = B("ПЕРЕНЕСТИ НАСТРОЙКИ", () => { var git = GitExe(); _ = Session.RunAsync(Lang.T("Git: перенести настройки"), (_, _, _) => { GitKit.ApplySettings(git); return System.Threading.Tasks.Task.CompletedTask; }); }, "run",
            "Ставит ключи набора в глобальные настройки Git (git config --global) по одному; остальное в ~\\.gitconfig — имя, почта, вход — остаётся. Прежний ~\\.gitconfig откладывается рядом с датой в имени.");
        _capture = B("ВЗЯТЬ С МАШИНЫ", () => { var git = GitExe(); _ = Session.RunAsync(Lang.T("Git: взять настройки с машины"), (_, _, _) => { GitKit.CaptureSettings(git); return System.Threading.Tasks.Task.CompletedTask; }); }, "small",
            "Глобальные настройки Git этой машины становятся набором — без личного и машинного (user, credential, url, http, safe.directory и всё, где похоже на адрес с логином или токен). Прежний набор откладывается рядом.");
        var edit = Ui.Btn("ОТКРЫТЬ ФАЙЛ", () => { if (File.Exists(GitKit.Preset)) Exec.OpenText(GitKit.Preset); }, "small", "Открыть набор (Presets\\Git\\gitconfig) в Блокноте.");
        var settingsBox = SettingsBox("Настройки автора: gitconfig Audion",
            "После установки и развёртывания ставить ключи набора (Presets\\Git\\gitconfig) в глобальные настройки Git; имя, почта и вход остаются. Снять — Git ставится чистым, ~\\.gitconfig не трогается.",
            () => s.Option("git.settings", true), on => s.SetOption("git.settings", on, true));
        _chips.Add(settingsBox);
        SharedPanel.Children.Add(Right(Ui.Card("НАСТРОЙКИ GIT", Ui.VStack(8, _presetNote, _keys, settingsBox, Ui.Wrap(_apply, _capture, edit)),
            "Набор Presets\\Git\\gitconfig: ключи, которые ставятся в глобальные настройки Git. Рядом с каждым — что действует у вас сейчас (системные настройки Git и ~\\.gitconfig): зелёный — так же, оранжевый — иначе или нет.")));
    }

    static string Id => GitKit.Id;

    string GitExe()
    {
        var s = Session.Settings;
        var mine = Portable ? GitKit.PortableExe(s) : GitKit.SystemExe;
        return File.Exists(mine) ? mine : File.Exists(GitKit.SystemExe) ? GitKit.SystemExe : Exec.Which("git.exe") ?? mine;
    }

    protected override object Read()
    {
        var s = Session.Settings;
        var git = GitExe();
        var gh = GhKit.Exe(s);
        return new Snapshot(GitKit.State(PowerShellView.Clone(s, "system")), GitKit.State(PowerShellView.Clone(s, "portable")),
            gh, GhKit.VersionOf(gh), Versions.Of("gh"), GhKit.SignedIn, GitKit.PresetKeys(File.Exists(git) ? git : null),
            File.Exists(git) ? GitKit.EffectiveKeys(git) : new(), git);
    }

    protected override void Show(object snapshot)
    {
        var snap = (Snapshot)snapshot;
        var s = Session.Settings;
        void Paint((Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text) light, string ink, string text) { Ui.SetDot(light.Dot, ink); light.Text.Text = text; }

        Paint(_sysInstalled, VersionInk(snap.System), InstalledText(snap.System, "не установлен"));
        Paint(_sysLatest, snap.System.Latest.Length == 0 ? "CrumbInk" : "SeaInk", LatestText(snap.System, "GitHub"));
        _sysFile.Text = DownloadedText(snap.System);
        Paint(_porInstalled, VersionInk(snap.Portable), InstalledText(snap.Portable, "не развёрнут"));
        Paint(_porLatest, snap.Portable.Latest.Length == 0 ? "CrumbInk" : "SeaInk", LatestText(snap.Portable, "GitHub"));
        _porFile.Text = DownloadedText(snap.Portable);

        var ghNewer = Versions.Newer(snap.GhVersion, snap.GhLatest);
        Paint(_gh, snap.GhExe.Length == 0 ? "UpdateInk" : ghNewer == true ? "UpdateInk" : ghNewer == false ? "Run" : "CrumbInk",
            snap.GhExe.Length == 0 ? (snap.GhLatest.Length > 0 ? Lang.F("не установлен · последняя {0}", snap.GhLatest) : Lang.T("не установлен"))
            : ghNewer == true ? Lang.F("{0} → {1} — {2}", snap.GhVersion, snap.GhLatest, snap.GhExe) : Lang.F("{0} — {1}", snap.GhVersion, snap.GhExe));
        Paint(_ghSigned, snap.GhSigned ? "Run" : "CrumbInk", snap.GhSigned ? Lang.T("вход выполнен (github.com)") : Lang.T("вход не выполнен"));
        Ui.SetLabel(_ghInstall, Lang.T(snap.GhExe.Length == 0 ? "УСТАНОВИТЬ" : ghNewer == true ? "ОБНОВИТЬ" : "УСТАНОВИТЬ"));

        _keys.Children.Clear();
        var same = 0;
        foreach (var (key, value) in snap.Preset)
        {
            var now = snap.Global.TryGetValue(key, out var v) ? v : null;
            if (now == value) same++;
            var text = Ui.Text(now == value ? $"{key} = {value}" : now == null ? Lang.F("{0} = {1} · у вас нет", key, value) : Lang.F("{0} = {1} · у вас {2}", key, value, now), "mono");
            text.FontSize = 11;
            var row = Ui.HStack(8, Ui.Dot(now == value ? "Run" : "UpdateInk", 7), text);
            _keys.Children.Add(row);
        }
        Lang.Walk(_keys);
        _presetNote.Text = snap.Preset.Count == 0 ? Lang.T("Набор пуст или Git не найден.")
            : Lang.F("В наборе ключей: {0}; у вас так же: {1}. Git: {2}", snap.Preset.Count, same, snap.Git);

        foreach (var b in _busyButtons) b.IsEnabled = Free;
        foreach (var c in _chips) c.IsEnabled = Free;
        _sysStart.IsEnabled = snap.System.Installed;
        _porStart.IsEnabled = snap.Portable.Installed;
        _remove.IsEnabled = Free && Directory.Exists(GitKit.PortableDir(s));
        _ghIn.IsEnabled = Free && snap.GhExe.Length > 0;
        _ghOut.IsEnabled = Free && snap.GhExe.Length > 0 && snap.GhSigned;
        _apply.IsEnabled = _capture.IsEnabled = Free && File.Exists(snap.Git);
        Ui.SetLabel(_install, Lang.T(!snap.System.Installed ? "УСТАНОВИТЬ" : snap.System.Newer == true ? "ОБНОВИТЬ" : "УСТАНОВИТЬ"));
        Ui.SetLabel(_deploy, Lang.T(!snap.Portable.Installed ? "РАЗВЕРНУТЬ" : snap.Portable.Newer == true ? "ОБНОВИТЬ" : "РАЗВЕРНУТЬ ЗАНОВО"));
    }
}
