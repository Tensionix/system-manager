using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

/// <summary>
/// PYTHON, with the line chosen under the title - 3.12, 3.13 or 3.14: every line has its own folder, its own installer and archive and its
/// own latest version, and the lines stand side by side. For the system: the python.org installer with the keys of the old kit, what is in
/// the system after it (every Python, the launcher, which python answers, the Store stubs) and pip of every Python. Portable: python.org's
/// full archive in a folder of the line.
/// </summary>
public sealed class PythonView : KitView
{
    sealed record Snapshot(KitState System, KitState Portable, List<PythonKit.Installed> Pythons, string? Launcher, string? InPath, bool Stub,
        string? InPath3, bool Stub3, string? Pip, string? PyDefault, List<string> Stubs);

    readonly (Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text) _sysInstalled = Light(), _sysLatest = Light(), _porInstalled = Light(), _porLatest = Light();
    readonly TextBlock _sysFile = Ui.Text(""), _porFile = Ui.Text(""), _launcher = Ui.Text(""), _inPath = Ui.Text(""), _inPath3 = Ui.Text(""), _stubs = Ui.Text("");
    readonly TextBlock _primary = Ui.Text(""), _pipPath = Ui.Text(""), _pyDefault = Ui.Text("");
    readonly Ui.ChipGroup _primaryChoice;
    readonly Avalonia.Controls.Shapes.Ellipse _inPathDot = Ui.Dot("CrumbInk"), _inPath3Dot = Ui.Dot("CrumbInk");
    readonly StackPanel _pythons = new() { Spacing = 4 };
    readonly List<Button> _busyButtons = new();
    readonly List<ToggleButton> _chips = new();
    readonly List<Ui.ChipGroup> _lines = new();
    // the folder of every line; the one of the chosen line is shown
    readonly Dictionary<string, Control> _targets = new(), _portables = new();
    readonly Button _sysStart, _porStart, _install, _reinstall, _pipAll, _deploy, _pipPortable, _remove, _setPrimary;

