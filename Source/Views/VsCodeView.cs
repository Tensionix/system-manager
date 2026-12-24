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
/// VS CODE. For the system: the installer (for the machine or into the profile) with the boxes of its wizard, then the settings and the
/// extensions. Portable: the archive in a folder with data\ beside Code.exe, updated by this program. The extensions and the settings of the
/// author are shared by both and chosen in a window of their own (ExtensionsWindow), opened before an install and by ВЫБРАТЬ РАСШИРЕНИЯ;
/// the page says what is chosen.
/// </summary>
public sealed class VsCodeView : KitView
{
    // Kind: how the installed VS Code was installed ("system" or "user"), "" when none is
    sealed record Snapshot(KitState System, KitState Portable, string Menus, bool? Trust, bool? PortableTrust, HashSet<string> SystemExtensions,
        HashSet<string> PortableExtensions, bool PortableData, List<VsCodeKit.Section> Sections, string Kind);

    readonly (Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text) _sysInstalled = Light(), _sysLatest = Light(), _porInstalled = Light(), _porLatest = Light();
    readonly TextBlock _sysFile = Ui.Text(""), _porFile = Ui.Text(""), _menus = Ui.Text(""), _trust = Ui.Text(""), _sysExt = Ui.Text(""),
        _porData = Ui.Text(""), _porTrust = Ui.Text(""), _porExt = Ui.Text(""), _sysChosen = Ui.Text(""), _porChosen = Ui.Text("");
    readonly TextBlock _presetContents = Ui.Text("");
    readonly TextBlock _kindNote = Ui.Note("");
    readonly List<Button> _busyButtons = new();
    readonly List<ToggleButton> _chips = new();
    readonly Button _sysStart, _porStart, _install, _reinstall, _sysSettings, _sysExtensions, _deploy, _porSettings, _porExtensions, _remove;
    // the box of the author's settings stands in the card of the install of each mode; the window of the choice has the same one
    readonly ToggleButton _sysAuthor, _porAuthor;
    readonly Ui.ChipGroup _kind;

