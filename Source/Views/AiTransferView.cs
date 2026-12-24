using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

public sealed partial class AiTransferView : ScrollViewer
{
    sealed record Choice(string Key, string Label)
    {
        public override string ToString() => Label;
    }

    sealed record Entry(string Key, string App, string Title, string Project, DateTime Updated,
        bool Archived, bool Complete, long Bytes);
    sealed record Category(string Key, string App, string Name, long Bytes, bool Default);
    sealed record Source(string App, string State, int Chats);

    sealed class Selection
    {
        public string? Path;
        public string? Fingerprint, Stamp;
        public bool NotesOnly;
        public readonly Dictionary<string, string> Checks = new();
        public string Verified = "";
        public string? Plan;
        public Entry[] Entries = Array.Empty<Entry>();
        public Category[] Categories = Array.Empty<Category>();
        public Source[] Sources = Array.Empty<Source>();
        public readonly HashSet<string> Chats = new();
        public readonly HashSet<string> Data = new();
        public int Warnings;
        public bool Loaded;
    }

    static readonly Dictionary<string, string> Apps = new()
    {
        ["claude"] = "Claude Code", ["claude_desktop"] = "Claude Desktop", ["codex"] = "Codex",
        ["grok"] = "Grok CLI", ["chatgpt"] = "ChatGPT Desktop",
    };
    static readonly Dictionary<string, string> Categories = new()
    {
        ["memory"] = "Память", ["settings"] = "Настройки", ["instructions"] = "Инструкции и правила",
        ["skills"] = "Навыки", ["plugins"] = "Плагины", ["automations"] = "Автоматизации",
        ["extras"] = "Дополнительные данные профиля", ["cache"] = "Кэш",
    };

    const int PageSize = 40;
    readonly Selection _export = new(), _import = new();
    readonly ToggleButton _exportTab = Ui.Chip("РЕЗЕРВИРОВАНИЕ", pick: true);
    readonly ToggleButton _importTab = Ui.Chip("ВОССТАНОВЛЕНИЕ", pick: true);
    readonly StackPanel _header = Ui.VStack(6), _body = Ui.VStack(10), _sessions = Ui.VStack(3);
    readonly TextBlock _summary = Ui.Note(""), _inventory = Ui.Note(""), _pages = Ui.Note("");
    readonly ComboBox _app = new() { MinWidth = 142 }, _project = new() { MinWidth = 148, MaxWidth = 270 };
    readonly ComboBox _history = new() { MinWidth = 130 };
    readonly CalendarDatePicker _since = new() { MinWidth = 143 }, _until = new() { MinWidth = 143 };
    readonly TextBox _search = new() { PlaceholderText = "Поиск сессий по названию, проекту или ID" };
    readonly TextBox _mapping = new() { AcceptsReturn = true, MinHeight = 48, MaxHeight = 108, PlaceholderText = "C:\\Старый проект => S:\\Новый проект" };
    readonly CheckBox _overwrite = new() { Content = "Заменить один выбранный диалог" };
    readonly CheckBox _profileOverwrite = new() { Content = "Разрешить замену выбранных данных профиля" };
    readonly CheckBox _allowPaths = new() { Content = "Разрешить сохранённые абсолютные пути" };
    readonly CheckBox _allowNewerCli = new() { Content = "Проверять восстановление сессий на более новых CLI Codex и Grok" };
    readonly CheckBox _mergeMemory = new() { Content = "Объединять индексы Markdown-памяти", IsChecked = true };
    readonly StackPanel _categoryList = Ui.VStack(3);
    readonly ToggleButton _sourceToggle = Ui.Chip("ВЫБРАТЬ КОПИЮ");
    readonly ToggleButton _filtersToggle = Ui.Chip("ФИЛЬТРЫ");
    readonly ToggleButton _profileToggle = Ui.Chip("ДАННЫЕ ПРОФИЛЕЙ");
    readonly Button _write, _showPlan, _prev, _next, _scan, _zip, _folder, _rollback;
    readonly WrapPanel _exportTools, _importTools;
    bool _importing, _updatingFilters;
    int _page;
    Selection Current => _importing ? _import : _export;
    Window? Owner => TopLevel.GetTopLevel(this) as Window;