    public PythonView() : base(PythonKit.Id,
        "установщик python.org для всех", "Каждая версия Python ставится в свою папку. В PATH автоматически добавляется только основная версия. При установке Windows спросит права администратора.",
        "полный zip python.org в папку", "Портативный Python: полный архив python.org (тот, что берёт установщик Python Install Manager) распаковывается в папку своей версии — весь Python с pip, ничего не ставится и не пишется в реестр.")
    {
        var s = Session.Settings;
        Button B(string text, Action click, string? classes, string tip) { var b = Ui.Btn(text, click, classes, tip); _busyButtons.Add(b); return b; }
        var site = Links(("PYTHON.ORG", "https://www.python.org/downloads/windows/", "Python для Windows на python.org.", "external-link"));

        // ------------------------------------------------ for the system
        _sysStart = Ui.Btn("ЗАПУСТИТЬ", () => Actions.Start(Id), "small", "Открыть установленный Python выбранной версии в отдельном окне консоли.");
        var check = Ui.Btn("ПРОВЕРИТЬ", () => _ = Versions.CheckAsync(true), "small",
            "Спросить python.org, какой выпуск каждой версии последний с установщиком для Windows. Новее 3.12.10 python.org выпускает 3.12 только исходниками — установщика у них нет.");
        var sysDownload = B("СКАЧАТЬ УСТАНОВЩИК", () => { if (!Portable) _ = Actions.DownloadAsync(Id); }, "small", "Скачать установщик последнего выпуска выбранной версии (python-3.N.M-amd64.exe) в папку Download.");
        var downloads = Ui.Btn("ПАПКА ЗАГРУЗОК", () => Exec.Open(Paths.Downloads), "small", "Открыть папку Download.");
        _pipAll = B("ОБНОВИТЬ PIP У ВСЕХ", () => _ = Session.RunAsync(Lang.T("pip: обновление у всех Python"), async (_, _, cancel) => await PythonKit.UpgradeAllPipAsync(cancel)), "small",
            "Обновить pip у всех Python, которые знает лаунчер py, а не только у того, что первым в PATH: когда рядом стоят несколько версий, обновляются все. Где писать нельзя без прав, Windows спросит их. " +
            "Встроенные рантаймы внутри проектов Audion сюда не входят: в них pip нет и быть не должно.");
        var path = PythonKit.Options.First(o => o.Id == "path");
        var pathChoice = OptionChip(path.Label, path.Tip, () => PythonKit.Wanted(s, "path"),
            on => s.SetOption("python.path", on, path.OnByDefault));
        _chips.Add(pathChoice);
        _primaryChoice = new Ui.ChipGroup(PythonKit.Lines.Select(l => (l,l,(string?)null)),PythonKit.PrimaryLine(s),true);
        Avalonia.Automation.AutomationProperties.SetName(_primaryChoice.Panel, Lang.T("Основной Python"));
        _setPrimary = B("СДЕЛАТЬ ОСНОВНЫМ", () => _ = SetPrimaryAsync(), "small",
            "Поставить выбранную установленную версию первой в системном PATH и назначить её для команды py.");
        _primaryChoice.Changed += _ => _setPrimary.IsEnabled = Free && SelectedPrimaryIsInstalled();
        SystemPanel.Children.Add(Ui.Card("ОСНОВНОЙ PYTHON И PATH", Ui.VStack(8,
                Row("Первый в PATH:", _inPathDot, _inPath),
                Row("Команда py:", null, _pyDefault),
                Row("В Dev Manager:", null, _primary),
                Ui.Wrap(_primaryChoice.Panel, _setPrimary),
                Ui.Note("Выбор версии для установки ниже не меняет приоритет."),
                pathChoice),
            "Выбор основной версии действует на команды без номера. Другие версии доступны через py с номером версии."));

        SystemPanel.Children.Add(Ui.Card("СОСТОЯНИЕ", Ui.VStack(8,
                Lines(),
                Row("Установлено:", _sysInstalled.Dot, _sysInstalled.Text, _sysStart),
                Row("Последняя:", _sysLatest.Dot, _sysLatest.Text, check),
                Row("Загрузки:", null, _sysFile, sysDownload, downloads)),
            "Python выбранной версии на машине, последний её выпуск с установщиком на python.org и установщик в Download.", right: site));

        SystemPanel.Children.Add(Ui.Card("В СИСТЕМЕ", Ui.VStack(8,
                _pythons,
                Row("Лаунчер py:", null, _launcher),
                Ui.Wrap(_pipAll))));

        SystemPanel.Children.Add(Right(Ui.Card("КОМАНДЫ WINDOWS", Ui.VStack(8,
                Row("python3 в PATH:", _inPath3Dot, _inPath3),
                Row("pip в PATH:", null, _pipPath),
                Row("Заглушки Магазина:", null, _stubs)))));

        var targets = new Panel();
        foreach (var line in PythonKit.Lines)
        {
            var l = line;
            var field = FolderField(PythonKit.TargetKey(l), () => s.Folder(PythonKit.TargetKey(l), PythonKit.TargetDefault(l)), PythonKit.TargetDefault(l),
                "Куда ставить Python этой версии. По умолчанию — C:\\Python и номер версии без точки (C:\\Python314), а не Program Files: в Program Files каждый pip install упирается в запрос прав, в своей папке — нет.");
            _targets[l] = field;
            targets.Children.Add(field);
        }
        var chips = new WrapPanel();
        foreach (var o in PythonKit.Options.Where(option => option.Id != "path"))
        {
            var option = o;
            var chip = OptionChip(o.Label, o.Tip, () => PythonKit.Wanted(s, option.Id), on => s.SetOption("python." + option.Id, on, option.OnByDefault));
            _chips.Add(chip);
            chips.Children.Add(chip);
        }
        _install = B("УСТАНОВИТЬ", () => _ = Actions.InstallAsync(Id), "run",
            "Ставит Python выбранной версии из самого свежего её установщика в Download (нет его — сначала скачивает), проверяет, какой python отвечает, и обновляет pip. " +
            "Эта версия уже стоит — установщик не запускается, остальное делается. Другие версии рядом не трогаются. Windows спросит права администратора.");
        _reinstall = B("ПЕРЕУСТАНОВИТЬ", () => _ = Actions.InstallAsync(Id, true), "warn", "То же, но установщик запускается и тогда, когда эта версия уже стоит.");
        SystemPanel.Children.Add(Right(Ui.Card("УСТАНОВКА", Ui.VStack(8, targets, chips, Ui.Wrap(_install, _reinstall)),
            "Ключи установщика python.org. Выпуск не прошит: берётся самый свежий установщик выбранной версии из Download.")));

        SystemRemoval = Ui.Btn("УДАЛИТЬ…", () => _ = ShowRemovalAsync(), icon: "trash");

        // ------------------------------------------------ portable
        // the folder cards of every version in one place of the column: the mode shows or hides the place, the version picks the card
        var folders = new Panel();
        foreach (var line in PythonKit.Lines)
        {
            var l = line;
            var card = FolderCard(PythonKit.PortableKey(l), () => s.Folder(PythonKit.PortableKey(l), PythonKit.PortableDefault(l)), PythonKit.PortableDefault(l),
                "Папка портативного Python этой версии. Подходит пустая папка или папка, где он уже развёрнут. Пусто — Portable\\Python (3.12) или Portable\\Python и номер версии без точки (Portable\\Python314) рядом с программой.");
            _portables[l] = card;
            folders.Children.Add(card);
        }
        PortablePanel.Children.Add(Right(folders));
        _porStart = Ui.Btn("ЗАПУСТИТЬ", () => Actions.Start(Id), "small", "Открыть портативный Python в отдельном окне консоли.");
        var check2 = Ui.Btn("ПРОВЕРИТЬ", () => _ = Versions.CheckAsync(true), "small", "Спросить python.org, какой выпуск каждой версии последний с архивом для Windows.");
        var porDownload = B("СКАЧАТЬ ZIP", () => { if (Portable) _ = Actions.DownloadAsync(Id); }, "small", "Скачать полный архив последнего выпуска выбранной версии (python-3.N.M-amd64.zip) в папку Download.");
        var downloads2 = Ui.Btn("ПАПКА ЗАГРУЗОК", () => Exec.Open(Paths.Downloads), "small", "Открыть папку Download.");
        var doc = OptionChip("ДОКУМЕНТАЦИЯ", "Распаковывать и папку Doc (документация Python на диске). По умолчанию нет — есть docs.python.org.",
            () => PythonKit.Wanted(s, "doc"), on => s.SetOption("python.doc", on, false));
        var pip = OptionChip("ОБНОВИТЬ PIP", "После распаковки обновить pip до свежего.", () => PythonKit.Wanted(s, "pip"), on => s.SetOption("python.pip", on, true));
        _chips.Add(doc); _chips.Add(pip);
        _deploy = B("РАЗВЕРНУТЬ", () => _ = Actions.InstallAsync(Id), "run",
            "Распаковывает самый свежий архив выбранной версии из Download (нет его — сначала скачивает) в её папку выше. При обновлении ваши пакеты (Lib\\site-packages и Scripts) переходят в новую сборку: выпуски одной версии совместимы между собой.");
        _pipPortable = B("ОБНОВИТЬ PIP", () => _ = Session.RunAsync(Lang.T("pip: портативный Python"), async (_, _, cancel) =>
            await PythonKit.UpgradePipAsync(Path.Combine(PythonKit.PortableDir(s), "python.exe"), cancel)), "small", "Обновить pip портативного Python.");
        PortableRemoval = _remove = B("В КОРЗИНУ", () => _ = RemoveFolderAsync(PythonKit.PortableDir(s), "python.exe", "python", "pythonw"), "danger",
            "Переместить папку портативного Python в Корзину вместе с установленными в него пакетами.");
        PortablePanel.Children.Add(Ui.Card("СОСТОЯНИЕ", Ui.VStack(8,
                Lines(),
                Row("Развёрнуто:", _porInstalled.Dot, _porInstalled.Text, _porStart, _pipPortable),
                Row("Последняя:", _porLatest.Dot, _porLatest.Text, check2),
                Row("Загрузки:", null, _porFile, porDownload, downloads2)),
            "Портативный Python выбранной версии в его папке выше, последний её выпуск с архивом на python.org и архив в Download.",
            right: Links(("PYTHON.ORG", "https://www.python.org/downloads/windows/", "Python для Windows на python.org.", "external-link"))));
        PortablePanel.Children.Add(DeployCard(
            Ui.Wrap(doc, pip),
            Ui.Note("Портативный Python не пишет в реестр: лаунчер py его не видит, запуск — полным путём к python.exe. Окружение под задачу: python -m venv .venv."),
            Ui.Wrap(_deploy)));
    }

