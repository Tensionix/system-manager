using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;
using AudionSystemManager.Views;

namespace AudionSystemManager;

/// <summary>
/// Top-level groups in a compact ribbon, with products and pages in the rail. Actions follow the product shown in the workspace.
/// </summary>
public sealed class MainWindow : Window
{
    sealed record Page(string Id, string Title, string Hint, string Tip, Control View);

    static readonly string[] WslIds = { "wsl-engine", "wsl-distros", "wsl-linux", "wsl-hypervisor" };
    static readonly string[] LocalAiIds = { "local-installed", "strata-engines", "strata-models", "local-servers", "strata-api", "local-ai-light" };
    static readonly string[] ScenarioIds = { "local-agent", "portable-kit", "workspace", "scenario-install", "basalt-server", "llm-providers" };
    static readonly string[] AppIds = Actions.Kits.Concat(new[] { "ai-transfer", "ai-remove", "dev-tools" }).Concat(IdeKit.Products.Select(product => product.Id))
        .Concat(WslIds).Concat(LocalAiIds).Concat(ScenarioIds).ToArray();
    sealed record Group(string Id, string Title, string Icon, string[] Products);
    static readonly Group[] Groups =
    {
        new("scenarios", "СЦЕНАРИИ", "boxes", ScenarioIds),
        new("environment", "СРЕДА", "terminal", new[] { "pwsh", "terminal", "python", "git", "dev-tools" }),
        new("ide", "IDE", "code", new[] { "vscode" }.Concat(IdeKit.Products.Select(product => product.Id)).ToArray()),
        new("agents", "AI-агенты", "bot", new[] { "ai", "ai-transfer", "ai-remove" }),
        new("local-ai", "Local AI", "bot-message-square", LocalAiIds),
        new("wsl", "WSL И ВМ", "layers", WslIds),
    };
    static readonly string[] ToolIds = { "downloads", "about" };