    public AiTransferView()
    {
        _scan = Ui.Btn("ОБНАРУЖИТЬ ДАННЫЕ AI", () => _ = LoadAsync(_export, null), "small", icon: "search");
        _zip = Ui.Btn("ОТКРЫТЬ КОПИЮ", () => _ = PickAsync(false), "small", icon: "file-text");
        _folder = Ui.Btn("ОТКРЫТЬ ПАПКУ", () => _ = PickAsync(true), "small", icon: "folder-open");
        _rollback = Ui.Btn("ОТКАТИТЬ ИМПОРТ", () => _ = RollbackAsync(), "small", icon: "rotate-ccw");
        _exportTools = Ui.Wrap(_scan);
        _importTools = Ui.Wrap(_zip, _folder, _rollback);
        _showPlan = Ui.Btn("ОТКРЫТЬ ПЛАН", () => { if (Current.Plan is { } path && File.Exists(path)) Exec.OpenText(path); }, "small");
        _write = Ui.Btn("ЭКСПОРТ", () => _ = WriteAsync(), "run", icon: "download");
        _prev = Ui.Btn("НАЗАД", () => { _page--; RenderSessions(); }, "small");
        _next = Ui.Btn("ДАЛЕЕ", () => { _page++; RenderSessions(); }, "small");
        _exportTab.Click += (_, _) => Mode(false);
        _importTab.Click += (_, _) => { Mode(true); ShowPending(); };
        foreach (var filter in new[] { _app, _project, _history })
            filter.SelectionChanged += (_, _) => FiltersChanged();
        _since.SelectedDateChanged += (_, _) => FiltersChanged();
        _until.SelectedDateChanged += (_, _) => FiltersChanged();
        _search.TextChanged += (_, _) => FiltersChanged();

        var days = Ui.Wrap(Ui.Label("С"), _since, Ui.Label("ПО"), _until,
            Ui.Btn("СБРОСИТЬ ДАТЫ", () => { _since.SelectedDate = null; _until.SelectedDate = null; }, "small"));
        foreach (var filter in new Control[] { _app, _project, _history, _since, _until })
            filter.Margin = new Thickness(0, 0, 6, 4);
        var filters = Ui.Card("ФИЛЬТРЫ СЕССИЙ", Ui.VStack(6, Ui.Wrap(_app, _project, _history), days, _search));
        _summary.Margin = new Thickness(0, 0, 8, 0);
        var tools = Ui.Wrap(_summary, Ui.Btn("ВСЕ НАЙДЕННЫЕ", () => SelectVisible(true), "small"),
            Ui.Btn("СНЯТЬ ВСЕ", () => SelectVisible(false), "small"));
        var list = Ui.Card("СЕССИИ", Ui.VStack(4, tools, _sessions, Ui.Wrap(_prev, _pages, _next)));
        var paths = Ui.Card("ПУТИ ПРОЕКТОВ", Ui.VStack(5, Ui.Wrap(Ui.Btn("ВЫБРАТЬ НОВЫЙ ПУТЬ", () => _ = MapAsync(), "small")), Ui.Note("По одной замене на строку. Укажи старый и новый абсолютный путь через =>."),
            _mapping, _allowPaths, _mergeMemory, _overwrite, _profileOverwrite, _allowNewerCli));
        _body.Children.Add(Ui.Card("ДАННЫЕ ПРОФИЛЕЙ", _categoryList));
        _body.Children.Add(filters);
        _body.Children.Add(list);
        _body.Children.Add(paths);
        var presets = Ui.Wrap(Ui.Btn("ДИАЛОГИ И ПАМЯТЬ", () => Preset("default"), "small"),
            Ui.Btn("ТОЛЬКО ДИАЛОГИ", () => Preset("chats"), "small"),
            Ui.Btn("ТОЛЬКО ПАМЯТЬ", () => Preset("notes"), "small"), _preset);
        _actions = Ui.VStack(6, presets, Ui.Wrap(_write, _showPlan, _diagnose, _profileToggle, _filtersToggle), _report);
        _sourceToggle.IsCheckedChanged += (_, _) => RefreshControls();
        _filtersToggle.IsCheckedChanged += (_, _) => RefreshControls();
        _profileToggle.IsCheckedChanged += (_, _) => RefreshControls();
        _diagnose.Click += (_, _) => _ = DiagnoseAsync();
        Content = Ui.VStack(8, Ui.Wrap(_exportTab, _importTab, _sourceToggle), LibraryControls(), _header, _actions, _body);
        ((Control)Content).Margin = new Thickness(18, 14);
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Session.BusyChanged += Enable;
        Lang.Changed += () => Rebuild();
        _mapping.TextChanged += (_, _) => InvalidatePlan();
        _allowPaths.IsCheckedChanged += (_, _) => InvalidatePlan();
        _overwrite.IsCheckedChanged += (_, _) => InvalidatePlan();
        _profileOverwrite.IsCheckedChanged += (_, _) => InvalidatePlan();
        _allowNewerCli.IsCheckedChanged += (_, _) => InvalidatePlan();
        _mergeMemory.IsCheckedChanged += (_, _) => InvalidatePlan();
        Mode(false);
    }