    static string Id => PythonKit.Id;

    /// <summary>The row of the versions: the one the page works with. The same choice stands in both modes.</summary>
    Control Lines()
    {
        var s = Session.Settings;
        var group = new Ui.ChipGroup(PythonKit.Lines.Select(l => (l, l, (string?)LineTip(l))), PythonKit.Line(s), true);
        group.Changed += id => { s.PythonLine = id; s.Save(); Session.Changed(); };
        _lines.Add(group);
        return Ui.HStack(10, Ui.Text("Версия для установки:", "caption"), group.Panel);
    }

    bool SelectedPrimaryIsInstalled() => PythonPath.MachineFolder(_primaryChoice.Selected) != null;

    async Task ShowRemovalAsync()
    {
        if (!Free || Portable || TopLevel.GetTopLevel(this) is not Window owner) return;
        var line = PythonKit.Line(Session.Settings);
        var dialog = RemovalDialog(line, out var skip);
        switch (await dialog.ShowDialog<string?>(owner))
        {
            case "single": await RemoveLineAsync(owner, line); break;
            case "audit": await ReviewCleanupAsync(true,false,false); break;
            case "preview": await ReviewCleanupAsync(false,skip.IsChecked == true,false); break;
            case "all": await ReviewCleanupAsync(false,skip.IsChecked == true,true); break;
        }
    }

