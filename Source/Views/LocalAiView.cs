using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

public sealed class LocalAiView : ScrollViewer
{
    readonly List<Button> _commands = new();
    readonly ContextPicker _strataContext = new(), _basaltContext = new();
    readonly ComboBox _model = new() { ItemsSource = LocalAiKit.Models, SelectedIndex = 0, MinWidth = 240 };
    readonly ComboBox _basaltModel = new() { ItemsSource = BasaltKit.Models, SelectedIndex = 0, MinWidth = 240 };
    readonly TextBox _endpoint = new() { Text = "http://127.0.0.1:8080/v1", MinWidth = 240 };
    readonly TextBox _modelId = new() { PlaceholderText = "ID модели", MinWidth = 240 };
    readonly CheckBox _envKey = new() { Content = "Использовать STRATA_API_KEY из окружения OpenCode" };
    readonly TextBox _port = new() { Text = "8080", Width = 90, MaxLength = 5, AcceptsReturn = false };
    readonly TextBlock _info = Ui.Note(""), _terminal = Ui.Note(""), _agent = Ui.Note(""), _suggestionText = Ui.Note("");
    readonly TextBlock _basalt = Ui.Note("");
    Button? _useSuggestion;
    LocalAiStorage.Volume? _suggestion;
    bool _searchStarted, _searching;
    readonly string _page;
    readonly StackPanel _apiModels = Ui.VStack(2);
    Window? Owner => TopLevel.GetTopLevel(this) as Window;
    readonly TextBox _folder = Ui.Field();
    string _lastFolder = "";
    string ModelFolder => Session.Settings.ModelPath(Environment.MachineName);

    readonly Action? _openServers;
    public LocalAiView(string page, Action? openServers=null)
    {
        _openServers=openServers;
        _page = page;
        Content = page switch { "models" => Models(), "connection" => Connection(), "light" => Light(), _ => Engines() };
        if (Content is Control content) content.Margin = new Thickness(18, 14);
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        foreach (var box in new[] { _endpoint, _modelId, _port }) box.Classes.Add("field");
        foreach (var note in new[] { _info, _terminal, _agent, _suggestionText, _basalt }) note.TextWrapping = TextWrapping.Wrap;
        _desktopNote.TextWrapping=TextWrapping.Wrap;
        if(page=="engines") ComponentUpdates.Changed+=()=>Session.UI(Refresh);
        Session.BusyChanged += Refresh;
        Lang.Changed += Refresh;
        AttachedToVisualTree += (_, _) => Refresh();
    }

    readonly Button _openDesktop=Ui.Btn("ОТКРЫТЬ",()=>{
        if(StrataDesktop.Folder is {} dir) Exec.Open(Path.Combine(dir,StrataDesktop.Executable));
    },"small",icon:"play");
    readonly TextBlock _desktopNote=Ui.Note("");

    StackPanel Engines() => Ui.VStack(10, Ui.Text("ДВИЖКИ LOCAL AI", "big"),
        Ui.Card("STRATA DESKTOP + CLI", Ui.VStack(6,_desktopNote,Ui.Wrap(
            VersionIndicator.ActionButton("strata-desktop","УСТАНОВИТЬ", () => Run("STRATA DESKTOP",StrataDesktop.Install)),_openDesktop,
            Btn("СКАЧАТЬ УСТАНОВЩИК", () => Run("СКАЧАТЬ УСТАНОВЩИК", async (progress, _, ct) =>
                Log.Ok(await IdeKit.DownloadAsync(LocalAiKit.Desktop, false, progress, ct)))),
            Link("РЕЛИЗЫ", LocalAiKit.Desktop.Site), RemoveApp.Button("strata-desktop","Strata Desktop"))), right: VersionIndicator.Indicator("strata-desktop"), icon: ProductMarks.Icon("strata")),
        Ui.Card("STRATA TERMINAL", Ui.VStack(6, _terminal, Ui.Wrap(
            VersionIndicator.ActionButton("strata","РАЗВЕРНУТЬ", () => Run("РАЗВЕРНУТЬ STRATA TERMINAL", (progress, _, ct) => LocalAiKit.InstallTerminalAsync(progress, ct))),
            Link("ДОКУМЕНТАЦИЯ", LocalAiKit.StrataDocs))), right: VersionIndicator.Indicator("strata"), icon: ProductMarks.Icon("strata")),
        Ui.Card("BASALT", Ui.VStack(6, _basalt, Ui.Wrap(
            Btn("ПРОВЕРИТЬ GPU", () => Run("ПРОВЕРИТЬ GPU", async (_, _, ct) => Log.Ok((await BasaltKit.GpuAsync(ct)).Split('|', 2)[1]))),
            Btn("СКАЧАТЬ ZIP", () => Run("СКАЧАТЬ BASALT", async (progress, _, ct) => Log.Ok(await BasaltKit.DownloadAsync(progress, ct)))),
            VersionIndicator.ActionButton("basalt","РАЗВЕРНУТЬ BASALT", () => Run("РАЗВЕРНУТЬ BASALT", (progress, stop, ct) =>
                BasaltKit.InstallAsync(Session.Settings, progress, stop, ct))), Link("ДОКУМЕНТАЦИЯ", BasaltKit.Docs))),
            right: VersionIndicator.Indicator("basalt"), icon: ProductMarks.Icon("basalt")));