    // Screenshot mode never scans live profiles or starts a CLI.
    internal void PreviewRecovery()
    {
        if (DevShots.Dir == null) return;
        Mode(true);
        var demo = Path.Combine("D:\\", "AI Backup");
        _root.Text = demo;
        _import.Loaded = true;
        _import.Path = Path.Combine(demo, "Audion-AI-Example.zip");
        _import.Verified = Lang.T("Опись и SHA-256 проверены");
        _import.Sources = new[] { new Source("codex", "found", 2), new Source("claude", "found", 1) };
        _import.Entries = new[]
        {
            new Entry("demo1", "codex", "Video project", "D:\\Media", DateTime.Today, false, true, 300000),
            new Entry("demo2", "codex", "Review", "D:\\Media", DateTime.Today, true, true, 700000),
            new Entry("demo3", "claude", "Notes", "D:\\Docs", DateTime.Today, false, true, 400000),
        };
        _import.Chats.UnionWith(_import.Entries.Select(x => x.Key));
        foreach (var chat in _import.Entries)
            _import.Checks[chat.Key] = Status("readable") + " · " + Lang.F("Сообщений {0}", 18);
        Rebuild();
        _actions.IsHitTestVisible = _body.IsHitTestVisible = false;
    }

    void Mode(bool import)
    {
        if (_importing != import)
        {
            _password.Text = _confirm.Text = _report.Text = "";
            _protect.IsChecked = false;
            if (_import.Path is { } path && Locked(path)) _import.Loaded = false;
            _sourceToggle.IsChecked = false;
        }
        _importing = import;
        Offset = default;
        _exportTab.IsChecked = !import;
        _importTab.IsChecked = import;
        Rebuild();
    }

    void Rebuild()
    {
        var current = Current;
        _header.Children.Clear();
        _header.Children.Add(_importing ? _importTools : _exportTools);
        RefreshControls();
        _inventory.Text = current.Loaded
            ? string.Join("  ·  ", current.Sources.Select(s => Lang.F("{0} — {1}, сессий {2}", AppName(s.App), SourceState(s.State), s.Chats)))
            : Lang.T(_importing ? "Выбери папку и проверь копию. Можно открыть ZIP, AIBAK или папку с описью 1–3." : "Обнаружь локальные профили, чтобы выбрать данные для экспорта.");
        _inventory.TextWrapping = TextWrapping.Wrap;
        if (_importing && current.Loaded && current.Path is { } path)
        {
            var source = Ui.Note(path);
            source.TextWrapping = TextWrapping.Wrap;
            _header.Children.Add(source);
        }
        if (!_importing || !current.Loaded) _header.Children.Add(_inventory);
        if (_importing) _header.Children.Add(_pending);
        if (current.Loaded && current.Warnings > 0) _header.Children.Add(Ui.Note(Lang.F("Предупреждений при чтении: {0}", current.Warnings)));
        _actions.IsVisible = _body.IsVisible = current.Loaded;
        if (_importing && current.Loaded && current.Verified.Length != 0) _header.Children.Add(Wrapped(current.Verified));
        _body.Children[3].IsVisible = _importing;
        _pending.IsVisible = _pending.Children.Count > 0;
        _report.IsVisible = !string.IsNullOrEmpty(_report.Text);
        Ui.SetLabel(_write, Lang.T(_importing ? "ПРОВЕРИТЬ ПЛАН" : "СОХРАНИТЬ"));
        Avalonia.Automation.AutomationProperties.SetName(_write, Lang.T(_importing ? "ПРОВЕРИТЬ ПЛАН" : "СОХРАНИТЬ"));
        var previousApp = Key(_app);
        var previousProject = Key(_project);
        var previousHistory = Key(_history);
        _updatingFilters = true;
        Fill(_app, new Choice("", Lang.T("Все приложения")), current.Entries.Select(e => e.App).Distinct()
            .Select(key => new Choice(key, AppName(key))), previousApp);
        Fill(_project, new Choice("", Lang.T("Все проекты")), current.Entries.Select(e => e.Project).Where(x => x.Length != 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).Select(key => new Choice(key, key)), previousProject);
        Fill(_history, new Choice("", Lang.T("Вся история")), new[] { new Choice("active", Lang.T("Активные")),
            new Choice("archived", Lang.T("Архив")) }, previousHistory);
        _updatingFilters = false;
        _since.PlaceholderText = Lang.T("Начало периода");
        _until.PlaceholderText = Lang.T("Конец периода");
        _categoryList.Children.Clear();
        foreach (var category in current.Categories)
        {
            if (current.NotesOnly && category.Name is not ("memory" or "instructions")) continue;
            var label = $"{AppName(category.App)} · {Lang.T(Categories.GetValueOrDefault(category.Name, category.Name))} · {Size(category.Bytes)}";
            var box = new CheckBox { Content = label, IsChecked = current.Data.Contains(category.Key) };
            box.IsCheckedChanged += (_, _) => Tick(current.Data, category.Key, box.IsChecked == true);
            _categoryList.Children.Add(box);
        }
        if (current.Categories.Length == 0) _categoryList.Children.Add(Ui.Note("Нет данных профилей в этом источнике."));
        if (Content is Control content) Lang.Walk(content);
        RenderSessions();
    }