    public VsCodeView() : base(VsCodeKit.Id,
        "установщик, настройки, расширения", "VS Code из установщика Microsoft — для всей машины или в профиль — со всеми галочками мастера, затем настройки Audion (вопросы о доверии к папкам выключены) и расширения по спискам.",
        "архив в папку, data рядом", "Портативный VS Code: архив Microsoft распаковывается в папку, рядом с Code.exe — папка data, где редактор держит настройки и расширения. Сам себя он не обновляет — обновляет эта программа, не трогая data.")
    {
        var s = Session.Settings;
        Button B(string text, Action click, string? classes, string tip) { var b = Ui.Btn(text, click, classes, tip); _busyButtons.Add(b); return b; }
        var site = Links(("CODE.VISUALSTUDIO.COM", "https://code.visualstudio.com/updates", "Что нового в VS Code.", "external-link"));

        // ------------------------------------------------ for the system
        _sysStart = Ui.Btn("ЗАПУСТИТЬ", () => Actions.Start(Id), "small", "Открыть установленный VS Code.");
        var check = Ui.Btn("ПРОВЕРИТЬ", () => _ = Versions.CheckAsync(true), "small", "Спросить сервис обновлений Microsoft, какая версия последняя. Ответ хранится шесть часов.");
        var sysDownload = B("СКАЧАТЬ УСТАНОВЩИК", () => { if (!Portable) _ = Actions.DownloadAsync(Id); }, "small",
            "Скачать установщик последней версии выбранного вида (на машину или в профиль) в папку Download. Сумма SHA-256 приходит от сервиса обновлений, файл сверяется с ней.");
        var downloads = Ui.Btn("ПАПКА ЗАГРУЗОК", () => Exec.Open(Paths.Downloads), "small", "Открыть папку Download.");
        SystemPanel.Children.Add(Ui.Card("СОСТОЯНИЕ", Ui.VStack(8,
                Row("Установлено:", _sysInstalled.Dot, _sysInstalled.Text, _sysStart),
                Row("Последняя:", _sysLatest.Dot, _sysLatest.Text, check),
                Row("Загрузки:", null, _sysFile, sysDownload, downloads),
                Row("Меню Проводника:", null, _menus),
                Row("Доверие к папкам:", null, _trust),
                Row("Расширения:", null, _sysExt)),
            "Установленный VS Code: версия, где он стоит, меню Проводника (на Windows 11 они регистрируются как расширение оболочки, а не старыми ключами реестра), доверие к папкам и расширения.",
            right: site));

        _kind = new Ui.ChipGroup(new (string, string, string?)[]
        {
            ("system", "НА МАШИНУ", "Установщик для всей машины (VSCodeSetup): пункты меню появляются у всех пользователей. Нужны права администратора — Windows спросит их."),
            ("user", "В ПРОФИЛЬ", "Установщик в профиль пользователя (VSCodeUserSetup): без прав администратора, только для вас."),
        }, s.VsCodeKind, true);
        _kind.Changed += id => { s.VsCodeKind = id; s.Save(); Session.Changed(); };
        var tasks = new WrapPanel();
        foreach (var t in VsCodeKit.Tasks)
        {
            var task = t;
            var chip = OptionChip(t.Label, t.Tip, () => VsCodeKit.TaskOn(s, task.Id), on => s.SetOption("vscode." + task.Id, on, true));
            _chips.Add(chip); tasks.Children.Add(chip);
        }
        _install = B("УСТАНОВИТЬ", () => _ = Actions.InstallAsync(Id), "run",
            "Сначала окно выбора: ставить ли настройки автора и какие расширения. Затем ставит VS Code из самого свежего установщика в Download (нет его — сначала скачивает) с отмеченными галочками мастера, кладёт настройки и ставит отмеченные расширения. " +
            "Та же или более новая версия уже стоит — установщик не запускается, настройки и расширения делаются. ОБНОВИТЬ (вышла новая версия) — без окна: только установщик, настройки и расширения не трогаются.");
        _reinstall = B("ПЕРЕУСТАНОВИТЬ", () => _ = Actions.InstallAsync(Id, true), "warn", "То же, но установщик запускается и тогда, когда эта версия уже стоит.");
        _sysSettings = B("ТОЛЬКО НАСТРОЙКИ", () => _ = Configure(false, true, false), "small", "Положить настройки Audion в установленный VS Code; прежние откладываются рядом с датой в имени.");
        _sysExtensions = B("ТОЛЬКО РАСШИРЕНИЯ", () => _ = ExtensionsOnly(false), "small", "Выбрать расширения в окне и поставить отмеченные в установленный VS Code.");
        _sysAuthor = AuthorBox();
        SystemPanel.Children.Add(Right(Ui.Card("УСТАНОВКА", Ui.VStack(8,
                Ui.HStack(10, Ui.Text("Установщик:", "caption"), _kind.Panel),
                _kindNote,
                Ui.HStack(10, Ui.Text("Мастер:", "caption"), tasks),
                _sysAuthor,
                Row("Расширения:", null, _sysChosen, ChooseButton()),
                Ui.Wrap(_install, _reinstall, _sysSettings, _sysExtensions)),
            "Установщик VS Code — это Inno Setup, и все галочки его мастера называются задачами: в тихой установке они перечисляются в /MERGETASKS. Редактор после установки не запускается.")));

        // ------------------------------------------------ portable
        PortablePanel.Children.Add(Right(FolderCard("vscode.portable", () => VsCodeKit.PortableDir(s), Paths.PortableDefault("VSCode"),
            "Папка портативного VS Code. Подходит пустая папка или папка, где он уже развёрнут. Пусто — Portable\\VSCode рядом с программой.")));
        _porStart = Ui.Btn("ЗАПУСТИТЬ", () => Actions.Start(Id), "small", "Открыть портативный VS Code.");
        var check2 = Ui.Btn("ПРОВЕРИТЬ", () => _ = Versions.CheckAsync(true), "small", "Спросить сервис обновлений Microsoft, какая версия последняя.");
        var porDownload = B("СКАЧАТЬ ZIP", () => { if (Portable) _ = Actions.DownloadAsync(Id); }, "small", "Скачать архив последней версии (VSCode-win32-x64) в папку Download, со сверкой суммы SHA-256.");
        var downloads2 = Ui.Btn("ПАПКА ЗАГРУЗОК", () => Exec.Open(Paths.Downloads), "small", "Открыть папку Download.");
        _deploy = B("РАЗВЕРНУТЬ", () => _ = Actions.InstallAsync(Id), "run",
            "Сначала окно выбора: ставить ли настройки автора и какие расширения. Затем распаковывает самый свежий архив из Download (нет его — сначала скачивает) в папку выше: программа меняется, data не трогается. Потом настройки и отмеченные расширения. ОБНОВИТЬ (вышла новая версия) — без окна: меняется только программа. Запущенный редактор заменить нельзя.");
        _porSettings = B("ТОЛЬКО НАСТРОЙКИ", () => _ = Configure(true, true, false), "small", "Положить настройки Audion в портативный VS Code (data\\user-data\\User\\settings.json).");
        _porExtensions = B("ТОЛЬКО РАСШИРЕНИЯ", () => _ = ExtensionsOnly(true), "small", "Выбрать расширения в окне и поставить отмеченные в портативный VS Code (в data\\extensions).");
        SystemRemoval = RemoveApp.Button("vscode","VS Code");
        PortableRemoval = _remove = B("В КОРЗИНУ", () => _ = RemoveFolderAsync(VsCodeKit.PortableDir(s), "Code.exe", "Code"), "danger",
            "Переместить папку портативного VS Code в Корзину вместе с data — его настройками и расширениями.");
        PortablePanel.Children.Add(Ui.Card("СОСТОЯНИЕ", Ui.VStack(8,
                Row("Развёрнуто:", _porInstalled.Dot, _porInstalled.Text, _porStart),
                Row("Папка data:", null, _porData),
                Row("Доверие к папкам:", null, _porTrust),
                Row("Расширения:", null, _porExt),
                Row("Последняя:", _porLatest.Dot, _porLatest.Text, check2),
                Row("Загрузки:", null, _porFile, porDownload, downloads2)),
            "Портативный VS Code в папке выше. Портативность включается одной папкой: если рядом с Code.exe есть data, редактор держит в ней всё своё и ничего не пишет в профиль.",
            right: Links(("CODE.VISUALSTUDIO.COM", "https://code.visualstudio.com/updates", "Что нового в VS Code.", "external-link"))));
        _porAuthor = AuthorBox();
        PortablePanel.Children.Add(DeployCard(_porAuthor, Row("Расширения:", null, _porChosen, ChooseButton()), Ui.Wrap(_deploy, _porSettings, _porExtensions)));

        // ------------------------------------------------ shared: settings and extensions
        var editSettings = Ui.Btn("ОТКРЫТЬ ФАЙЛ", () => { if (File.Exists(VsCodeKit.PresetSettings)) Exec.OpenText(VsCodeKit.PresetSettings); }, "small", "Открыть файл настроек Audion в Блокноте: что в нём, то и кладётся.");
        var openLists = Ui.Btn("СПИСКИ", () => Exec.Open(Path.Combine(Paths.Presets, "VSCode")), "small",
            "Открыть папку списков: extensions.txt (ядро), extensions-ai.txt (ИИ-агенты), extensions-optional.txt (по желанию). Одна строка — один идентификатор; строку можно перенести из одного файла в другой. Заголовок «# --- Имя ---» открывает раздел.", "folder-open");
        var capture = B("ВЗЯТЬ С МАШИНЫ", () => Session.Quick(Lang.T("VS Code: беру настройки с машины"), () => VsCodeKit.Capture(Session.Settings, Portable)), "small",
            "Настройки, клавиши (keybindings.json) и сниппеты VS Code этой машины — установленного или портативного, по режиму страницы — становятся набором. Путь ripgrep не берётся: он у каждой машины свой и пишется при установке. Прежние файлы набора откладываются рядом с датой в имени.");
        var update = B("ОБНОВИТЬ РАСШИРЕНИЯ", () => _ = Session.RunAsync(Lang.T("VS Code: обновить расширения"), async (_, _, cancel) => await VsCodeKit.UpdateExtensionsAsync(Session.Settings, Portable, cancel)), "small",
            "Обновить все расширения до последних версий сейчас — самим VS Code (code --update-extensions), установленного или портативного по режиму страницы. Обычно они обновляются и сами: в настройках Audion включено extensions.autoUpdate.");
        SharedPanel.Children.Add(Ui.Card("НАСТРОЙКИ И РАСШИРЕНИЯ", Ui.VStack(8,
                Ui.Wrap(editSettings, openLists, capture, update),
                Ui.HStack(10, Ui.Text("В наборе:", "caption"), _presetContents)),
            "Общие для обоих режимов. Расширения — из трёх списков в Presets\\VSCode: ядро ставится всегда, из ИИ-агентов — Claude, Codex и Kilo Code (Grok — по желанию: это панель над отдельным Grok Build CLI), " +
            "необязательные — по просьбе. Что ставить, выбирается в окне галочками — перед установкой или кнопкой ВЫБРАТЬ РАСШИРЕНИЯ; отметки хранятся в настройках программы."));
    }