    readonly Dictionary<string, Page> _pages = new();
    readonly Dictionary<string, ToggleButton> _appSwitches = new();
    readonly Dictionary<string, ToggleButton> _groupSwitches = new();
    readonly Dictionary<string, StackPanel> _railWords = new();
    readonly Dictionary<string, string> _lastInGroup = new();
    readonly Border _rail = new() { BorderThickness = new Thickness(0) };
    readonly Button _railToggle = new();
    bool? _compact;
    readonly Dictionary<string, (Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text, Control System, Control Portable)> _lights = new();
    readonly Dictionary<string, ToggleButton> _toolSwitches = new();
    readonly Border _band = new();
    readonly Grid _body = new();
    readonly Border _journalBox = new() { BorderThickness = new Thickness(0) };
    readonly RowDefinition _journalRow = new(0, GridUnitType.Pixel);
    readonly ColumnDefinition _journalColumn = new(0, GridUnitType.Pixel);
    readonly GridSplitter _splitter = new() { ResizeBehavior = GridResizeBehavior.PreviousAndNext };
    readonly Border _journalRule = new() { IsHitTestVisible = false, Classes = { "journalRule" } };
    readonly TextBlock _journalLabel = Ui.Label("ЖУРНАЛ");
    readonly StackPanel _journalSwitch = Ui.HStack(5);
    bool _journalOnRight;
    readonly StackPanel _journal = new();
    readonly ScrollViewer _journalScroll = new();
    readonly TextBlock _notice = new();
    readonly TextBlock _busyText = new();
    readonly ProgressBar _busyBar = new()
    {
        Minimum = 0, Maximum = 1, Height = 2, MinHeight = 2, CornerRadius = new CornerRadius(0),
        HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Bottom,
        IsVisible = false, IsHitTestVisible = false, ClipToBounds = true
    };
    readonly Grid _busy = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
    readonly Button _busyStop;
    readonly ToggleButton _journalToggle = Ui.Chip("ЖУРНАЛ");
    readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(14) };
    readonly DispatcherTimer _stateTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    readonly Button _download = new(), _install = new();
    readonly ContentControl _removal = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly Button _agentRemoval, _windowsRemoval;
    readonly TextBlock _downloadName = new() { Text = "СКАЧАТЬ", HorizontalAlignment = HorizontalAlignment.Center };
    readonly TextBlock _downloadHint = new() { HorizontalAlignment = HorizontalAlignment.Center };
    readonly TextBlock _installName = new() { Text = "УСТАНОВИТЬ", HorizontalAlignment = HorizontalAlignment.Center };
    readonly TextBlock _installHint = new() { HorizontalAlignment = HorizontalAlignment.Center };
    Ui.ChipGroup? _language, _theme;

    string _app = "pwsh";
    string _page = "app";
    bool _refreshing;
    Dictionary<string, KitState> _states = new();

    public const string ProgramName = "Audion Dev Manager";

    public MainWindow()
    {
        Title = ProgramName;
        Width = 1280; Height = 840; MinWidth = 1040; MinHeight = 550;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FitToScreen();
        Views.PixelGrid.Apply(RenderScaling);
        ScalingChanged += (_, _) => Views.PixelGrid.Apply(RenderScaling);
        try { Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://AudionSystemManager/Assets/app.ico"))); } catch { }
        Session.Owner = this;

        Lang.Set(Session.Settings.LanguageInUse);
        App.SetTheme(Session.Settings.Theme);
        App.SetFontStep(Session.Settings.FontStep);

        Add("pwsh", "POWERSHELL 7", "", "PowerShell 7: установка MSI для всей машины со всеми опциями, которых не даёт WinGet, или портативная сборка в папку.", new PowerShellView());
        Add("terminal", "TERMINAL", "", "Windows Terminal: из Магазина и настройки Audion во всех найденных терминалах, или портативная сборка с настройками рядом.", new TerminalView());
        Add("python", "PYTHON", "", "Python 3.12, 3.13 или 3.14: установщик python.org для всех пользователей со своими ключами, каждая версия в свою папку, pip у всех Python, или портативный полный архив python.org.", new PythonView());
        Add("vscode", "VS CODE", "", "VS Code: установщик со всеми галочками мастера, настройки Audion и расширения по спискам, или портативная сборка с папкой data.", new VsCodeView());
        Add("git", "GIT", "", "Git: Git for Windows для всей машины с галочками мастера или портативный PortableGit; GitHub CLI со входом; настройки Git.", new GitView());
        Add("dev-tools", "ИНСТРУМЕНТЫ", "", ".NET SDK, Node.js LTS и инструменты разработки.", new DevToolsView());
        Add("ai", "AI CLI", "", "AI CLI: Claude Code, Codex, Grok Build и Antigravity CLI в консоли — установка и обновление установщиками их авторов, вход OAuth в браузере.", new AiView());
        var transfer = new AiTransferView();
        Add("ai-transfer", "ПАМЯТЬ И СЕССИИ", "", "Экспорт и импорт локальной памяти и сессий AI.", transfer);
        Add("ai-remove", "УДАЛЕНИЕ", "", "Удаление настольных приложений и CLI.", new AgentRemovalView(async id =>
        {
            Go("ai-transfer");
            await transfer.BackupAgentAsync(id);
        }));
        var servers = new LocalServersView(Go);
        Add("local-servers", "СЕРВЕРЫ", "", "Basalt · llama.cpp · Strata", servers);
        Add("local-installed","УСТАНОВЛЕНО","","IDE · Portable · WinGet · SHA-256",new ComponentCareView(Go));
        Add("strata-engines", "ДВИЖКИ", "", "Strata Desktop и Terminal, llama.cpp.", new LocalAiView("engines"));
        Add("strata-models", "МОДЕЛИ", "", "Папка, план загрузки и запуск моделей Strata.", new LocalAiView("models",()=>GoApp("local-servers")));
        Add("strata-api", "ПОДКЛЮЧЕНИЕ", "", "Проверка локального API и конфигурация OpenCode.", new LocalAiView("connection"));
        Add("local-ai-light", "ЛЁГКИЕ ДВИЖКИ", "", "Lemonade, OpenVINO GenAI и llama.cpp.", new LocalAiView("light"));
        foreach (var product in IdeKit.Products) Add(product.Id, product.Name, "", product.Name, new IdeView(product));
        Add("wsl-engine", "ДВИЖОК", "", "ДВИЖОК WSL", new WslView("engine"));
        Add("wsl-distros", "ДИСТРИБУТИВЫ", "", "УСТАНОВЛЕННЫЕ ДИСТРИБУТИВЫ", new WslView("distros"));
        Add("wsl-linux", "НАСТРОЙКА LINUX", "", "НАСТРОЙКА LINUX", new WslView("linux"));
        Add("wsl-hypervisor", "ГИПЕРВИЗОР", "", "ГИПЕРВИЗОР", new WslView("hypervisor"));
        Add("local-agent", "ЛОКАЛЬНЫЙ АГЕНТ", "", "RTX · RAM · Vision · IDE", new LocalAgentView(async request =>
        {
            await servers.UseProfile(request);
            GoApp("local-servers");
        }));
        Add("portable-kit", "АВТОНОМНЫЙ КОМПЛЕКТ", "", "Dev Manager · Local AI", new PortableKitView());
        Add("workspace", "РАБОЧАЯ СРЕДА", "", "Собрать рабочую среду на этом ПК.", new WorkspaceView(GoApp));
        Add("scenario-install", "УСТАНОВКА", "", "Последовательная установка выбранных инструментов.", new ScenarioInstallView(GoApp));
        Add("basalt-server", "СЕРВЕР BASALT", "", "Развёртывание сервера и подключение клиентов.", new BasaltServerView());
        Add("llm-providers", "ПОДПИСКИ И API", "", "Штатный вход агентов и подключение API.", new ProviderGuideView(GoApp));
        Add("downloads", "ЗАГРУЗКИ", "папка Download", "Что скачано в папку Download: установщики и портативные архивы, их размеры, удаление в Корзину.", new DownloadsView());
        Add("about", "О ПРОГРАММЕ", "", "О программе, настройки, клавиши и лицензия.", new AboutView());

        // ------------------------------------------------ the top: sections, help and appearance
        static Border Piece(Control child)
        {
            var piece = new Border { Child = child };
            piece.Classes.Add("piece");
            return piece;
        }

        var ribbon = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        foreach (var group in Groups)
        {
            var tab = new ToggleButton { Classes = { "switch" }, Height = 32, MinHeight = 32, Padding = new Thickness(12, 0) };
            var icon = group.Id == "local-ai" ? Ui.Icon(group.Icon, 20) : Hairline.Icon(group.Icon, tab);
            tab.Content = Ui.HStack(7, icon, Ui.Label(group.Title));
            tab.Click += (_, _) => GoApp(_lastInGroup.GetValueOrDefault(group.Id, group.Products[0]));
            _groupSwitches[group.Id] = tab;
            ribbon.Children.Add(tab);
        }
        var apps = new StackPanel { Spacing = 4 };
        foreach (var id in AppIds)
        {
            var page = _pages[id];
            var versionDot = Ui.Dot("CrumbInk", 8);
            var versionText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, TextTrimming = TextTrimming.CharacterEllipsis };
            versionText.Classes.Add("hint");
            // the mode as a picture after the version: a screen - installed in the system, a stick - portable (the words did not fit the switch)
            var systemMark = Ui.Icon("monitor", 10, false, "CrumbInk");
            var portableMark = Ui.Icon("usb", 10, false, "CrumbInk");
            var name = new TextBlock { Text = page.Title, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Ui.PixelWord(name); Ui.PixelWord(versionText);
            var versionRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 4 };
            Grid.SetColumn(versionText, 1);
            Grid.SetColumn(systemMark, 2);
            Grid.SetColumn(portableMark, 2);
            versionRow.Children.Add(versionDot); versionRow.Children.Add(versionText);
            versionRow.Children.Add(systemMark); versionRow.Children.Add(portableMark);
            var texts = new StackPanel { Children = { name, versionRow }, VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
            var chip = new ToggleButton { Classes = { "nav" }, Margin = new Thickness(0), Padding = new Thickness(7, 1),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6 };
            var glyph = id switch { "pwsh" => "file-terminal", "terminal" => "terminal", "python" => "boxes", "git" => "git-fork", "ai" => "bot",
                "ai-transfer" => "boxes", "strata-engines" => "layers", "strata-models" => "boxes", "strata-api" => "git-fork", "local-ai-light" => "terminal",
                "wsl-engine" => "file-terminal", "wsl-distros" => "boxes", "wsl-linux" => "terminal", "wsl-hypervisor" => "layers",
                "local-agent" => "bot", "portable-kit" => "boxes", "workspace" => "layers", "scenario-install" => "download", "llm-providers" => "file-code", _ => "code" };
            var sign = id switch
            {
                "python" or "git" or "vscode" => Actions.Icon(id, 20),
                "zed" => Hairline.Icon("zed"),
                "basalt-server" => ProductMarks.Icon("basalt"),
                "bb" or "passenger" or "herdr" or "orca" or "t3code" => ProductMarks.Icon(id),
                "dev-tools" => Ui.Icon("wrench", 20),
                "ai-remove" => Ui.Icon("trash", 20),
                "local-installed" => Ui.Icon("package-check",20),
                "local-servers" => Ui.Icon("monitor",20),
                _ => Hairline.Icon(glyph, chip),
            };
            sign.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(texts, 1);
            grid.Children.Add(sign);
            grid.Children.Add(texts);
            chip.Content = grid;
            _railWords[id] = texts;
            chip.Name = "Section_" + id;
            Avalonia.Automation.AutomationProperties.SetName(chip, page.Title);
            ToolTip.SetTip(chip, page.Tip + "\n\nПод названием — версия в выбранном на странице режиме: зелёная точка — версия последняя, янтарная — не установлено или вышла новая, серая — источник не ответил.");
            chip.Click += (_, _) => GoApp(id);
            _appSwitches[id] = chip;
            _lights[id] = (versionDot, versionText, systemMark, portableMark);
            apps.Children.Add(chip);
        }
        // Keep help next to the language and theme controls. The space after the
        // section tabs determines whether both captions fit, including in English.
        var docsTitle = Ui.Label("F1 DOCS");
        var aboutTitle = Ui.Label(_pages["about"].Title);
        var docs = new Button { Content = Ui.HStack(6, Ui.Icon("book-open", 13), docsTitle), Classes = { "small" } };
        docs.Click += (_, _) => OpenDocs();
        Avalonia.Automation.AutomationProperties.SetName(docs, "F1 DOCS");
        ToolTip.SetTip(docs, "Руководство пользователя (README и USER_GUIDE) на языке интерфейса.");
        var about = ToolSwitch("about", Ui.HStack(6, Ui.Icon("info", 13), aboutTitle), "switch");
        docs.Height = about.Height = 32;
        docs.Margin = about.Margin = new Thickness(0);
        var help = Ui.HStack(6, docs, about);
        help.HorizontalAlignment = HorizontalAlignment.Right;
        help.VerticalAlignment = VerticalAlignment.Center;
        var helpSlot = new Grid { Children = { help } };
        helpSlot.SizeChanged += (_, e) =>
        {
            aboutTitle.IsVisible = e.NewSize.Width >= 236;
            docsTitle.IsVisible = e.NewSize.Width >= 144;
        };
        Grid.SetColumn(helpSlot, 1);
        var navigation = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6, Children = { ribbon, helpSlot } };
        var sectionsPiece = Piece(navigation);
        _railToggle.Classes.Add("small");
        _railToggle.HorizontalAlignment = HorizontalAlignment.Right;
        _railToggle.Click += (_, _) => { Session.Settings.CompactNavigation = !Session.Settings.CompactNavigation; UpdateRail(); LayoutJournal(); Session.Settings.Save(); };
        var railContent = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Margin = new Thickness(7), RowSpacing = 6 };
        var railScroll = new ScrollViewer { Content = NavigationLight.Wrap(apps, _appSwitches.Values), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(railScroll, 1);
        railContent.Children.Add(NavigationLight.Wrap(_railToggle, [_railToggle]));
        railContent.Children.Add(railScroll);
        _rail.Classes.Add("bar");
        _rail.Child = railContent;

        var language = new Ui.ChipGroup(new (string, string, string?)[] { ("ru", "RU", "Русский"), ("en", "EN", "English") }, Session.Settings.LanguageInUse);
        language.Changed += id => ApplyLanguage(id);
        _language = language;
        var theme = new Ui.ChipGroup(new (string, string, string?)[] { ("dark", "icon:moon", "Тёмная тема"), ("light", "icon:sun", "Светлая тема") }, Session.Settings.Theme);
        theme.Changed += id => ApplyTheme(id);
        _theme = theme;
        // the size of the font is set once and lives in ABOUT, card SETTINGS: the top keeps its width for the sections
        foreach (var group in new[] { language.Panel, theme.Panel }) group.VerticalAlignment = VerticalAlignment.Center;
        var look = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 2, 0) };
        look.Children.Add(language.Panel); look.Children.Add(new Border { Classes = { "vsep2" }, Margin = new Thickness(2, 0, 6, 0) });
        look.Children.Add(theme.Panel);
        var lookPiece = Piece(look);

        var header = new Grid { Margin = new Thickness(10, 8), ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
        Grid.SetColumn(sectionsPiece, 0); Grid.SetColumn(lookPiece, 1);
        header.Children.Add(sectionsPiece); header.Children.Add(lookPiece);
        _band.Classes.Add("band");
        _band.Child = NavigationLight.Wrap(header, _groupSwitches.Values.Cast<Button>()
            .Concat([docs, about]).Concat(language.Panel.Children.OfType<Button>()).Concat(theme.Panel.Children.OfType<Button>()));
        Ui.Paint(_busyBar, ProgressBar.ForegroundProperty, "Quasar");
        Ui.Paint(_busyBar, ProgressBar.BackgroundProperty, "BorderSoft");

        // ------------------------------------------------ the body
        foreach (var p in _pages.Values) { p.View.IsVisible = false; _body.Children.Add(p.View); }

        // ------------------------------------------------ the journal
        _journalScroll.Content = _journal;
        _journalScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _journalScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        var copy = Ui.IconBtn("copy", () => _ = CopyJournalAsync(), "small", "Копирует журнал в буфер обмена.");
        var clear = Ui.IconBtn("trash", () => _journal.Children.Clear(), "small", "Очищает окно журнала. Файл журнала за день остаётся в ._runtime\\logs.");
        var folder = Ui.IconBtn("folder-open", () => Exec.Open(Paths.Logs), "small", "Открыть папку с файлами журнала (по одному на день) и журналами установщиков.");
        var hide = Ui.IconBtn("chevron-down", ToggleJournal, "small", "Свернуть журнал");
        var journalTitle = Ui.Text("ЖУРНАЛ", "cardtitle");
        journalTitle.VerticalAlignment = VerticalAlignment.Center; journalTitle.Margin = new Thickness(0, 0, 8, 0);
        var journalActions = Ui.HStack(4, copy, clear, folder, hide);
        var journalHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(10, 8, 8, 5) };
        Grid.SetColumn(journalActions, 1);
        journalHead.Children.Add(journalTitle); journalHead.Children.Add(journalActions);
        var journalGrid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(journalHead, 0); Grid.SetRow(_journalScroll, 1);
        _journalScroll.Margin = new Thickness(10, 0, 10, 8);
        journalGrid.Children.Add(journalHead); journalGrid.Children.Add(_journalScroll);
        _journalBox.Child = journalGrid;
        _splitter.Classes.Add("journal");
        ToolTip.SetTip(_splitter, "Потяни, чтобы изменить размер журнала.");
        _splitter.PointerEntered += (_, _) => _journalRule.Classes.Set("active", true);
        _splitter.PointerExited += (_, _) => _journalRule.Classes.Set("active", false);
        _splitter.DragCompleted += (_, _) =>
        {
            if (_journalOnRight) Session.Settings.JournalWidth = (int)Math.Round(_journalColumn.ActualWidth);
            else Session.Settings.JournalHeight = (int)Math.Round(_journalRow.ActualHeight);
            Session.Settings.Save();
        };
        _journalBox.Classes.Add("bar");

        // ------------------------------------------------ the status line
        _journalToggle.Content = _journalSwitch;
        _journalToggle.Click += (_, _) => ToggleJournal();
        ToolTip.SetTip(_journalToggle, "Показать или скрыть журнал: всё, что делает программа, и вывод установщиков. Ctrl+J. Открывается сам, когда начинается операция.");
        foreach (var label in new[] { _notice, _busyText })
        {
            label.Classes.Add("caption");
            label.VerticalAlignment = VerticalAlignment.Center;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.TextWrapping = TextWrapping.NoWrap;
            label.Bind(ToolTip.TipProperty, label.GetObservable(TextBlock.TextProperty));
        }
        _busyStop = Ui.Btn("СТОП", () => Session.CancelOperation(), "small warn", "Останавливает выполняемую операцию. Установщик, который работает с правами администратора, не останавливается: прерванная на полпути установка хуже доведённой.");
        _busyStop.Margin = new Thickness(0);
        Grid.SetColumn(_busyStop, 1);
        _busy.Children.Add(_busyText); _busy.Children.Add(_busyStop);
        var status = new Grid { Children = { _notice, _busy }, ClipToBounds = true };
        _journalToggle.Margin = new Thickness(0);
        _journalToggle.Height = 32;
        _journalToggle.VerticalAlignment = VerticalAlignment.Center;

        // ------------------------------------------------ the permanent buttons
        ToggleButton ToolSwitch(string id, Control content, string style)
        {
            var page = _pages[id];
            var chip = new ToggleButton { Content = content };
            chip.Classes.Add(style);
            chip.Margin = new Thickness(0);
            Avalonia.Automation.AutomationProperties.SetName(chip, page.Title);
            ToolTip.SetTip(chip, page.Tip + "\nЕщё раз — вернуться к разделу.");
            chip.Click += (_, _) => GoTool(id);
            _toolSwitches[id] = chip;
            return chip;
        }
        var downloads = _pages["downloads"];
        var tools = ToolSwitch("downloads", new StackPanel { Children = { NameRow("folder-archive", downloads.Title), Hint(downloads.Hint) } }, "nav");
        tools.MinWidth = 110;
        tools.CornerRadius = new CornerRadius(10);

        _downloadHint.Classes.Add("hint"); _installHint.Classes.Add("hint");
        var downloadRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, Children = { Ui.Icon("download", 13), _downloadName } };
        var installRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, Children = { Ui.Icon("package-check", 13), _installName } };
        _downloadName.VerticalAlignment = VerticalAlignment.Center; _installName.VerticalAlignment = VerticalAlignment.Center;
        Ui.PixelWord(_downloadName); Ui.PixelWord(_installName);
        _download.Content = new StackPanel { Children = { downloadRow, _downloadHint } };
        _install.Content = new StackPanel { Children = { installRow, _installHint } };
        foreach (var hint in new[] { _downloadHint, _installHint })
        {
            hint.TextTrimming = TextTrimming.CharacterEllipsis;
            hint.TextWrapping = TextWrapping.NoWrap;
        }
        foreach (var b in new[] { _download, _install }) { b.Classes.Add("act"); b.Margin = new Thickness(0); b.MinWidth = 190; b.MaxWidth = 236; }
        _download.Classes.Add("download"); _install.Classes.Add("run");
        // Names for UI Automation (the AutomationId is the Name): a check of the built program presses these buttons without the mouse.
        _download.Name = "BottomDownload"; _install.Name = "BottomInstall";
        Avalonia.Automation.AutomationProperties.SetName(_download, "СКАЧАТЬ");
        Avalonia.Automation.AutomationProperties.SetName(_install, "УСТАНОВИТЬ");
        _download.Click += (_, _) =>
        {
            if (IdeKit.Find(_app) is { } product)
                _ = Session.RunAsync(product.Name, async (progress, _, cancel) => Log.Ok(await IdeKit.DownloadAsync(product, false, progress, cancel)));
            else _ = Actions.DownloadAsync(_app);
        };
        _install.Click += (_, _) => _ = InstallOrUpdateAsync(_app);
        ToolTip.SetTip(_download, "Скачивает в папку Download последнюю версию для раздела, выбранного вверху: установщик (режим «В систему») или портативную сборку. Серая — скачанное уже последнее.");
        ToolTip.SetTip(_install, "Ставит программу раздела, выбранного вверху (режим «В систему»), или разворачивает портативную сборку — с опциями страницы раздела. Нет скачанного — сначала скачивает.");
        var sep = new Border { Classes = { "vsep" }, Margin = new Thickness(8, 4) };
        sep.Bind(IsVisibleProperty, _install.GetObservable(IsVisibleProperty));
        _agentRemoval = Ui.Btn("УДАЛИТЬ…", () => GoApp("ai-remove"), icon:"trash");
        _windowsRemoval = Ui.Btn("УДАЛИТЬ…", () => Exec.Open("ms-settings:appsfeatures"), icon:"trash");
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _removal, _download, sep, _install } };
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Margin = new Thickness(12, 6), ColumnSpacing = 12 };
        Grid.SetColumn(status, 1); Grid.SetColumn(actions, 2); Grid.SetColumn(_journalToggle, 3);
        buttons.Children.Add(tools); buttons.Children.Add(status); buttons.Children.Add(actions); buttons.Children.Add(_journalToggle);
        var bottomBar = new Border { Child = buttons };
        bottomBar.Classes.Add("bar");

        var root = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto), _journalColumn },
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(1, GridUnitType.Star) { MinHeight = 180 },
                new RowDefinition(GridLength.Auto),
                _journalRow,
                new RowDefinition(GridLength.Auto),
            },
        };
        Grid.SetRow(_band, 0); Grid.SetRow(_body, 1); Grid.SetRow(bottomBar, 4);
        Grid.SetColumnSpan(_band, 4); Grid.SetColumnSpan(bottomBar, 4);
        Grid.SetColumnSpan(_busyBar, 4);
        Grid.SetRow(_rail, 1); Grid.SetRowSpan(_rail, 3);
        Grid.SetColumn(_body, 1);
        root.Children.Add(_band); root.Children.Add(_busyBar); root.Children.Add(_rail); root.Children.Add(_body);
        root.Children.Add(_journalRule); root.Children.Add(_splitter); root.Children.Add(_journalBox); root.Children.Add(bottomBar);
        Content = root;
        SizeChanged += (_, _) => { UpdateRail(); LayoutJournal(); };
        ScalingChanged += (_, _) => LayoutJournal();
        UpdateRail();
        SetJournal(Session.Settings.JournalOpen);

        // ------------------------------------------------ wiring
        Log.Line += (time, level, text) => Session.UI(() => AddJournal(time, level, text));
        Session.Notice += (text, level) =>
        {
            _notice.Text = text;
            Ui.Ink(_notice, level switch { Level.Ok => "Run", Level.Warn => "AmberInk", Level.Bad => "BurnInk", _ => "TextMuted" });
            _noticeTimer.Stop(); _noticeTimer.Start();
        };
        _noticeTimer.Tick += (_, _) => { _notice.Text = ""; _noticeTimer.Stop(); };
        Session.Started += () => { if (Current != "local-servers") ShowJournal(true); };
        Session.BusyChanged += () =>
        {
            _busy.IsVisible = Session.Busy;
            _notice.IsVisible = !Session.Busy;
            _busyText.Text = Session.BusyText;
            _busyStop.IsEnabled = Session.Stoppable;
            ShowProgress();
            ApplyButtons();
            foreach (var chip in _appSwitches.Values) chip.IsEnabled = true;
        };
        Session.ProgressChanged += ShowProgress;
        ComponentUpdates.Changed += () => Session.UI(() => { ApplyLights(); ApplyButtons(); });
        Versions.Changed += () => Session.UI(() => { ApplyLights(); _ = RefreshAsync(); });
        Session.Refresh += () => _ = Task.Run(ComponentUpdates.Scan);
        Activated += (_,_) => { if (!Session.Busy) _ = Task.Run(ComponentUpdates.Scan); };
        Session.Refresh += ApplyRemoval;
        Session.Refresh += () => _ = RefreshAsync();
        Lang.Changed += () => _ = RefreshAsync();
        _stateTimer.Tick += (_, _) => { if (!Session.Busy) _ = RefreshAsync(); };
        _stateTimer.Start();
        KeyDown += OnKey;
        bool shuttingDown = false;
        Closing += async (_, e) =>
        {
            Session.Settings.Save();
            if (!servers.HasSession) return;
            e.Cancel = true;
            if (shuttingDown) return;
            shuttingDown = true;
            try
            {
                await servers.CloseAsync();
                Dispatcher.UIThread.Post(Close);
            }
            catch (Exception ex) { Session.Notify(ex.Message, Level.Bad); }
            finally { shuttingDown = false; }
        };
        Closed += (_, _) =>
        {
            ((WorkspaceView)_pages["workspace"].View).Close();
            BasaltKit.Stop();
        };
        SingleInstance.Listen(() => Dispatcher.UIThread.Post(() => { if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); }));

        _app = AppIds.Contains(Session.Settings.Section) ? Session.Settings.Section : "pwsh";
        ShowPage();
        Lang.Walk(this);
        _ = RefreshAsync();
        _ = Task.Run(ComponentUpdates.Scan);
        Opened += (_, _) =>
        {
            // the last answer is in ._runtime\updates.json and is shown at once; the sources are asked only when it is old
            if (Session.Settings.CheckOnStart && DevShots.Dir == null) _ = Versions.CheckAsync(false);
            if (DevShots.Dir != null) _ = DevShots.RunAsync(this);
        };
    }

    void ShowProgress()
    {
        _busyText.Text = Session.BusyText;
        _busyBar.IsVisible = Session.Busy;
        _busyBar.IsIndeterminate = Session.Busy && Session.Progress < 0;
        if (Session.Progress >= 0) _busyBar.Value = Session.Progress;
    }

    /// <summary>The window opens at a size where every page shows its buttons; on a smaller screen it is made to fit the working area.</summary>
    void FitToScreen()
    {
        try
        {
            if (Screens.Primary is not { } screen) return;
            var area = screen.WorkingArea;
            var scale = screen.Scaling > 0 ? screen.Scaling : 1;
            Width = Math.Min(Width, area.Width / scale - 16);
            Height = Math.Min(Height, area.Height / scale - 42);
            MinWidth = Math.Min(MinWidth, Width);
            MinHeight = Math.Min(MinHeight, Height);
        }
        catch { }
    }

    void UpdateRail()
    {
        var width = Bounds.Width > 0 ? Bounds.Width : Width;
        var compact = Session.Settings.CompactNavigation || width < 1120;
        foreach (var tab in _groupSwitches.Values)
            tab.Padding = new Thickness(width < 1140 ? 6 : 12, 0);
        if (_compact == compact) return;
        _compact = compact;
        _rail.Width = compact ? 56 : 180;
        foreach (var (id, label) in _railWords)
        {
            label.IsVisible = !compact;
            _appSwitches[id].HorizontalContentAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        }
        _railToggle.Content = Hairline.Icon(compact ? "chevron-right" : "chevron-left");
        var hint = Lang.T(compact ? "Развернуть боковую панель" : "Свернуть боковую панель");
        ToolTip.SetTip(_railToggle, hint);
        Avalonia.Automation.AutomationProperties.SetName(_railToggle, hint);
    }

    void Add(string id, string title, string hint, string tip, Control view) => _pages[id] = new Page(id, title, hint, tip, view);

    static StackPanel NameRow(string icon, string text) => new()
    {
        Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center,
        Children = { Ui.Icon(icon, 13), Ui.Label(text) },
    };

    static TextBlock Hint(string text)
    {
        var t = new TextBlock { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
        t.Classes.Add("hint");
        return t;
    }

    // ------------------------------------------------------------ pages

    void GoApp(string id)
    {
        _app = id; _page = "app";
        Session.Settings.Section = id; Session.Settings.Save();
        ShowPage();
        _ = RefreshAsync();
    }

    void GoTool(string id)
    {
        _page = _page == id ? "app" : id;
        ShowPage();
    }

    /// <summary>Any id: a section (opens its page) or a tool (opens it). Used by the shots.</summary>
    public void Go(string id)
    {
        if (AppIds.Contains(id)) { GoApp(id); return; }
        if (ToolIds.Contains(id)) { _page = id; ShowPage(); }
    }

    /// <summary>The mode of a section from outside (the shots).</summary>
    public void SetMode(string id, string mode)
    {
        if (_pages.TryGetValue(id, out var page) && page.View is KitView view) { view.SetMode(mode); ApplyRemoval(); }
        _ = RefreshAsync();
    }

    void ShowPage()
    {
        var shown = _page == "app" ? _app : _page;
        var group = Groups.First(item => item.Products.Contains(_app));
        _lastInGroup[group.Id] = _app;
        foreach (var (id, tab) in _groupSwitches) tab.IsChecked = id == group.Id;
        foreach (var (id, tab) in _appSwitches) tab.IsVisible = group.Products.Contains(id);
        foreach (var p in _pages.Values) p.View.IsVisible = p.Id == shown;
        foreach (var (id, chip) in _appSwitches) chip.IsChecked = id == _app;
        foreach (var (id, chip) in _toolSwitches) chip.IsChecked = id == _page;
        if (_pages[shown].View is KitView kit) _ = kit.RefreshAsync();
        if (_pages[shown].View is AgentRemovalView removal) _ = removal.RefreshAsync();
        if (_pages[shown].View is WslView wsl) wsl.Refresh();
        if (_pages[shown].View is LocalAiView localAi) localAi.Refresh();
        if (_pages[shown].View is PortableKitView portableKit) portableKit.Refresh();
        if (_pages[shown].View is LocalAgentView localAgent) localAgent.Refresh();
        if (_pages[shown].View is ComponentCareView care) care.Refresh();
        if (_pages[shown].View is LocalServersView servers) servers.Refresh();
        ApplyButtons();
    }

    public string Current => _page == "app" ? _app : _page;
    public IEnumerable<string> PageIds => AppIds.Concat(ToolIds);

    // ------------------------------------------------------------ the state of the sections

    async Task RefreshAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            _states = await Task.Run(() => Actions.Kits.ToDictionary(id => id, Actions.StateOf));
            ApplyLights();
            ApplyButtons();
        }
        catch (Exception ex) { Log.Warn(Lang.F("Состояние разделов не прочитано: {0}", ex.Message)); }
        finally { _refreshing = false; }
    }

    void ApplyLights()
    {
        foreach (var id in AppIds)
        {
            var (dot, text, system, portable) = _lights[id];
            if (IdeKit.Find(id) is {} product)
            {
                var app=ComponentUpdates.Get(IdeKit.VersionKey(product,false));
                var zip=ComponentUpdates.Get(IdeKit.VersionKey(product,true));
                var useZip=product.Portable.Length>0 && (app.Installed=="" || zip.Update==true);
                var status=useZip ? zip : app;
                dot.IsVisible=text.IsVisible=status.Installed.Length!=0;
                system.IsVisible=!useZip && dot.IsVisible;
                portable.IsVisible=useZip && dot.IsVisible;
                Ui.SetDot(dot,status.Ink);
                text.Text=status.Text;
                continue;
            }
            if (!_states.TryGetValue(id, out var s))
            {
                dot.IsVisible = text.IsVisible = system.IsVisible = portable.IsVisible = false;
                continue;
            }
            if (id=="vscode" && !s.Installed && s.Mode=="portable" && VsCodeKit.SystemExe() is {} code)
            {
                var version=Kit.FileVersion(code);
                s=s with {Installed=version.Length>0,Mode="system",Version=version,Latest=Versions.Of("vscode."+VsCodeKit.InstalledKind(code))};
            }
            var ink = !s.Installed ? (id=="vscode"?"CrumbInk":"UpdateInk") : s.Newer == true ? "UpdateInk" : s.Newer == false ? "Run" : "CrumbInk";
            if (s.Summary != null)
            {
                // a section of several programs: its summary, green when all are there and the latest
                Ui.SetDot(dot, s.AllCurrent == true ? "Run" : s.AllCurrent == false ? "UpdateInk" : "CrumbInk");
                text.Text = s.Summary;
                system.IsVisible = portable.IsVisible = false;
                continue;
            }
            Ui.SetDot(dot, ink);
            text.Text = !s.Installed ? Lang.T(s.Mode == "portable" ? "не развёрнут" : "не установлен")
                : s.Newer == true ? Lang.F("{0} → {1}", s.Version, s.Latest) : s.Version;
            system.IsVisible = s.Mode != "portable"; portable.IsVisible = s.Mode == "portable";
        }
    }

    static KitState FooterState(IdeKit.Product product)
    {
        var current = ComponentUpdates.Get(IdeKit.VersionKey(product,false));
        return new KitState(product.Id,"system",current.Installed.Length > 0,current.Installed,"",IdeKit.LatestVersion(product,false),"","");
    }

    async Task InstallOrUpdateAsync(string id)
    {
        if (Session.Busy || _page != "app") return;
        var product = IdeKit.Find(id);
        if (id == AiKit.Id) { await Actions.InstallAsync(id); return; }
        var state = product != null ? FooterState(product) : Actions.StateOf(id);
        if (state.Summary == null && state.Installed && state.Newer != true)
        {
            if (state.Newer == null)
                await Session.RunAsync(Lang.T("Проверка обновлений"), (_,_,ct) => product != null ?
                    IdeKit.CheckAsync(product,ct) : Versions.CheckAsync(true,ct));
            else Session.Notify(Lang.T("Установлена актуальная версия."),Level.Note);
            return;
        }
        if (product != null)
            await Session.RunAsync(product.Name,(progress,stop,ct) => IdeKit.InstallAsync(product,false,progress,stop,ct));
        else await Actions.InstallAsync(id);
    }

    void ApplyRemoval()
    {
        var current = _pages[_app].View;
        Button? action = _page != "app" || Session.Busy ? null : current switch
        {
            KitView { Portable:false, Removal:null } => _windowsRemoval,
            KitView kit => kit.Removal,
            IdeView ide => ide.Removal,
            AiView => _agentRemoval,
            _ => null
        };
        if (action == _windowsRemoval)
            action.IsVisible = _states.TryGetValue(_app,out var state) && state.Mode == "system" && state.Installed;
        if (ReferenceEquals(_removal.Content,action)) return;
        _removal.Content = action;
        if (action == null) return;
        Avalonia.Automation.AutomationProperties.SetAutomationId(action,"BottomRemove");
        action.Classes.Remove("small");
        action.Classes.Remove("danger");
        Ui.SetClass(action,"act",true);
        action.Margin = new Thickness(0,0,28,0);
        action.MinWidth = 176;
        var hint = current switch
        {
            KitView { Portable:true } => "Папка в Корзину",
            PythonView => "Версия или полное удаление",
            AiView => "CLI или полное удаление",
            IdeView when _app == "herdr" => "Herdr App в Корзину",
            _ when action == _windowsRemoval => "Приложения Windows",
            _ => "Средствами Windows"
        };
        var title = (Control)Ui.BuildContent("УДАЛИТЬ…","trash");
        title.HorizontalAlignment = HorizontalAlignment.Center;
        action.Content = new StackPanel { Children = { title, new TextBlock { Text=hint, Classes={"hint"} } } };
        Avalonia.Automation.AutomationProperties.SetName(action,Lang.T("УДАЛИТЬ…") + " · " + Lang.T(hint));
        Lang.Walk(action);
    }

    void ApplyButtons()
    {
        ApplyRemoval();
        var product = IdeKit.Find(_app);
        var s = product != null ? FooterState(product) : _states.GetValueOrDefault(_app);
        Ui.SetClass(_install, "update", s is { Summary: null, Installed: true, Newer: true });
        _download.IsVisible = _install.IsVisible = !Session.Busy && _page == "app" && (product != null || Actions.Kits.Contains(_app));
        if (s == null)
        {
            _installName.Text = Lang.T("УСТАНОВИТЬ");
            _installHint.Text = _downloadHint.Text = Actions.Kits.Contains(_app) ? Actions.Name(_app) : "";
            _download.IsEnabled = _install.IsEnabled = false;
            return;
        }
        var busy = Session.Busy;
        var name = product?.Name ?? Actions.Name(_app);
        var canDownload = Actions.CanDownload(_app);
        if (s.Summary != null)
        {
            _download.IsEnabled = false;
            _downloadHint.Text = Lang.T("Установщики разработчиков");
            _install.IsEnabled = !busy && s.AllCurrent != true;
            _installName.Text = Lang.T(s.Installed ? "ОБНОВИТЬ" : "УСТАНОВИТЬ");
            _installHint.Text = s.AllCurrent == true ? Lang.F("Актуально · {0}", s.Summary) : Lang.F("С обновлением · {0}", s.Summary);
            Avalonia.Automation.AutomationProperties.SetName(_install, _installName.Text);
            return;
        }
        _download.IsEnabled = !busy && canDownload && s.DownloadDue;
        _downloadHint.Text = !canDownload ? Lang.F("{0}: из Магазина Windows", name)
            : s.Latest.Length == 0 ? Lang.F("{0}: версия неизвестна", name)
            : s.DownloadDue ? Lang.F("{0}: {1} в Download", name, s.Latest)
            : Lang.F("{0}: скачана последняя", name);
        _install.IsEnabled = !busy && (!s.Installed || s.Newer != false);
        _installName.Text = Lang.T(s.Installed ? "ОБНОВИТЬ" : "УСТАНОВИТЬ");
        _installHint.Text = !s.Installed ? (s.Latest.Length > 0 ? Lang.F("{0}: поставить {1}", name, s.Latest) : Lang.F("{0}: поставить", name))
            : s.Newer == true ? Lang.F("{0}: {1} → {2}", name, s.Version, s.Latest)
            : s.Newer == null ? Lang.F("{0} · проверка",name) : Lang.F("Актуально · {0}",s.Version);
        Avalonia.Automation.AutomationProperties.SetName(_install, _installName.Text);
    }

    public void ApplyLanguage(string id)
    {
        Session.Settings.Language = id; Session.Settings.Save();
        Lang.Set(id); Lang.Walk(this);
        _language?.Select(id, false);
        UpdateJournalSwitch();
        ApplyLights(); ApplyButtons();
    }

    public void ApplyTheme(string id)
    {
        Session.Settings.Theme = id; Session.Settings.Save();
        App.SetTheme(id);
        _theme?.Select(id, false);
    }

    public void ShowJournal(bool on) { if (_journalBox.IsVisible != on) ToggleJournal(); }

    // ------------------------------------------------------------ the journal

    void AddJournal(DateTime time, LogLevel level, string text)
    {
        var line = new TextBlock { Text = $"{time:HH:mm:ss}  {text}", TextWrapping = TextWrapping.Wrap };
        line.Classes.Add("mono");
        line.FontSize = 11;
        if (level == LogLevel.Step) { line.FontWeight = FontWeight.SemiBold; line.Margin = new Thickness(0, 4, 0, 0); }
        Ui.Ink(line, level switch { LogLevel.Ok => "Run", LogLevel.Warn => "AmberInk", LogLevel.Error => "BurnInk", LogLevel.Raw => "TextMuted", LogLevel.Step => "SeaInk", _ => "TextMain" });
        _journal.Children.Add(line);
        while (_journal.Children.Count > 800) _journal.Children.RemoveAt(0);
        Dispatcher.UIThread.Post(() => _journalScroll.ScrollToEnd(), DispatcherPriority.Background);
    }

    void ToggleJournal()
    {
        SetJournal(!_journalBox.IsVisible);
        if (DevShots.Dir == null) { Session.Settings.JournalOpen = _journalBox.IsVisible; Session.Settings.Save(); }
        if (_journalBox.IsVisible) Dispatcher.UIThread.Post(() => _journalScroll.ScrollToEnd(), DispatcherPriority.Background);
    }

    void SetJournal(bool on)
    {
        _journalBox.IsVisible = on;
        _splitter.IsVisible = on;
        _journalRule.IsVisible = on;
        _journalToggle.IsChecked = on;
        UpdateJournalSwitch();
        LayoutJournal();
    }

    void UpdateJournalSwitch()
    {
        var opened = _journalBox.IsVisible;
        var caption = Lang.T(opened ? "Свернуть журнал" : "Развернуть журнал");
        _journalLabel.Text = Lang.T("ЖУРНАЛ");
        _journalSwitch.Children.Clear();
        _journalSwitch.Children.Add(Ui.Icon(opened ? "chevron-down" : "chevron-up"));
        _journalSwitch.Children.Add(_journalLabel);
        Avalonia.Automation.AutomationProperties.SetName(_journalToggle, caption);
    }

    void LayoutJournal()
    {
        var opened = _journalBox.IsVisible;
        var clientWidth = Bounds.Width > 0 ? Bounds.Width : Width;
        var clientHeight = Bounds.Height > 0 ? Bounds.Height : Height;
        _journalOnRight = clientWidth >= 1140;
        var side = _journalOnRight;
        var ruleSize = 1 / Math.Max(1, RenderScaling);
        foreach (var control in new Control[] { _splitter, _journalRule })
        {
            Grid.SetRow(control, side ? 1 : 2);
            Grid.SetColumn(control, side ? 2 : 1);
            Grid.SetColumnSpan(control, side ? 1 : 3);
        }
        Grid.SetRow(_journalBox, side ? 1 : 3);
        Grid.SetColumn(_journalBox, side ? 3 : 1);
        Grid.SetColumnSpan(_journalBox, side ? 1 : 3);
        _splitter.ResizeDirection = side ? GridResizeDirection.Columns : GridResizeDirection.Rows;
        _splitter.Cursor = new Cursor(side ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth);
        _splitter.Width = side ? 5 : double.NaN;
        _splitter.Height = side ? double.NaN : 5;
        _journalRule.Width = side ? ruleSize : double.NaN;
        _journalRule.Height = side ? double.NaN : ruleSize;
        _journalRule.HorizontalAlignment = side ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        _journalRule.VerticalAlignment = side ? VerticalAlignment.Stretch : VerticalAlignment.Center;
        var minimumWidth = opened && side ? 248 : 0;
        var minimumHeight = opened && !side ? 90 : 0;
        _journalColumn.MinWidth = minimumWidth;
        _journalColumn.MaxWidth = Math.Max(minimumWidth, clientWidth - _rail.Width - 620);
        _journalRow.MinHeight = minimumHeight;
        _journalRow.MaxHeight = Math.Max(minimumHeight, Math.Round(Math.Min(clientHeight * 0.24, clientHeight - 475)));
        _journalColumn.Width = new GridLength(minimumWidth == 0 ? 0
            : Math.Clamp(Session.Settings.JournalWidth, minimumWidth, _journalColumn.MaxWidth), GridUnitType.Pixel);
        _journalRow.Height = new GridLength(minimumHeight == 0 ? 0
            : Math.Clamp(Session.Settings.JournalHeight, minimumHeight, _journalRow.MaxHeight), GridUnitType.Pixel);
    }

    async Task CopyJournalAsync()
    {
        var text = string.Join(Environment.NewLine, _journal.Children.OfType<TextBlock>().Select(t => t.Text));
        if (Clipboard is { } clipboard) await clipboard.SetTextAsync(text);
        Session.Notify(Lang.T("Журнал скопирован"), Level.Note);
    }

    // ------------------------------------------------------------ keys, docs

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1) { OpenDocs(); e.Handled = true; return; }
        if (e.Key == Key.Escape && _page != "app" && e.KeyModifiers == KeyModifiers.None) { _page = "app"; ShowPage(); e.Handled = true; return; }
        if (e.KeyModifiers == KeyModifiers.Control)
        {
            if (e.Key == Key.J) { ToggleJournal(); e.Handled = true; return; }
            if (e.Key is >= Key.D1 and <= Key.D8)
            {
                var ids = Actions.Kits.Concat(ToolIds).ToArray();
                var index = e.Key - Key.D1;
                if (index < ids.Length) Go(ids[index]);
                e.Handled = true;
            }
        }
    }

    void OpenDocs()
    {
        var name = Lang.Code == "en" ? "USER_GUIDE_EN.md" : "USER_GUIDE_RU.md";
        var file = new[] { Path.Combine(Paths.Root, "Docs", name), Path.Combine(Paths.Root, "README.md") }.FirstOrDefault(File.Exists);
        if (file != null) Exec.Open(file); else Go("about");
    }
}