    static DateTime LocalDate(JsonElement row)
    {
        if (row.TryGetProperty("updated", out var value) && value.ValueKind == JsonValueKind.Number &&
            value.TryGetDouble(out var seconds) && seconds is >= 0 and <= 253402300799)
            return DateTimeOffset.FromUnixTimeSeconds((long)seconds).LocalDateTime;
        return DateTime.UnixEpoch;
    }

    static string AppName(string key) => Apps.GetValueOrDefault(key, key);
    static string SourceState(string state) => Lang.T(state switch
    {
        "found" => "найден", "missing" => "не найден", "partial" => "частично доступен", _ => "формат не поддержан",
    });
    static string Size(long bytes) => Lang.F("{0:N1} МБ", bytes / 1048576d);
    static string Key(ComboBox combo) => (combo.SelectedItem as Choice)?.Key ?? "";

    static void Fill(ComboBox combo, Choice first, IEnumerable<Choice> choices, string selected)
    {
        var items = choices.Prepend(first).ToArray();
        combo.ItemsSource = items;
        combo.SelectedItem = items.FirstOrDefault(x => x.Key == selected) ?? first;
    }

    void FiltersChanged()
    {
        if (_updatingFilters) return;
        _page = 0;
        RenderSessions();
    }

    Entry[] Filtered()
    {
        var app = Key(_app);
        var project = Key(_project);
        var history = Key(_history);
        var query = _search.Text?.Trim() ?? "";
        var since = _since.SelectedDate?.Date;
        var until = _until.SelectedDate?.Date;
        return Current.Entries.Where(e => (app.Length == 0 || e.App == app) &&
            (project.Length == 0 || e.Project.Equals(project, StringComparison.OrdinalIgnoreCase)) &&
            (history.Length == 0 || e.Archived == (history == "archived")) &&
            (since == null || e.Updated.Date >= since) && (until == null || e.Updated.Date <= until) &&
            (e.Title.Contains(query, StringComparison.OrdinalIgnoreCase) || e.Project.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             e.Key.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
    }

    void SelectVisible(bool selected)
    {
        var current = Current;
        if (selected && current.NotesOnly) { current.Data.Clear(); current.NotesOnly = false; Rebuild(); }
        if (selected) current.Chats.UnionWith(Filtered().Where(e => !_importing || e.Complete).Select(e => e.Key));
        else
        {
            current.Chats.Clear();
            if (_importing) { current.Data.Clear(); Rebuild(); }
        }
        _overwrite.IsChecked = _profileOverwrite.IsChecked = false;
        InvalidatePlan();
        RenderSessions();
    }

    void Tick(HashSet<string> keys, string key, bool selected)
    {
        _overwrite.IsChecked = _profileOverwrite.IsChecked = false;
        if (selected) keys.Add(key); else keys.Remove(key);
        if (_importing && !selected && ReferenceEquals(keys, Current.Chats) && keys.Count == 0)
        {
            Current.Data.Clear();
            Rebuild();
        }
        if (Current.NotesOnly && Current.Chats.Count > 0) { Current.Data.Clear(); Current.NotesOnly = false; Rebuild(); }
        InvalidatePlan();
        UpdateSummary();
    }

    void RenderSessions()
    {
        var current = Current;
        var entries = Filtered();
        var pages = Math.Max(1, (entries.Length + PageSize - 1) / PageSize);
        _page = Math.Clamp(_page, 0, pages - 1);
        _sessions.Children.Clear();
        foreach (var entry in entries.Skip(_page * PageSize).Take(PageSize))
        {
            var title = string.IsNullOrWhiteSpace(entry.Title) ? entry.Key : entry.Title;
            var details = $"{AppName(entry.App)} · {entry.Updated.ToString("d", CultureInfo.CurrentCulture)} · {Size(entry.Bytes)}";
            if (entry.Project.Length != 0) details += " · " + entry.Project;
            if (entry.Archived) details += " · " + Lang.T("Архив");
            if (!entry.Complete) details += " · " + Lang.T("Только для архива");
            var text = Ui.VStack(1, new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = details, TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "note" } });
            var box = new CheckBox
            {
                Content = text, IsChecked = current.Chats.Contains(entry.Key),
                IsEnabled = !_importing || entry.Complete, HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            };
            Avalonia.Automation.AutomationProperties.SetName(box, title);
            ToolTip.SetTip(box, title + "\n" + details);
            box.IsCheckedChanged += (_, _) => Tick(current.Chats, entry.Key, box.IsChecked == true);
            if (current.Checks.TryGetValue(entry.Key, out var status))
                text.Children.Add(Wrapped(status));
            if (_importing)
            {
                var open = Ui.Btn(Lang.T("ЧИТАТЬ"), () => _ = ViewAsync(entry), "small");
                var row = new DockPanel();
                DockPanel.SetDock(open, Dock.Right);
                row.Children.Add(open);
                row.Children.Add(box);
                _sessions.Children.Add(row);
            }
            else _sessions.Children.Add(box);
        }
        if (entries.Length == 0) _sessions.Children.Add(Ui.Note(Lang.T("Сессий по этим фильтрам нет.")));
        _prev.IsVisible = _next.IsVisible = _pages.IsVisible = pages > 1;
        _prev.IsEnabled = _page > 0;
        _next.IsEnabled = _page < pages - 1;
        _pages.Text = $"{_page + 1} / {pages}";
        UpdateSummary(entries.Length);
    }