    StackPanel Light() => Ui.VStack(10, Ui.Text("ЛЁГКИЕ ДВИЖКИ", "big"),
        Ui.Card("LEMONADE", Ui.VStack(6, Ui.Note("Официальный установщик. Модель и совместимый бэкенд выбираются в Lemonade."), Ui.Wrap(
            VersionIndicator.ActionButton("lemonade","УСТАНОВИТЬ LEMONADE", () => Run("УСТАНОВИТЬ LEMONADE", (progress, stop, ct) =>
                IdeKit.InstallAsync(LightAiKit.Lemonade, false, progress, stop, ct))),
            Link("ДОКУМЕНТАЦИЯ", LightAiKit.Lemonade.Site), RemoveApp.Button("lemonade","Lemonade"))), right: VersionIndicator.Indicator("lemonade"), icon: ProductMarks.Icon("lemonade")),
        Ui.Card("OPENVINO GENAI", Ui.VStack(6, Ui.Note("Локальная среда Python. Стартовая модель для CPU — Qwen3 0.6B INT4."), Ui.Wrap(
            VersionIndicator.ActionButton("openvino","РАЗВЕРНУТЬ OPENVINO", () => Run("РАЗВЕРНУТЬ OPENVINO", (_, _, ct) =>
                LightAiKit.InstallOpenVinoAsync(Session.Settings, ct))),
            Link("МОДЕЛЬ", LightAiKit.OpenVinoModel), Link("ДОКУМЕНТАЦИЯ", LightAiKit.OpenVinoDocs))),
            right: VersionIndicator.Indicator("openvino"), icon: ProductMarks.Icon("openvino")),
        Ui.Card("LLAMA.CPP", Ui.VStack(6, Ui.Note("Portable · CUDA 13 / WinGet · Qwen3 1.7B GGUF Q4_K_M"), Ui.Wrap(
            VersionIndicator.ActionButton("llama","УСТАНОВИТЬ LLAMA.CPP", () => Run("УСТАНОВИТЬ LLAMA.CPP", LlamaUpdate.Update)),
            Link("МОДЕЛЬ", LightAiKit.LlamaModel), Link("РЕЛИЗЫ", LocalAiKit.LlamaReleases), RemoveApp.Button("llama","llama.cpp"))),
            right: VersionIndicator.Indicator("llama"), icon: ProductMarks.Icon("llama")));