    static string Id => VsCodeKit.Id;

    /// <summary>The box of the author's settings - the same option as the box of the window of the choice.</summary>
    ToggleButton AuthorBox() => SettingsBox("Настройки автора: settings.json, клавиши и сниппеты Audion",
        "Положить настройки Audion (Presets\\VSCode\\settings.json, а с ними клавиши и сниппеты, если они есть в наборе). Прежние откладываются рядом с датой в имени. Без галочки настройки редактора не трогаются.",
        () => Session.Settings.Option("vscode.settings", true), on => Session.Settings.SetOption("vscode.settings", on, true));

    /// <summary>ВЫБРАТЬ РАСШИРЕНИЯ beside the count of what is ticked, in the card of the install of each mode.</summary>
    Button ChooseButton()
    {
        var b = Ui.Btn("ВЫБРАТЬ РАСШИРЕНИЯ", () => _ = Choose(), "small",
            "Окно выбора: настройки автора и каждое расширение трёх списков — галочкой. Оно же открывается перед установкой и развёртыванием.", "list-checks");
        _busyButtons.Add(b);
        return b;
    }

    System.Threading.Tasks.Task<bool> Configure(bool portable, bool settings, bool extensions) =>
        Session.RunAsync(portable ? Lang.T("VS Code (портативный): настройки и расширения") : Lang.T("VS Code: настройки и расширения"),
            async (progress, _, cancel) => await VsCodeKit.ConfigureAsync(Session.Settings, portable, settings, extensions, progress, cancel));