    void UpdateSummary(int? found = null)
    {
        var current = Current;
        var bytes = current.Entries.Where(e => current.Chats.Contains(e.Key)).Sum(e => e.Bytes) +
            current.Categories.Where(c => current.Data.Contains(c.Key)).Sum(c => c.Bytes);
        _preset.Text = current.NotesOnly ? Lang.T("Только Markdown · размер до фильтрации") :
            Lang.F("Диалогов {0} · категорий {1}", current.Chats.Count, current.Data.Count);
        _summary.Text = Lang.F("Найдено {0} · выбрано {1} · {2}", found ?? Filtered().Length, current.Chats.Count, Size(bytes));
        Enable();
    }

    void InvalidatePlan()
    {
        _import.Plan = null;
        _report.Text = "";
        _report.IsVisible = false;
        _showPlan.IsEnabled = false;
    }

    void Enable()
    {
        var available = !Session.Busy;
        _library.IsEnabled = _header.IsEnabled = _actions.IsEnabled = available;
        _overwrite.IsEnabled = available && Current.Chats.Count == 1;
        _profileOverwrite.IsEnabled = available && Current.Data.Count > 0;
        _diagnose.IsEnabled = available && Current.Chats.Count > 0;
        _scan.IsEnabled = _zip.IsEnabled = _folder.IsEnabled = _rollback.IsEnabled = available;
        _exportTab.IsEnabled = _importTab.IsEnabled = _body.IsEnabled = available;
        _write.IsEnabled = available && (Current.Chats.Count + Current.Data.Count > 0);
        _showPlan.IsVisible = _importing;
        _showPlan.IsEnabled = available && _import.Plan != null;
    }

    async Task PickAsync(bool folder)
    {
        if (Owner is not { } owner) return;
        var selected = folder ? await Dialogs.PickFolder(owner, Lang.T("ОТКРЫТЬ ПАПКУ"))
            : await Dialogs.PickFile(owner, Lang.T("ОТКРЫТЬ КОПИЮ"), "ZIP / AIBAK", "*.zip", "*.aibak");
        if (selected != null) await OpenBackupAsync(selected);
    }