    Control Catalog()
    {
        GlimmerLabels.Models(_basaltModel);
        var known = ModelLibrary.Known();
        var repo = Ui.Field();
        repo.PlaceholderText = "owner/repository";
        var files = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        var detail = Ui.Note("");
        detail.TextWrapping = TextWrapping.Wrap;
        var fromHub = false;
        var binding = "";
        string Input() => _folder.Text?.Trim() ?? "";
        void Show()
        {
            if (files.SelectedItem is not ModelLibrary.Entry item) { detail.Text = ""; return; }
            var pinned = known.FirstOrDefault(x => x.Repository == item.Repository && x.Remote == item.Remote);
            var label = pinned == null ? Lang.T("Вне каталога · совместимость не проверена") :
                item.Asset.Sha256 == pinned.Asset.Sha256 ? Lang.T("Файл из каталога") :
                Lang.T("Файл изменился · отдельная копия");
            detail.Text = $"{label} · {item.Repository} @ {item.Revision[..10]}";
            ToolTip.SetTip(detail,null);
            if(pinned?.Asset.Sha256==item.Asset.Sha256 && GlimmerGuide.FromFile(item.Asset.File) is {} glimmer)
            {
                var hint=GlimmerGuide.For(glimmer);
                ToolTip.SetTip(detail,GlimmerGuide.Tip(glimmer));
                detail.Text=hint.Label+" · "+GlimmerGuide.Metric(glimmer,Lang.Code=="en")+"\n"+hint.Detail+"\n"+detail.Text;
            }
            if (string.IsNullOrEmpty(Input())) return;
            try
            {
                var path = ModelLibrary.Destination(Input(), item, fromHub);
                detail.Text += "\n" + path + (File.Exists(path) ? " · " + Lang.T("На диске · проверь SHA-256") :
                    $" · {(item.Asset.Bytes - WorkspaceDownload.Existing(path, item.Asset)) / 1e9:N2} GB ↓");
            }
            catch (Exception ex) { detail.Text += "\n" + ex.Message; }
        }
        void Populate(ModelLibrary.Entry[] items, string source = "")
        {
            binding = source;
            fromHub = source.Length != 0;
            files.ItemsSource = items;
            files.SelectedIndex = items.Length == 0 ? -1 : 0;
            Show();
            if (items.Length == 0) detail.Text = Lang.T("Нет файлов GGUF или Basalt с SHA-256.");
        }
        async Task Query()
        {
            var input = repo.Text?.Trim() ?? "";
            var selected = files.SelectedItem as ModelLibrary.Entry;
            if (input.Length == 0 && selected != null) repo.Text = input = selected.Repository;
            ModelLibrary.Entry[] options = [];
            if (await Run("ПРОВЕРИТЬ ИСТОЧНИК", async (_, _, ct) =>
                options = await ModelLibrary.Query(input, ct)) && input == repo.Text?.Trim())
            {
                Populate(options, input);
                if (options.FirstOrDefault(x => x.Remote == selected?.Remote) is { } same) files.SelectedItem = same;
            }
        }
        async Task Fetch()
        {
            if (Owner is not { } owner || files.SelectedItem is not ModelLibrary.Entry item) return;
            var input = Input();
            if (input.Length == 0) { _folder.Focus(); return; }
            var hub = fromHub;
            bool existing = false;
            string path = "";
            long remaining = 0;
            if (!await Run("SHA-256", async (_, _, ct) =>
            {
                path = ModelLibrary.Destination(input, item, hub);
                existing = File.Exists(path);
                remaining = await ModelLibrary.Remaining(path, item.Asset, ct);
            })) return;
            if (existing && remaining == 0 && File.Exists(path)) { await Dialogs.Info(owner, "SHA-256 ✓\n" + path); return; }
            if (input != Input() || item != files.SelectedItem as ModelLibrary.Entry || hub != fromHub) return;
            if (!await Dialogs.Confirm(owner, $"{item.Repository} @ {item.Revision[..10]}\n{path}\n" +
                $"{remaining / 1e9:N2} GB ↓\nSHA-256 {item.Asset.Sha256}", "СКАЧАТЬ") ||
                input != Input() || item != files.SelectedItem as ModelLibrary.Entry || hub != fromHub) return;
            await Run("СКАЧАТЬ ВЕСА", async (progress, _, ct) =>
            {
                if (ModelLibrary.Destination(input, item, hub) != path || File.Exists(path)) throw new IOException(path);
                var disk = LocalAiStorage.DataDrive(path);
                if (disk.AvailableFreeSpace - 1024L * 1024 * 1024 < remaining) throw new IOException("Insufficient storage");
                await WorkspaceDownload.Fetch(Net.Client, item.Url, path, item.Asset,
                    n => progress("download", n, item.Asset.Bytes), ct);
                ComponentCare.RecordModel(path,item);
            });
            Show();
        }
        files.SelectionChanged += (_, _) => Show();
        _folder.TextChanged += (_, _) => { if (files.IsEffectivelyVisible) Show(); };
        repo.TextChanged += (_, _) =>
        {
            if (repo.Text?.Trim() != binding && (fromHub || !string.IsNullOrWhiteSpace(repo.Text)))
            {
                Populate([]);
                detail.Text = Lang.T("ПРОВЕРИТЬ ИСТОЧНИК");
            }
        };
        Lang.Changed+=Show;
        files.AttachedToVisualTree += (_, _) => Show();
        Populate(known);
        var initial = known.Single(x => x.Asset == WorkspacePlan.InklingIq3.Asset);
        files.SelectedItem = initial;
        bool first=true;
        files.AttachedToVisualTree += async (_,_) =>
        {
            if (!first) return;
            first=false;
            var pick=await Glimmer.Detect();
            if (pick==null || fromHub || !Equals(files.SelectedItem,initial)) return;
            files.SelectedItem=known.Single(x=>x.Asset==pick.Artifact.Asset);
            if(pick.Engine=="Basalt" && _basaltModel.SelectedIndex==0)
                _basaltModel.SelectedItem=BasaltKit.Models.Single(x=>x.File==Path.GetFileName(pick.Artifact.Asset.File));
        };
        if (DevShots.Dir != null && Environment.GetEnvironmentVariable("AUDION_WORKSPACE_DEMO") == "1")
            _folder.Text = Environment.GetEnvironmentVariable("AUDION_SHOT_MODELS") ?? "";
        var check = Btn("ПРОВЕРИТЬ ИСТОЧНИК", Query);
        var sourceRow = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 };
        Grid.SetColumn(check, 1);
        sourceRow.Children.Add(repo); sourceRow.Children.Add(check);
        var card = Ui.Card("КАТАЛОГ", Ui.VStack(6, files, detail,
            Ui.Wrap(Btn("СКАЧАТЬ / ПРОВЕРИТЬ", Fetch, ""),
                Btn("СЕРВЕРЫ", () => { _openServers?.Invoke(); return Task.CompletedTask; }),
                Btn("СБРОСИТЬ", () => { repo.Text = ""; Populate(known); return Task.CompletedTask; })),
            Ui.Note("Hugging Face · оставь поле пустым для проверки источника выбранного файла или вставь адрес репозитория."),
            sourceRow,
            Ui.Note("По одному файлу. Для составной модели скачай все части. Подключение новой версии вручную.")));
        card.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && card.IsVisible) Show(); };
        return card;
    }

    StackPanel Models()
    {
        _useSuggestion = Btn("ИСПОЛЬЗОВАТЬ ПРЕДЛОЖЕННУЮ", UseSuggestionAsync);
        _useSuggestion.IsVisible = false;
        var port = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center,
            Children = { Ui.Label("Порт"), _port },
        };
        var launchFields = new WrapPanel
        {
            Orientation = Orientation.Horizontal, ItemSpacing = 16, LineSpacing = 8,
            Children = { _model, Ui.HStack(8, Ui.Label("Контекст"), _strataContext), port },
        };
        var strata = Ui.Card("STRATA", Ui.VStack(8, launchFields,
            Ui.Note("Один слот · loopback. План Strata покажет размер загрузки и предупреждения по ресурсам."),
            Ui.Wrap(Btn("ПРОВЕРИТЬ ПЛАН", () => ModelAsync(false)), Btn("ЗАПУСТИТЬ", () => ModelAsync(true), "run"),
                Btn("ОСТАНОВИТЬ", StopAsync), Btn("КАРТОЧКА МОДЕЛИ", () =>
                {
                    if (_model.SelectedItem is LocalAiKit.Model model) Exec.Open(model.Page);
                    return Task.CompletedTask;
                }))), icon: ProductMarks.Icon("strata"));
        var basalt = Ui.Card("BASALT", Ui.VStack(8, Ui.Wrap(_basaltModel, Ui.HStack(8, Ui.Label("Контекст"), _basaltContext)),
            Ui.Note("Один слот · 127.0.0.1:8081 · сервер работает, пока открыт Dev Manager."),
            Ui.Wrap(Btn("СКАЧАТЬ ВЕСА", DownloadBasaltAsync), Btn("ЗАПУСТИТЬ", StartBasaltAsync, "run"),
                Btn("ОСТАНОВИТЬ", StopBasaltAsync), Btn("КАРТОЧКА МОДЕЛИ", () =>
                {
                    if (_basaltModel.SelectedItem is BasaltKit.Model model) Exec.Open(model.Site);
                    return Task.CompletedTask;
                }))), icon: ProductMarks.Icon("basalt"));
        var strataTab = Ui.Chip("Strata", pick: true);
        var basaltTab = Ui.Chip("Basalt", pick: true);
        var catalogTab = Ui.Chip("КАТАЛОГ", pick: true);
        var library = Catalog();
        void Select(bool useBasalt, bool catalog = false)
        {
            library.IsVisible = catalog;
            catalogTab.IsChecked = catalog;
            strata.IsVisible = !useBasalt && !catalog;
            strataTab.IsChecked = strata.IsVisible;
            basalt.IsVisible = useBasalt;
            basaltTab.IsChecked = useBasalt;
        }
        strataTab.Click += (_, _) => Select(false);
        basaltTab.Click += (_, _) => Select(true);
        catalogTab.Click += (_, _) => Select(false, true);
        Select(false,true);
        return Ui.VStack(10, Ui.Text("МОДЕЛИ LOCAL AI", "big"),
        Ui.Card("ПАПКА МОДЕЛЕЙ", Ui.VStack(5, _folder, _info, _suggestionText, Ui.Wrap(
            Btn("ЗАПОМНИТЬ НА ЭТОМ ПК", () => { SaveModelFolder(_folder.Text ?? ""); return Task.CompletedTask; }),
            _useSuggestion, Btn("ВЫБРАТЬ ПАПКУ", PickModelsAsync), Btn("НАЙТИ ДИСК", SuggestAsync), Btn("ОТКРЫТЬ", () =>
            {
                if (Directory.Exists(ModelFolder)) Exec.Open(ModelFolder);
                return Task.CompletedTask;
            })))),
        Ui.Wrap(strataTab, basaltTab, catalogTab), strata, basalt, library);
    }

    StackPanel Connection() => Ui.VStack(10, Ui.Text("ПОДКЛЮЧЕНИЕ LOCAL AI", "big"),
        Ui.Card("OPENAI-СОВМЕСТИМЫЙ API", Ui.VStack(6, _endpoint,
            Ui.Wrap(Btn("ПРОВЕРИТЬ API", CheckAsync, "run"),
                Ui.Btn("Strata", () => _endpoint.Text = "http://127.0.0.1:8080/v1", "small"),
                Ui.Btn("Basalt", () => _endpoint.Text = BasaltKit.Api.AbsoluteUri, "small")), _apiModels)),
        Ui.Card("OPENCODE", Ui.VStack(7, _agent, Ui.Wrap(
            Btn("РАЗВЕРНУТЬ OPENCODE", () => Run("РАЗВЕРНУТЬ OPENCODE", LocalAiKit.InstallOpenCodeAsync)),
            Link("ДОКУМЕНТАЦИЯ", LocalAiKit.OpenCodeDocs)), _modelId, _envKey,
            Ui.Note("Сохрани отдельный opencode.json для проекта. Параметры существующего файла можно сверить перед переносом."),
            Ui.Wrap(Btn("СОХРАНИТЬ OPENCODE.JSON", SaveOpenCodeAsync, "run")))));

    Button Btn(string name, Func<Task> command, string style = "small")
    {
        var button = Ui.Btn(name, () => _ = command(), style);
        _commands.Add(button);
        return button;
    }

    static Button Link(string name, string address) => Ui.Btn(name, () => Exec.Open(address), "small");

    public void Refresh()
    {
        if (!IsEffectivelyVisible) return;
        AutomationProperties.SetName(_port, Lang.T("Порт"));
        foreach (var button in _commands) button.IsEnabled = !Session.Busy;
        _openDesktop.IsVisible=StrataDesktop.Folder!=null;
        _openDesktop.IsEnabled=!Session.Busy;
        _desktopNote.Text=_openDesktop.IsVisible && StrataDesktop.Bundled==null ?
            Lang.T("Встроенный CLI не найден. Можно развернуть Strata Terminal отдельно.") :
            Lang.T("Для начала достаточно Desktop. В нём есть чат, каталог моделей и встроенный CLI.");
        var terminal=LocalAiKit.StrataTerminal;
        _terminal.Text=terminal==null ? Lang.T("Отдельная установка для работы без Desktop.") :
            (terminal==StrataDesktop.Bundled ? Lang.T("Встроен в Desktop. Обновляется вместе с ним.")+" " : "")+terminal;
        _basalt.Text = Lang.T(BasaltKit.Ready ? "Basalt и зависимости развёрнуты." : "Windows x64 · NVIDIA Blackwell · CUDA 13 и окружение Python в папке Basalt.");
        _agent.Text = LocalAiKit.OpenCodeExe ?? Lang.T("OpenCode ещё не развёрнут.");
        _info.Text = Lang.T("Выбери папку на диске данных для весов и вспомогательных файлов.");
        _info.IsVisible = Directory.Exists(ModelFolder);
        if (string.IsNullOrEmpty(_folder.Text) || _folder.Text == _lastFolder) _folder.Text = ModelFolder;
        _lastFolder = ModelFolder;
        if (Directory.Exists(ModelFolder))
        {
            try
            {
                var disk = LocalAiStorage.DataDrive(ModelFolder);
                _info.Text = Lang.F("{0} · свободно {1:N1} ГБ", ModelFolder, disk.AvailableFreeSpace / 1e9);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
            {
                _info.Text = ex.Message;
            }
        }
        if (_page == "models" && !_searchStarted) _ = SuggestAsync();
    }

    async Task SuggestAsync()
    {
        if (_searching) return;
        _searchStarted = _searching = true;
        _suggestionText.Text = Lang.T("Ищу свободный раздел NVMe или SSD…");
        try
        {
            _suggestion = await LocalAiStorage.SuggestAsync(CancellationToken.None);
            _suggestionText.Text = _suggestion is { } disk
                ? Lang.F("Предложение {0} · {1} {2:N0} ГБ · свободно {3:N1} ГБ", disk.Folder, disk.Kind, disk.Size / 1e9, disk.Free / 1e9)
                : Lang.T("Windows не нашла подходящий раздел NVMe или SSD. Папку можно выбрать вручную.");
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            _suggestion = null;
            _suggestionText.Text = Lang.T("Windows не вернула список дисков для моделей.");
        }
        finally
        {
            _searching = false;
            if (_useSuggestion != null) _useSuggestion.IsVisible = _suggestion != null;
        }
    }

    async Task PickModelsAsync()
    {
        if (Owner is not { } owner) return;
        if (await Dialogs.PickFolder(owner, Lang.T("ПАПКА МОДЕЛЕЙ")) is not { } path) return;
        SaveModelFolder(path);
    }

    Task UseSuggestionAsync()
    {
        if (_suggestion is { } disk) SaveModelFolder(disk.Folder);
        return Task.CompletedTask;
    }

    void SaveModelFolder(string path)
    {
        Session.Quick(Lang.T("ПАПКА МОДЕЛЕЙ"), () =>
        {
            _folder.Text = LocalAiStorage.Remember(Session.Settings, path);
        });
        Refresh();
    }

    bool PendingFolder => !string.Equals(_folder.Text?.Trim() ?? "", ModelFolder, StringComparison.OrdinalIgnoreCase);

    async Task ModelAsync(bool launch)
    {
        if (Owner is not { } owner || _model.SelectedItem is not LocalAiKit.Model model) return;
        if (PendingFolder)
        {
            await Dialogs.Info(owner, Lang.T("ЗАПОМНИТЬ НА ЭТОМ ПК"));
            return;
        }
        var folder = ModelFolder;
        if (!Directory.Exists(folder))
        {
            await Dialogs.Info(owner, Lang.T("Выбери доступную папку моделей."));
            return;
        }
        if (!int.TryParse(_port.Text, out var port) || port is < 1 or > 65535)
        {
            await Dialogs.Info(owner, Lang.T("Нужен порт от 1 до 65535."));
            return;
        }
        DriveInfo drive;
        try { drive = LocalAiStorage.DataDrive(Path.Combine(folder, "models")); }
        catch (IOException ex) { await Dialogs.Info(owner, ex.Message); return; }
        var tokens = _strataContext.Tokens;
        var args = LocalAiKit.ModelArgs(model, folder, port, tokens);
        var custom = model.Id == "ista-iq3";
        if (custom)
        {
            var entry = ModelLibrary.Pinned(WorkspacePlan.InklingIq3);
            var file = ModelLibrary.Destination(folder, entry, false);
            if (!File.Exists(file))
            {
                var left = entry.Asset.Bytes - WorkspaceDownload.Existing(file, entry.Asset);
                var info = $"{entry.Remote} · {left / 1e9:N2} GB ↓\n{file}\n{Lang.T("Контекст")} · {tokens:N0}";
                if (!launch) { await Dialogs.Info(owner, info + "\n" + Lang.T("Сначала скачай IQ3_S в каталоге.")); return; }
                if (!await Dialogs.Confirm(owner, info, "СКАЧАТЬ")) return;
                if (!await Run("СКАЧАТЬ ВЕСА", async (progress, _, ct) =>
                {
                    if (drive.AvailableFreeSpace < left + 1024L * 1024 * 1024) throw new IOException("Insufficient storage");
                    await WorkspaceDownload.Fetch(Net.Client, entry.Url, file, entry.Asset,
                        n => progress("download", n, entry.Asset.Bytes), ct);
                    ComponentCare.RecordModel(file,entry);
                })) return;
            }
        }
        JsonElement plan = default;
        if (!await Run("ПРОВЕРИТЬ ПЛАН", async (_, _, ct) =>
        {
            if (custom)
            {
                var entry = ModelLibrary.Pinned(WorkspacePlan.InklingIq3);
                var file = ModelLibrary.Destination(folder, entry, false);
                if (!File.Exists(file) || await ModelLibrary.Remaining(file, entry.Asset, ct) != 0)
                    throw new IOException(Lang.T("Сначала скачай IQ3_S в каталоге."));
            }
            var response = await LocalAiKit.StrataAsync(args.Append("--plan").ToArray(), ct, 60000);
            plan = response.GetProperty("plan");
            if (custom && (!plan.GetProperty("download").GetProperty("own_files").GetBoolean() ||
                plan.GetProperty("download").GetProperty("gb").GetDouble() > 0))
                throw new InvalidOperationException("Strata: unexpected model download");
        })) return;
        var download = plan.GetProperty("download");
        var gb = download.GetProperty("gb").GetDouble();
        var address = $"http://127.0.0.1:{port}/v1";
        var note = Lang.F("{0}\nПапка {1}\nЗагрузка весов и дополнений {2:N1} ГБ\nAPI {3}", model.Name + $" · {tokens:N0}", folder, gb, address);
        if (download.TryGetProperty("engine_missing", out var missing) && missing.ValueKind == JsonValueKind.True)
            note += "\n" + Lang.T("Strata также скачает подходящий движок, если он доступен для этой видеокарты.");
        if (plan.TryGetProperty("warnings", out var warnings) && warnings.ValueKind == JsonValueKind.Array)
            foreach (var warning in warnings.EnumerateArray()) if (warning.ValueKind == JsonValueKind.String) note += "\n" + warning.GetString();
        if (plan.GetProperty("model").TryGetProperty("folder", out var existing) && existing.ValueKind == JsonValueKind.String)
        {
            try { _ = LocalAiStorage.DataDrive(existing.GetString()!); }
            catch (IOException ex) { await Dialogs.Info(owner, note + "\n\n" + ex.Message); return; }
        }
        // Strata may need temporary space to verify and prepare freshly downloaded weights.
        var required = gb > 0 ? gb * 1.10 : 0;
        if (drive.AvailableFreeSpace < required * 1e9)
        {
            await Dialogs.Info(owner, note + "\n\n" + Lang.F("Нужно около {0:N1} ГБ с запасом на подготовку. Свободно {1:N1} ГБ.",
                required, drive.AvailableFreeSpace / 1e9));
            return;
        }
        if (!launch)
        {
            await Dialogs.Info(owner, note);
            return;
        }
        if (await Dialogs.Confirm(owner, note, "ЗАПУСТИТЬ"))
            await Run("ЗАПУСТИТЬ МОДЕЛЬ STRATA", async (_, _, ct) =>
            {
                var target = LocalAiStorage.DataDrive(Path.Combine(folder, "models"));
                if (target.AvailableFreeSpace < required * 1e9)
                    throw new IOException(Lang.F("На разделе {0} нужно {1:N1} ГБ. Свободно {2:N1} ГБ.", target.Name, required, target.AvailableFreeSpace / 1e9));
                await LocalAiKit.StrataAsync(args.Concat(new[] { "--yes", "--no-tui" }).ToArray(), ct);
                var names = await LocalAiKit.ModelsAsync(new Uri(address), ct);
                if (names.Length == 0) throw new InvalidOperationException(Lang.T("API ответил, список моделей пуст."));
                Log.Ok(Lang.F("API доступен, моделей {0}.", names.Length));
            });
    }

    async Task StopAsync()
    {
        if (Owner is not { } owner || _model.SelectedItem is not LocalAiKit.Model model) return;
        if (await Dialogs.Confirm(owner, Lang.T("Остановить выбранный профиль Strata? Текущие ответы прервутся."), "ОСТАНОВИТЬ", true))
            await Run("ОСТАНОВИТЬ МОДЕЛЬ STRATA", async (_, stop, ct) =>
            {
                stop(false);
                await LocalAiKit.StrataAsync(new[] { "launch", "--stop", "--preset", "Audion-" + model.Id, "--output", "json" }, ct, 30000);
            });
    }

    async Task DownloadBasaltAsync()
    {
        if (Owner is not { } owner || _basaltModel.SelectedItem is not BasaltKit.Model model) return;
        if (PendingFolder) { await Dialogs.Info(owner, Lang.T("ЗАПОМНИТЬ НА ЭТОМ ПК")); return; }
        var folder = ModelFolder;
        if (!Directory.Exists(folder)) { await Dialogs.Info(owner, Lang.T("Выбери доступную папку моделей.")); return; }
        BasaltKit.Weights? weights = null;
        if (!await Run("ПРОВЕРИТЬ ПЛАН", async (_, _, ct) => weights = await BasaltKit.MetadataAsync(model, ct)) || weights == null) return;
        var metadata = weights;
        var question = Lang.F("{0}\nПапка {1}\nЗагрузка {2:N1} ГБ", model.Name, Path.Combine(folder, "Basalt"), metadata.Size / 1e9);
        if (await Dialogs.Confirm(owner, question, "СКАЧАТЬ ВЕСА"))
            await Run("СКАЧАТЬ ВЕСА", (progress, _, ct) => BasaltKit.DownloadModelAsync(model, metadata, folder, progress, ct));
    }

    Task StartBasaltAsync()
    {
        if (_basaltModel.SelectedItem is not BasaltKit.Model model) return Task.CompletedTask;
        if (PendingFolder && Owner is { } owner) return Dialogs.Info(owner, Lang.T("ЗАПОМНИТЬ НА ЭТОМ ПК"));
        var folder = ModelFolder;
        model = model with { Context = _basaltContext.Tokens };
        return Run("ЗАПУСТИТЬ BASALT", (_, _, ct) => BasaltKit.StartAsync(model, folder, ct));
    }

    async Task StopBasaltAsync()
    {
        if (Owner is { } owner && BasaltKit.Running &&
            await Dialogs.Confirm(owner, Lang.T("Остановить Basalt? Текущие ответы прервутся."), "ОСТАНОВИТЬ", true))
            Session.Quick(Lang.T("ОСТАНОВИТЬ BASALT"), BasaltKit.Stop);
    }

    async Task CheckAsync()
    {
        var input = _endpoint.Text ?? "";
        string[] models = Array.Empty<string>();
        if (!await Run("ПРОВЕРИТЬ API", async (_, _, ct) => models = await LocalAiKit.ModelsAsync(LocalAiKit.Endpoint(input), ct))) return;
        _apiModels.Children.Clear();
        _apiModels.Children.Add(Ui.Note(Lang.F("API доступен, моделей {0}.", models.Length)));
        foreach (var model in models.Take(12))
        {
            var label = Ui.Btn(model, () => _modelId.Text = model, "small");
            _apiModels.Children.Add(label);
        }
        if (models.Length == 1) _modelId.Text = models[0];
    }

    async Task SaveOpenCodeAsync()
    {
        if (Owner is not { } owner) return;
        var model = (_modelId.Text ?? "").Trim();
        if (model.Length is 0 or > 256 || model.Any(char.IsControl))
        {
            await Dialogs.Info(owner, Lang.T("Укажи ID модели из списка API."));
            return;
        }
        Uri endpoint;
        try { endpoint = LocalAiKit.Endpoint(_endpoint.Text ?? ""); }
        catch (InvalidOperationException ex) { await Dialogs.Info(owner, ex.Message); return; }
        if (await Dialogs.SaveFile(owner, Lang.T("СОХРАНИТЬ OPENCODE.JSON"), "opencode.json", "json", "JSON") is not { } path) return;
        var json = LocalAiKit.OpenCodeConfig(endpoint, model, _envKey.IsChecked == true);
        await Run("СОХРАНИТЬ OPENCODE.JSON", async (_, _, ct) =>
        {
            await using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await target.WriteAsync(Encoding.UTF8.GetBytes(json), ct);
            Log.Ok(path);
        });
    }

    Task<bool> Run(string title, Func<Progress, Action<bool>, CancellationToken, Task> work) => Session.RunAsync(Lang.T(title), work);
}