    /// <summary>ВЫБРАТЬ РАСШИРЕНИЯ: the window of the choice, kept by СОХРАНИТЬ.</summary>
    async System.Threading.Tasks.Task Choose()
    {
        if (Session.Owner is not { } owner) return;
        if (await ExtensionsWindow.AskAsync(owner, "СОХРАНИТЬ", true, Portable)) Session.Changed();
    }

    /// <summary>ТОЛЬКО РАСШИРЕНИЯ: the window of the choice first (without the settings: they are a button of their own), then what is ticked.</summary>
    async System.Threading.Tasks.Task ExtensionsOnly(bool portable)
    {
        if (!Session.Busy && Session.Owner is { } owner && !await ExtensionsWindow.AskAsync(owner, "ПОСТАВИТЬ", false, portable)) return;
        await Configure(portable, false, true);
    }

    /// <summary>The heading of a list in the window of the choice, and why the list is as it is.</summary>
    internal static string ListTitle(string list) => list switch { "ai" => "ИИ-АГЕНТЫ", "optional" => "ПО ЖЕЛАНИЮ", _ => "ЯДРО" };

    internal static string ListTip(string list) => list switch
    {
        "ai" => "extensions-ai.txt: ИИ-агенты, по разделам. Вынесены из-за веса (Codex — около 830 МБ, Claude Code — около 280 МБ: у каждого внутри свой движок) и потому, что без входа в аккаунт бесполезны. Встроенный Copilot сюда не входит: он часть самого VS Code и выключен настройкой chat.disableAIFeatures.",
        "optional" => "extensions-optional.txt: то, что либо решает задачу, которой сейчас нет, либо стоит дороже, чем даёт. Включите нужное здесь или перенесите строку в extensions.txt.",
        _ => "extensions.txt: ставится всегда. Только то, что подпирает настроенное в settings.json или отвечает тому, из чего состоят проекты.",
    };

    protected override object Read()
    {
        var s = Session.Settings;
        var system = VsCodeKit.State(PowerShellView.Clone(s, "system"));
        return new Snapshot(system, VsCodeKit.State(PowerShellView.Clone(s, "portable")),
            VsCodeKit.MenusState(), VsCodeKit.TrustOff(VsCodeKit.UserSettings(s, false)), VsCodeKit.TrustOff(VsCodeKit.UserSettings(s, true)),
            VsCodeKit.InstalledExtensions(VsCodeKit.ExtensionsFolder(s, false)), VsCodeKit.InstalledExtensions(VsCodeKit.ExtensionsFolder(s, true)),
            Directory.Exists(Path.Combine(VsCodeKit.PortableDir(s), "data")), VsCodeKit.Sections(),
            system.Installed ? VsCodeKit.InstalledKind(system.Where) : "");
    }

    internal static string Short(string id) => id.Contains('.') ? id[(id.IndexOf('.') + 1)..] : id;