    async Task LoadAsync(Selection selection, string? path)
    {
        var title = path == null ? "ОБНАРУЖИТЬ ДАННЫЕ AI" : "ПРОЧИТАТЬ КОПИЮ AI";
        var result = await RunAsync(title, path == null ? "inventory" : "inspect", path, Guid.NewGuid(), preview: true);
        if (result is not { } data) return;
        _report.Text = "";
        _search.Text = "";
        _app.SelectedIndex = _project.SelectedIndex = _history.SelectedIndex = 0;
        _since.SelectedDate = _until.SelectedDate = null;
        var preserve = selection.Loaded && selection.Path == path && selection.Fingerprint == S(data, "fingerprint");
        if (path != null) _overwrite.IsChecked = _profileOverwrite.IsChecked = false;
        selection.Fingerprint = S(data, "fingerprint");
        selection.Stamp = S(data, "stamp");
        selection.Checks.Clear();
        selection.Verified = "";
        if (path != null) Inspection(selection, data);
        selection.Path = path;
        selection.Plan = null;
        selection.Loaded = true;
        selection.Entries = data.GetProperty("chats").EnumerateArray().Select(e => new Entry(
            S(e, "key"), S(e, "app"), S(e, "title"), S(e, "cwd"),
            LocalDate(e),
            e.GetProperty("archived").GetBoolean(), e.GetProperty("complete").GetBoolean() && S(e, "restore") == "native",
            e.GetProperty("size").GetInt64())).ToArray();
        selection.Categories = data.GetProperty("categories").EnumerateArray().Select(e => new Category(
            S(e, "key"), S(e, "app"), S(e, "category"), e.GetProperty("size").GetInt64(), e.GetProperty("default").GetBoolean())).ToArray();
        selection.Sources = data.GetProperty("sources").EnumerateArray().Select(e => new Source(S(e, "app"),
            S(e, "state"), e.GetProperty("chats").GetInt32())).ToArray();
        selection.Warnings = data.GetProperty("warnings").GetInt32();
        if (!preserve)
        {
            selection.Chats.Clear();
            selection.NotesOnly = false;
            selection.Chats.UnionWith(selection.Entries.Where(e => path == null || e.Complete).Select(e => e.Key));
            selection.Data.Clear();
            if (path == null || selection.Entries.Length == 0)
                selection.Data.UnionWith(selection.Categories.Where(e => e.Default).Select(e => e.Key));
        }
        selection.Chats.IntersectWith(selection.Entries.Where(e => path == null || e.Complete).Select(e => e.Key));
        selection.Data.IntersectWith(selection.Categories.Select(e => e.Key));
        _page = 0;
        Rebuild();
    }

    string[] _excludedRoots = [];
    internal async Task BackupAgentAsync(AgentRemoval.Plan plan)
    {
        Mode(false);
        _excludedRoots = plan.Parts.Where(p => p.Kind == AgentRemoval.ActionKind.Recycle).Select(p => p.Path).ToArray();
        _export.Loaded = false;
        Rebuild();
        await LoadAsync(_export, null);
        if (!_export.Loaded) return;
        var agent = plan.Id.Split('-')[0];
        _export.Chats.IntersectWith(_export.Entries.Where(x => x.App == agent || x.App == agent+"_desktop").Select(x => x.Key));
        _export.Data.IntersectWith(_export.Categories.Where(x => x.App == agent).Select(x => x.Key));
        Rebuild();
    }