    internal static Window RemovalDialog(string line, out CheckBox skip)
    {
        var dialog = new Window { Title = Lang.T("Удаление Python"), Width = 620, SizeToContent = SizeToContent.Height,
            CanResize = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        skip = new CheckBox { Content = Lang.T("Пропустить удаление через WinGet") };
        var note = Ui.Note(Lang.T("Очистка всех найденных версий, включая основную. Сначала сохрани чаты агентов. Для переноса нужен Python 3.12."));
        note.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        var single = Ui.Btn(Lang.F("УДАЛИТЬ PYTHON {0}…", line), () => dialog.Close("single"), icon:"trash");
        single.IsEnabled = PythonKit.Pythons().Any(p => p.Version == line);
        var content = Ui.VStack(12,
            Ui.Card("Python " + line, Ui.VStack(8,Ui.Note(Lang.T("Только выбранная версия через WinGet.")),single)),
            Ui.Card("PYTHON NUKE", Ui.VStack(8, note, skip, Ui.Wrap(
                Ui.Btn("АУДИТ", () => dialog.Close("audit")),
                Ui.Btn("ПРОБНЫЙ ПРОГОН", () => dialog.Close("preview")),
                Ui.Btn("УДАЛИТЬ ВСЁ…", () => dialog.Close("all"), "danger")))),
            Ui.Wrap(Ui.Btn("ЗАКРЫТЬ", () => dialog.Close("cancel"))));
        content.Margin = new Avalonia.Thickness(16);
        dialog.Content = content;
        Lang.Walk(dialog);
        return dialog;
    }

    static async Task RemoveLineAsync(Window owner, string line)
    {
        var matches = PythonKit.Pythons().Where(p => p.Version == line).ToArray();
        if (matches.Length != 1 || TerminalKit.Winget() is not { } winget)
        {
            if (await Dialogs.Confirm(owner,Lang.T("Нет WinGet или однозначной установки. Открыть список приложений Windows?"),"ОТКРЫТЬ"))
                Exec.Open("ms-settings:appsfeatures");
            return;
        }
        var message = Lang.F("Удалить только Python {0} через WinGet?",line) + "\n" + matches[0].Path;
        if (line == PythonKit.PrimaryLine(Session.Settings)) message += "\n" + Lang.T("Это основная версия Python. Выбери новую основную версию после удаления.");
        if (line == "3.12") message += "\n" + Lang.T("Для переноса чатов нужен Python 3.12.");
        if (!await Dialogs.Confirm(owner, message, "УДАЛИТЬ", true)) return;
        await Session.RunAsync("Python " + line, async (_, stop, cancel) =>
        {
            cancel.ThrowIfCancellationRequested();
            if (!matches.SequenceEqual(PythonKit.Pythons().Where(p => p.Version == line)))
                throw new InvalidOperationException(Lang.T("Список установок изменился."));
            stop(false);
            var result = await Exec.RunAsync(winget,PythonNuke.UninstallLineArgs(line),Log.Raw);
            if (!result.Ok || PythonKit.Pythons().Any(p => p.Version == line))
                throw new IOException(Lang.T("Удаление не подтверждено.") + " WinGet " + result.Code);
        });
    }

    async Task ReviewCleanupAsync(bool audit, bool skip, bool remove)
    {
        if (!Free || Portable || TopLevel.GetTopLevel(this) is not Window owner) return;
        PythonNuke.Plan? plan = null;
        if (!await Session.RunAsync("Python Nuke · " + Lang.T(audit ? "АУДИТ" : "ПРОБНЫЙ ПРОГОН"), async (_, _, cancel) =>
        {
            plan = await PythonNuke.Scan(audit,skip,cancel);
            Log.Info(Lang.F("Найдено пунктов: {0}", plan.Count));
        }) || plan == null || !owner.IsVisible) return;

        var dialog = new Window { Title = "Python Nuke · " + Lang.F("Найдено пунктов: {0}", plan.Count),
            Width = 690, SizeToContent = SizeToContent.Height, CanResize = false, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var summary = new TextBox { Text = plan.Summary, IsReadOnly = true, AcceptsReturn = true, MaxHeight = 224,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        ScrollViewer.SetVerticalScrollBarVisibility(summary, ScrollBarVisibility.Auto);
        var warning = Ui.Note(!remove || plan.Count == 0 ? Lang.T("Изменения не вносились.") :
            Lang.T("Закрой Python и сохрани данные. Удаление пакетов и правки реестра необратимы. Recycle — в Корзину, Protected — пропуск. Для подтверждения введи NUKE."));
        warning.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        var typed = new TextBox { PlaceholderText = "NUKE", IsVisible = remove && plan.Count > 0 };
        var submit = Ui.Btn("УДАЛИТЬ", () => dialog.Close(true), "danger");
        submit.IsVisible = typed.IsVisible;
        submit.IsEnabled = false;
        typed.TextChanged += (_, _) => submit.IsEnabled = typed.Text == "NUKE";
        var body = Ui.VStack(10,Ui.Label(Lang.T(skip ? "Без WinGet · остальные шаги сохраняются" : "С учётом пакетов WinGet")),
            summary, warning, typed, Ui.Wrap(Ui.Btn("ЗАКРЫТЬ", () => dialog.Close(false)), submit));
        body.Margin = new Avalonia.Thickness(16);
        dialog.Content = body;
        Lang.Walk(dialog);
        if (!await dialog.ShowDialog<bool>(owner) || !remove || typed.Text != "NUKE") return;
        var confirmation = typed.Text;
        await Session.RunAsync("Python Nuke", async (_, stoppable, _) =>
        {
            stoppable(false);
            await PythonNuke.Apply(plan, confirmation);
            Log.Ok(Lang.T("Очистка завершена. Открой новую консоль."));
        });
    }

    async Task SetPrimaryAsync()
    {
        var line = _primaryChoice.Selected;
        if (!Free || TopLevel.GetTopLevel(this) is not Window owner
            || PythonPath.MachineFolder(line) is not { } folder || Environment.ProcessPath is not { } app) return;
        var question = Lang.F("Поставить {0} и его Scripts в начало системного PATH? Команда py для твоего профиля будет запускать Python {1}. Windows спросит права администратора.", folder, line);
        if (!await Dialogs.Confirm(owner, question, "СДЕЛАТЬ ОСНОВНЫМ")) return;
        await Session.RunAsync(Lang.F("Основной Python {0}", line), async (_, stoppable, _) =>
        {
            stoppable(false);
            var code = await Exec.RunElevatedAsync(app, "--apply-python-path " + line);
            if (code != 0) throw new InvalidOperationException(Lang.F("Не удалось применить системный PATH (код {0}).", code));
            if (Exec.Which("python.exe") is not { } found || !PythonPath.Same(found,Path.Combine(folder,"python.exe")))
                throw new InvalidOperationException(Lang.T("Не удалось подтвердить приоритет Python в PATH."));
            PythonPath.SetLauncherDefault(line);
            Session.Settings.PythonPrimary = line;
            Session.Settings.Save();
            Log.Ok(Lang.F("Python {0} выбран основным. Открой новую консоль, чтобы увидеть изменённый PATH.", line));
        });
    }

    static string LineTip(string line) => line switch
    {
        "3.12" => "Python 3.12 — на нём встроенные рантаймы проектов Audion (тег колёс cp312). Установщики python.org выпускал для неё до 3.12.10, дальше — только исходники. Папка C:\\Python312.",
        "3.13" => "Python 3.13 — ставится рядом с другими версиями, в C:\\Python313; py -3.13 выбирает её.",
        _ => "Python 3.14 устанавливается рядом с другими версиями. Для запуска используй py -3.14.",
    };

    /// <summary>A folder field in a card (not a card of its own): the folder of the install.</summary>
    Grid FolderField(string key, Func<string> current, string fallback, string tip)
    {
        var field = Ui.Field();
        field.Text = current();
        Ui.Tip(field, tip);
        void Take()
        {
            var text = field.Text?.Trim() ?? "";
            var value = text.Length == 0 || string.Equals(text, fallback, StringComparison.OrdinalIgnoreCase) ? null : text;
            if ((value ?? fallback) == current()) return;
            Session.Settings.SetFolder(key, value);
            field.Text = current();
        }
        field.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) Take(); };
        field.LostFocus += (_, _) => Take();
        var choose = Ui.Btn("ВЫБРАТЬ…", () => _ = ChooseAsync(), "small", "Выбрать другую папку для установки.");
        async System.Threading.Tasks.Task ChooseAsync()
        {
            if (Session.Owner is not { } owner) return;
            var picked = await Dialogs.PickFolder(owner, Lang.T("Папка установки Python"));
            if (picked == null) return;
            field.Text = picked; Take();
        }
        var reset = Ui.Btn("ПО УМОЛЧАНИЮ", () => { Session.Settings.SetFolder(key, null); field.Text = current(); }, "small", Lang.F("Вернуть папку по умолчанию: {0}", fallback));
        Session.Refresh += () => { if (!field.IsFocused) field.Text = current(); };
        return FolderRow(field, choose, reset);
    }

    protected override object Read()
    {
        var s = Session.Settings;
        var (path, stub) = PythonKit.PythonInPath();
        var (path3, stub3) = PythonKit.Python3InPath();
        var launcher = PythonKit.Launcher();
        var defaults = new Dictionary<string,string>();
        foreach (var key in new[] { "PY_PYTHON", "PY_PYTHON3" })
            defaults[key] = Environment.GetEnvironmentVariable(key, EnvironmentVariableTarget.User)
                ?? Environment.GetEnvironmentVariable(key, EnvironmentVariableTarget.Machine) ?? "";
        var pyList = launcher is null ? "" : Exec.RunAsync(launcher, "-0p", environment:defaults, timeoutMs: 2000).GetAwaiter().GetResult().Out;
        var pyDefault = pyList.Split('\n').FirstOrDefault(line => line.Contains('*'))?.Split('*', 2)[1].Trim();
        return new Snapshot(PythonKit.State(PowerShellView.Clone(s, "system")), PythonKit.State(PowerShellView.Clone(s, "portable")),
            PythonKit.Pythons(), launcher, path, stub, path3, stub3, Exec.Which("pip.exe"), pyDefault, PythonKit.StoreStubs());
    }

    protected override void Show(object snapshot)
    {
        var snap = (Snapshot)snapshot;
        var s = Session.Settings;
        var line = PythonKit.Line(s);
        void Paint((Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text) light, string ink, string text) { Ui.SetDot(light.Dot, ink); light.Text.Text = text; }

        foreach (var group in _lines) { group.Select(line, false); group.SetEnabled(Free); }
        foreach (var (l, field) in _targets) field.IsVisible = l == line;
        foreach (var (l, card) in _portables) card.IsVisible = l == line;

        Paint(_sysInstalled, VersionInk(snap.System), InstalledText(snap.System, "не установлен"));
        Paint(_sysLatest, snap.System.Latest.Length == 0 ? "CrumbInk" : "SeaInk", LatestText(snap.System, "python.org"));
        _sysFile.Text = DownloadedText(snap.System);
        _pythons.Children.Clear();
        if (snap.Pythons.Count == 0) _pythons.Children.Add(Ui.Note("Установленного Python нет."));
        bool First(PythonKit.Installed p) => snap.InPath != null && PythonPath.Same(Path.Combine(p.Path,"python.exe"),snap.InPath);
        var active = snap.Pythons.FirstOrDefault(First);
        foreach (var p in snap.Pythons)
            _pythons.Children.Add(Row("Python " + p.Version + ":", Ui.Dot(First(p) ? "Run" : "CrumbInk"), Ui.Text(Lang.F("{0} — {1}", Lang.T(p.Scope), p.Path))));
        Lang.Walk(_pythons);
        _launcher.Text = snap.Launcher ?? Lang.T("нет");
        var preferred = PythonKit.PrimaryLine(s);
        _primary.Text = preferred + (active?.Version == preferred ? "" : Lang.T(" · отличается от PATH"));
        _pipPath.Text = snap.Pip ?? Lang.T("нет");
        var launcherLine = snap.Pythons.FirstOrDefault(p => snap.PyDefault != null && PythonPath.Same(Path.Combine(p.Path,"python.exe"),snap.PyDefault));
        _pyDefault.Text = launcherLine == null ? snap.PyDefault ?? Lang.T("нет") : launcherLine.Version + "  ·  " + snap.PyDefault;
        _inPath.Text = snap.InPath == null ? Lang.T("нет") : snap.Stub ? snap.InPath + Lang.T(" — это заглушка Магазина")
            : active == null ? snap.InPath : active.Version + "  ·  " + snap.InPath;
        Ui.SetDot(_inPathDot, snap.InPath == null ? "CrumbInk" : snap.Stub || active?.Version != preferred ? "UpdateInk" : "Run");
        _inPath3.Text = snap.InPath3 == null ? Lang.T("нет") : snap.Stub3 ? snap.InPath3 + Lang.T(" — это заглушка Магазина") : snap.InPath3;
        Ui.SetDot(_inPath3Dot, snap.InPath3 == null ? "CrumbInk" : snap.Stub3 ? "UpdateInk" : "Run");
        // The stubs come back with every update of App Installer; what matters is whether they still catch a command.
        _stubs.Text = snap.Stubs.Count == 0 ? Lang.T("нет")
            : string.Join(", ", snap.Stubs.Select(Path.GetFileName)) + Lang.T(snap.Stub || snap.Stub3
                ? " — перехватывают команду: УСТАНОВИТЬ уберёт их и положит python3.exe рядом с python.exe"
                : " — перекрыты: python и python3 отвечает настоящий Python");

        Paint(_porInstalled, VersionInk(snap.Portable), InstalledText(snap.Portable, "не развёрнут"));
        Paint(_porLatest, snap.Portable.Latest.Length == 0 ? "CrumbInk" : "SeaInk", LatestText(snap.Portable, "python.org"));
        _porFile.Text = DownloadedText(snap.Portable);

        foreach (var b in _busyButtons) b.IsEnabled = Free;
        foreach (var c in _chips) c.IsEnabled = Free;
        _primaryChoice.SetEnabled(Free);
        _setPrimary.IsEnabled = Free && SelectedPrimaryIsInstalled();
        _sysStart.IsEnabled = snap.System.Installed;
        _pipAll.IsEnabled = Free && snap.Launcher != null;
        _porStart.IsEnabled = snap.Portable.Installed;
        _pipPortable.IsEnabled = Free && snap.Portable.Installed;
        _remove.IsEnabled = Free && Directory.Exists(PythonKit.PortableDir(s));
        Ui.SetLabel(_install, Lang.T(snap.System.Installed ? "ОБНОВИТЬ" : "УСТАНОВИТЬ"));
        Ui.SetLabel(_deploy, Lang.T(!snap.Portable.Installed ? "РАЗВЕРНУТЬ" : snap.Portable.Newer == true ? "ОБНОВИТЬ" : "РАЗВЕРНУТЬ ЗАНОВО"));
    }
}