    protected override void Show(object snapshot)
    {
        var snap = (Snapshot)snapshot;
        var s = Session.Settings;
        void Paint((Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text) light, string ink, string text) { Ui.SetDot(light.Dot, ink); light.Text.Text = text; }
        string TrustText(bool? off) => off == null ? Lang.T("файла настроек нет") : off == true ? Lang.T("вопросы выключены") : Lang.T("задаются");

        var scope = snap.Kind.Length == 0 ? "" : snap.Kind == "system" ? Lang.T(" (на всю машину)") : Lang.T(" (в профиль)");
        Paint(_sysInstalled, VersionInk(snap.System), InstalledText(snap.System, "не установлен") + scope);
        Paint(_sysLatest, snap.System.Latest.Length == 0 ? "CrumbInk" : "SeaInk", LatestText(snap.System, "Microsoft"));
        _sysFile.Text = DownloadedText(snap.System);
        _menus.Text = snap.Menus;
        _trust.Text = TrustText(snap.Trust);
        Paint(_porInstalled, VersionInk(snap.Portable), InstalledText(snap.Portable, "не развёрнут"));
        Paint(_porLatest, snap.Portable.Latest.Length == 0 ? "CrumbInk" : "SeaInk", LatestText(snap.Portable, "Microsoft"));
        _porFile.Text = DownloadedText(snap.Portable);
        _porData.Text = !snap.Portable.Installed ? "—" : snap.PortableData ? Lang.T("есть: настройки и расширения в ней") : Lang.T("НЕТ — настройки уйдут в профиль");
        _porTrust.Text = snap.Portable.Installed ? TrustText(snap.PortableTrust) : "—";

        // What is ticked in the window of the choice, against what stands in the editor.
        var listed = snap.Sections.SelectMany(x => x.Ids.Select(id => (Id: id, Section: x))).DistinctBy(x => x.Id, StringComparer.OrdinalIgnoreCase).ToList();
        var chosen = listed.Where(x => VsCodeKit.On(s, x.Section, x.Id)).Select(x => x.Id).ToList();
        int Count(HashSet<string> set) => chosen.Count(set.Contains);
        _sysExt.Text = snap.System.Installed ? Lang.F("установлено {0}, из отмеченных {1} из {2}", snap.SystemExtensions.Count, Count(snap.SystemExtensions), chosen.Count) : "—";
        _porExt.Text = snap.Portable.Installed ? Lang.F("установлено {0}, из отмеченных {1} из {2}", snap.PortableExtensions.Count, Count(snap.PortableExtensions), chosen.Count) : "—";
        _sysChosen.Text = _porChosen.Text = Lang.F("отмечено {0} из {1}", chosen.Count, listed.Count);
        _sysAuthor.IsChecked = _porAuthor.IsChecked = s.Option("vscode.settings", true);
        _sysAuthor.IsEnabled = _porAuthor.IsEnabled = Free;
        _presetContents.Text = VsCodeKit.PresetContents();

        foreach (var b in _busyButtons) b.IsEnabled = Free;
        foreach (var c in _chips) c.IsEnabled = Free;
        // the installed VS Code is updated by an installer of its own kind: the choice is there only while none is installed
        _kind.SetEnabled(Free && snap.Kind.Length == 0);
        _kind.Select(snap.Kind.Length > 0 ? snap.Kind : s.VsCodeKind, false);
        _kindNote.Text = snap.Kind.Length > 0 ? Lang.T("Как у стоящего VS Code: установщик другого вида поставил бы вторую копию рядом.") : "";
        _kindNote.IsVisible = snap.Kind.Length > 0;
        _sysStart.IsEnabled = snap.System.Installed;
        _sysSettings.IsEnabled = _sysExtensions.IsEnabled = Free && snap.System.Installed;
        _porStart.IsEnabled = snap.Portable.Installed;
        _porSettings.IsEnabled = _porExtensions.IsEnabled = Free && snap.Portable.Installed;
        _remove.IsEnabled = Free && Directory.Exists(VsCodeKit.PortableDir(s));
        Ui.SetLabel(_install, Lang.T(!snap.System.Installed ? "УСТАНОВИТЬ" : snap.System.Newer == true ? "ОБНОВИТЬ" : "УСТАНОВИТЬ"));
        Ui.SetLabel(_deploy, Lang.T(!snap.Portable.Installed ? "РАЗВЕРНУТЬ" : snap.Portable.Newer == true ? "ОБНОВИТЬ" : "РАЗВЕРНУТЬ ЗАНОВО"));
    }
}