    async Task WriteAsync()
    {
        if (Owner is not { } owner) return;
        var import = _importing;
        var current = Current;
        var path = import ? current.Path : await DestinationAsync(owner);
        if (path == null) return;
        if (!import && _excludedRoots.Any(root => Path.GetFullPath(path).StartsWith(root+"\\", StringComparison.OrdinalIgnoreCase)))
        {
            await Dialogs.Info(owner, Lang.Code=="en" ? "Choose a folder outside the removal plan." : "Выбери папку вне области удаления.");
            return;
        }
        var mapping = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (import)
        {
            foreach (var line in (_mapping.Text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var pair = line.Split("=>", StringSplitOptions.TrimEntries);
                if (pair.Length == 2 && Path.IsPathFullyQualified(pair[0]) && Path.IsPathFullyQualified(pair[1]) && mapping.TryAdd(pair[0], pair[1])) continue;
                await Dialogs.Info(owner, Lang.T("Проверь замены путей. Каждая строка должна содержать два абсолютных пути через =>."));
                return;
            }
        }
        var job = Guid.NewGuid();
        var overwrite = import && _overwrite.IsChecked == true;
        if (overwrite && current.Chats.Count != 1)
        {
            await Dialogs.Info(owner, Lang.T("Для замены выбери один диалог. Для объединения отключи замену."));
            return;
        }
        var overwriteProfile = import && _profileOverwrite.IsChecked == true;
        var allowNewer = import && _allowNewerCli.IsChecked == true;
        var mergeMemory = import && _mergeMemory.IsChecked == true;
        var request = import ? "import" : "export";
        var plan = await RunAsync("ПРОВЕРИТЬ ПЛАН", request, path, job, true, current, mapping, overwrite,
            allowNewer: allowNewer, mergeMemory: mergeMemory);
        if (plan is not { } preview) return;
        if (import)
        {
            current.Plan = S(preview, "plan");
            ShowResults(preview);
            Enable();
        }
        var message = import ? Counts(preview) : Lang.F("Сессий {0} · файлов {1} · {2} до сжатия",
            preview.GetProperty("chats").GetInt32(), preview.GetProperty("files").GetInt32(), Size(preview.GetProperty("bytes").GetInt64()));
        if (!import)
            message += "\n" + Lang.T(Locked(path) ? "Защищённая копия. Утраченный пароль не восстановить." :
                "ZIP без шифрования. Диалоги и настройки могут содержать секреты.");
        else
            message += "\n" + ConversationSummary(preview);
        if (!import && current.Warnings > 0)
            message += "\n" + Lang.F("Предупреждений при чтении: {0}", current.Warnings);
        if (import)
        {
            var profileData = current.Categories.Where(c => current.Data.Contains(c.Key))
                .Select(c => AppName(c.App) + " · " + Lang.T(Categories.GetValueOrDefault(c.Name, c.Name)));
            message += "\n" + Lang.F("Диалогов {0} · категорий {1}", current.Chats.Count, current.Data.Count);
            if (current.Chats.Count == 1) message += "\n" + current.Entries.First(c => current.Chats.Contains(c.Key)).Title;
            if (current.Data.Count != 0) message += "\n" + string.Join(", ", profileData);
            if (overwrite) message += "\n" + Lang.T("Заменить один выбранный диалог");
            if (overwriteProfile) message += "\n" + Lang.T("Разрешить замену выбранных данных профиля");
        }
        var allowPaths = import && _allowPaths.IsChecked == true;
        if (import && preview.GetProperty("foreign").GetInt32() > 0)
        {
            message += "\n" + Lang.F("Сохранённых путей для проверки: {0}", preview.GetProperty("foreign").GetInt32());
            if (!allowPaths)
            {
                await Dialogs.Info(owner, message + "\n" + Lang.T("Открой план, затем укажи замены или разреши сохранённые пути."));
                return;
            }
        }
        if (import && !preview.GetProperty("counts").EnumerateObject().Any(x => x.Name is "ADD" or "REPLACE" or "MERGE"))
        {
            await Dialogs.Info(owner, message + "\n" + Lang.T("Для проверки клиента нажми «Проверить в клиенте»."));
            return;
        }
        var action = import ? "ИМПОРТ" : "ЭКСПОРТ";
        if (!await Dialogs.Confirm(owner, message + "\n\n" + path, action, overwrite || overwriteProfile)) return;
        var result = await RunAsync(action, request, path, job, false, current, mapping, overwrite, allowPaths,
            S(preview, "plan_token"), allowNewer, mergeMemory);
        if (result is not { } applied) { if (import) ShowPending(); return; }
        if (import)
        {
            _overwrite.IsChecked = _profileOverwrite.IsChecked = false;
            ShowResults(applied);
        }
        else
        {
            _password.Text = _confirm.Text = "";
            _copies.ItemsSource = null;
            foreach (var chat in applied.GetProperty("conversations").EnumerateArray())
                current.Checks[S(chat,"key")] = Status(S(chat, "check"));
            RenderSessions();
        }
        var report = import ? Counts(applied) + "\n" + ConversationSummary(applied) + "\n" + S(applied, "journal") :
            path + "\n" + Size(new FileInfo(path).Length) + "\n" +
            Lang.T("Целостность архива проверена. Облако и клиент не проверялись.") + "\n" +
            ConversationSummary(applied) + (applied.GetProperty("verified").GetBoolean() ? "" :
                "\n" + Lang.T("Есть диалоги без подтверждённого текста. Проверь их перед переустановкой."));
        await Dialogs.Info(owner, report.Trim());
    }

    readonly StackPanel _pending = Ui.VStack(3);
    void ShowPending()
    {
        _pending.Children.Clear();
        _pending.IsVisible = true;
        var imports = Path.Combine(AiTransferKit.State, "imports");
        if (!Directory.Exists(imports)) { _pending.IsVisible = false; return; }
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(imports, "ai_import_*"))
            {
                var journal = Path.Combine(dir, "journal.json");
                if (!File.Exists(journal)) continue;
                using var doc = JsonDocument.Parse(File.ReadAllText(journal));
                if (S(doc.RootElement, "status") is not ("prepared" or "applying" or "rollback_incomplete")) continue;
                _pending.Children.Add(Ui.Wrap(Ui.Label(Lang.T("НЕЗАВЕРШЁННЫЙ ИМПОРТ")),
                    Ui.Note(File.GetLastWriteTime(journal).ToString("g")),
                    Ui.Btn(Lang.T("ОТКАТИТЬ ИМПОРТ"), () => _ = RollbackAsync(journal), "small", journal)));
            }
        }
        catch (Exception ex) { Log.Warn(ex.Message); }
        _pending.IsVisible = _pending.Children.Count > 0;
    }

    async Task RollbackAsync(string? journal = null)
    {
        if (Owner is not { } owner) return;
        var path = journal ?? await Dialogs.PickFile(owner, Lang.T("ВЫБРАТЬ ЖУРНАЛ ИМПОРТА"), "JSON", "journal.json");
        if (path == null) return;
        var job = Guid.NewGuid();
        var plan = await RunAsync("ПРОВЕРИТЬ ПЛАН", "rollback", path, job, true);
        if (plan is not { } preview) return;
        var message = Counts(preview);
        if (preview.GetProperty("counts").TryGetProperty("CONFLICT", out _))
        {
            await Dialogs.Info(owner, message);
            return;
        }
        if (await Dialogs.Confirm(owner, message, "ОТКАТИТЬ ИМПОРТ", true))
        {
            await RunAsync("ОТКАТИТЬ ИМПОРТ", "rollback", path, job, false);
            ShowPending();
            InvalidatePlan();
        }
    }

    static string Counts(JsonElement summary) => string.Join("\n", summary.GetProperty("counts").EnumerateObject().Select(entry =>
        Lang.F("{0} — {1}", Lang.T(entry.Name switch
        {
            "ADD" => "Добавить", "REPLACE" => "Заменить", "MERGE" => "Объединить", "SAME" => "Уже совпадает", "CONFLICT" => "Конфликт",
            "RESTORE" => "Восстановить", "REMOVE" => "Убрать добавленные", _ => entry.Name,
        }), entry.Value.GetInt32())));

    static string S(JsonElement e, string key) => e.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
        ? value.GetString() ?? "" : "";

    async Task<JsonElement?> RunAsync(string title, string command, string? path, Guid job, bool preview,
        Selection? selection = null, Dictionary<string, string>? mapping = null,
        bool overwrite = false, bool allowPaths = false, string? token = null, bool allowNewer = false, bool mergeMemory = false, string? chat = null, string query = "", int offset = 0, AiTransferKit.Viewer? reader = null)
    {
        var chats = selection?.Chats.ToArray() ?? Array.Empty<string>();
        var categories = selection?.Data.ToArray() ?? Array.Empty<string>();
        var options = new AiTransferKit.Options(selection?.NotesOnly == true, _password.Text ?? "",
            selection?.Fingerprint, chat, query, offset, command == "import" && _profileOverwrite.IsChecked == true,
            selection?.Stamp, reader);
        JsonElement result = default;
        var ok = await Session.RunAsync(Lang.T(title), async (_, stop, cancel) =>
        {
            if (command != "inventory") stop(false);
            result = await AiTransferKit.RunAsync(Session.Settings, command, path, job, preview, chats, categories, mapping ?? new(),
                overwrite, allowPaths, allowNewer, mergeMemory, token, cancel, options);
        });
        if (!ok && command is ("view" or "import"))
        {
            _import.Loaded = false;
            _import.Path = _import.Fingerprint = _import.Stamp = _import.Plan = null;
            _import.Checks.Clear();
            _import.Verified = "";
            Rebuild();
        }
        return ok ? result : null;
    }
}
