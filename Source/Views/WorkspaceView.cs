using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.VisualTree;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;
using static AudionSystemManager.Kits.WorkspacePlan;

namespace AudionSystemManager.Views;

internal sealed class WorkspaceView : ScrollViewer
{
    sealed record Option(string Id, string Label)
    {
        public override string ToString() => Label;
    }
    static ComboBox Select() => new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    static string Key(ComboBox box) => (box.SelectedItem as Option)?.Id ?? "";
    static void Set(ComboBox box, IEnumerable<Option> options, string? selected = null)
    {
        var items = options.ToArray();
        if (selected == null && box.Items.OfType<Option>().SequenceEqual(items) &&
            (box.SelectedIndex >= 0 || items.Length == 0)) return;
        var id = selected ?? Key(box);
        box.ItemsSource = items;
        box.SelectedItem = items.FirstOrDefault(x => x.Id == id) ?? items.FirstOrDefault();
    }
    static string T(string ru, string en) => Lang.Code == "en" ? en : ru;
    static TextBlock Line(string text, bool note = false) => new() { Text = text,
        TextWrapping = TextWrapping.Wrap, Classes = { note ? "note" : "body" } };
    static WrapPanel Buttons(params Control[] children)
    {
        foreach (var c in children) c.Margin = new Thickness(0, 0, 7, 5);
        return Ui.Wrap(children);
    }
    readonly ComboBox device = Select(), ide = Select(), leader = Select(), family = Select(), harness = Select(), preset = Select();
    readonly TextBox folder = Ui.Field(), modelId = Ui.Field();
    string lastPreset = "", lastDevice = "";
    Device[] inventory = [];
    readonly NumericUpDown port = new() { Value = 8080, Minimum = 1024, Maximum = 65535, FormatString = "0", Width = 132 };
    readonly ContextPicker context = new();
    readonly StackPanel result = Ui.VStack(6);
    readonly Dictionary<string, CheckBox> cloud = new();
    readonly Action<string> open;
    readonly Border assistant, storage, codexLocal, ideLocal;
    readonly ComboBox terminalProfile = Select();
    readonly TextBlock terminalHint = Line("", true);
    readonly Button connections;
    readonly TextBlock localState = Line("", true);
    string lastDefault = "";
    bool loadedFolder;
    void SyncFolder()
    {
        var path = Session.Settings.ModelPath(Environment.MachineName);
        if (!loadedFolder && (string.IsNullOrEmpty(folder.Text) || folder.Text == lastDefault))
            folder.Text = path;
        lastDefault = path;
    }

    void Remember()
    {
        Session.Quick(Lang.T("ПАПКА МОДЕЛЕЙ"), () =>
        {
            folder.Text = lastDefault = LocalAiStorage.Remember(Session.Settings, folder.Text ?? "");
            loadedFolder = false;
        });
    }
    readonly Grid layout = new() { ColumnDefinitions = new("*,*"), RowDefinitions = new("Auto,Auto"), ColumnSpacing = 12, RowSpacing = 10 };
    readonly StackPanel summary;
    bool updating = true, scanned;
    bool closed;
    Process? server;
    bool glimmerRunning;
    string? strataPreset;
    bool ownsBasalt;
    Plan? plan;
    Window Owner => (Window)TopLevel.GetTopLevel(this)!;

    public WorkspaceView(Action<string> navigate)
    {
        open = navigate;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Set(ide, Ides.Select(x => new Option(x.Id, x.Name)));
        Set(device, Devices([]));
        Set(family, [new("inkling", "Inkling 2 Mini"), new("qwen4", "Qwen4-35B-A3B"), new("glimmer","Muse Glimmer 1.5 30B")]);
        var checks = new List<Control>();
        foreach (var a in Agents.OrderByDescending(x => x.Id == "codex"))
        {
            var check = new CheckBox { Content = a.Name };
            check.IsCheckedChanged += (_, _) => Refresh();
            cloud.Add(a.Id, check);
            checks.Add(check);
        }
        var clear = Ui.Btn("БЕЗ ОБЛАКА", () =>
        {
            updating = true;
            foreach (var c in cloud.Values) c.IsChecked = false;
            updating = false;
            Refresh();
        });
        var advanced = Buttons(Ui.VStack(4, Ui.Note("Контекст"), context), Ui.VStack(4, Ui.Note("Порт"), port));
        var chooseFolder = Ui.Btn("ВЫБРАТЬ…", () => _ = Pick(), "small");
        var acceptFolder = Ui.Btn("ЗАПОМНИТЬ НА ЭТОМ ПК", Remember, "small");
        var folderTools = Ui.HStack(6, chooseFolder, Ui.Btn("ПРЕДЛОЖИТЬ", () => _ = Suggest(), "small"), acceptFolder);
        storage = Ui.Card("ПАПКА МОДЕЛЕЙ", folder, right: folderTools);
        modelId.PlaceholderText = "Magnitude · Model ID";
        modelId.TextChanged += (_, _) => Refresh();
        assistant = Ui.Card("04   ЛОКАЛЬНЫЙ ПОМОЩНИК", Ui.VStack(8, Pair(family, harness), preset, modelId, advanced));
        Set(terminalProfile, [new("inkling","Basalt · Inkling"), new("qwen","Basalt · Qwen4"),
            new("inkling-vision","Basalt · Inkling Vision"), new("qwen-vision","Basalt · Qwen4 Vision"),
            new("llama-inkling-vision","llama.cpp · Inkling Vision"),
            new("gemma","Basalt · Gemma 4"), new("gemma-vision","Basalt · Gemma 4 Vision"),
            new("llama-gemma","llama.cpp · Gemma 4"), new("llama-vision","llama.cpp · Gemma 4 Vision"),
            .. Glimmer.Weights.SelectMany(g=>new[]{new Option(g.Id,g.Engine+" · "+g.Title),
                new Option(g.Id+"-vision",g.Engine+" · "+g.Title+" · Vision")})]);
        ideLocal = Ui.Card("IDE · LOCAL AI", Ui.VStack(6, terminalHint, terminalProfile,
            Buttons(Ui.Btn("КОМАНДА ЧАТА", () => _ = CopyTerminal(false), "small"),
                Ui.Btn("КОМАНДА API", () => _ = CopyTerminal(true), "small"))));
        connections = Ui.Btn("IDE · MCP ↓", () => ideLocal.BringIntoView(), "small");
        var left = Ui.VStack(10,
            Ui.Card("01   УСТРОЙСТВО", device, right: Ui.HStack(6, connections, Ui.Btn("ОБНОВИТЬ", () => _ = Inventory()))),
            Ui.Card("02   ОСНОВНАЯ IDE", ide),
            Ui.Card("03   ОБЛАЧНЫЕ АГЕНТЫ", Ui.VStack(3, Buttons(checks.ToArray()), Ui.Note("Ведущий агент"), leader), right: clear),
            assistant, ideLocal);
        codexLocal = Ui.Card("CODEX · LOCAL AI", Ui.VStack(5,
            Ui.Note("Проверка файлов без запуска. Codex загружает модель на время запроса."),
            Buttons(Ui.Btn("ПРОВЕРИТЬ", () => _ = LocalAction("status"), "small"),
                Ui.Btn("ПОДКЛЮЧИТЬ MCP", () => _ = LocalAction("connect"), "small"),
                Ui.Btn("ОТКЛЮЧИТЬ MCP", () => _ = LocalAction("disconnect"), "small")), localState));
        folder.TextChanged += (_, _) => localState.Text = "";
        device.SelectionChanged += (_, _) => localState.Text = "";
        summary = Ui.VStack(10, Ui.Card("ТОЛЬКО ЭТОТ ПК", result), storage, codexLocal,
            Buttons(Ui.Btn("СОХРАНИТЬ", () => _ = Save()), Ui.Btn("ОТКРЫТЬ", () => _ = LoadProfile()),
                Ui.Btn("ПОДПИСКИ И API", () => open("llm-providers"))));
        layout.Children.Add(left); layout.Children.Add(summary);
        layout.Margin = new Thickness(16, 12);
        Content = layout;
        SizeChanged += (_, _) => ArrangePanels();
        foreach (var box in new[] { device, ide, family, harness, preset, leader }) box.SelectionChanged += (_, _) => Refresh();
        folder.TextChanged += (_, _) => Refresh();
        port.ValueChanged += (_, _) => Refresh();
        context.Changed += Refresh;
        AttachedToVisualTree += (_, _) => { SyncFolder(); if (!scanned) _ = Inventory(); };
        PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && IsVisible) SyncFolder(); };
        Lang.Changed += () => { if (scanned) _ = Inventory(); else Refresh(); };
        Session.BusyChanged += Refresh;
        updating = false;
        Refresh();
    }

    async Task CopyTerminal(bool serve)
    {
        try
        {
            var path = folder.Text?.Trim() ?? "";
            var card = inventory.Single(d => d.Id == Key(device));
            var profile = Key(terminalProfile);
            var number = (int)(port.Value ?? 8080);
            var status = await LocalAssistantKit.StatusAsync(Session.Settings, path, card.Index);
            var info = status.GetProperty("profiles").EnumerateArray().Single(p => p.GetProperty("profile").GetString() == profile);
            if (!info.GetProperty("filesAndDeviceOK").GetBoolean())
                throw new InvalidOperationException(string.Join("\n", info.GetProperty("issues").EnumerateArray().Select(i => i.GetString())));
            if (card.Id != Key(device) || profile != Key(terminalProfile) || path != folder.Text?.Trim() || number != port.Value) return;
            if (Owner.Clipboard is not { } clipboard) return;
            await clipboard.SetTextAsync(LocalAssistantKit.TerminalCommand(Session.Settings, path, card.Index, profile, serve, number));
            Session.Notify(T("Команда скопирована. Выполни её в PowerShell.", "Command copied. Run in PowerShell."), Level.Ok);
        }
        catch (Exception ex) { await Dialogs.Info(Owner, ex.Message); }
    }

    async Task LocalAction(string action)
    {
        if (Session.Busy || !codexLocal.IsEnabled) return;
        var path = folder.Text?.Trim() ?? "";
        var selected = Key(device);
        var card = inventory.FirstOrDefault(d => d.Id == selected);
        codexLocal.IsEnabled = false;
        try
        {
            var message = "";
            if (action == "status")
            {
                var status = await LocalAssistantKit.StatusAsync(Session.Settings, path, card?.Index);
                var ready = status.GetProperty("profiles").EnumerateArray().Where(p => p.GetProperty("filesAndDeviceOK").GetBoolean())
                    .Select(p => p.GetProperty("profile").GetString()).ToArray();
                message = Environment.MachineName + " · " + (ready.Length == 0 ? T("Нет готовых профилей", "No ready profiles")
                    : string.Join(", ", ready)) + "\n";
                action = "registration";
            }
            else
            {
                var question = action == "connect"
                    ? T("Подключить к Codex все доступные профили из этой папки?", "Connect all available profiles in this folder to Codex?") + "\n" + path
                    : T("Удалить регистрацию audion-local из Codex на этом ПК?", "Remove audion-local from Codex on this PC?");
                if (!await Dialogs.Confirm(Owner, question, action == "connect" ? "ПОДКЛЮЧИТЬ MCP" : "ОТКЛЮЧИТЬ MCP")) return;
            }
            try { message += await LocalAssistantKit.RegistrationAsync(Session.Settings, action, path); }
            catch (Exception ex) { message += ex.Message; }
            if (path == folder.Text?.Trim() && selected == Key(device)) localState.Text = message;
        }
        catch (Exception ex) { localState.Text = ex.Message; }
        finally { codexLocal.IsEnabled = true; }
    }

    void ArrangePanels()
    {
        bool narrow = Bounds.Width < 940;
        Grid.SetRow(summary, narrow ? 1 : 0); Grid.SetColumn(summary, narrow ? 0 : 1);
        Grid.SetColumnSpan(layout.Children[0], narrow ? 2 : 1);
        Grid.SetColumnSpan(summary, narrow ? 2 : 1);
    }

    static Grid Pair(Control a, Control b)
    {
        var grid = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 8 };
        Grid.SetColumn(b, 1);
        grid.Children.Add(a); grid.Children.Add(b);
        return grid;
    }

    static Option[] Devices(Device[] list) => [new("", T("Без локального инференса", "No local inference")),
        .. list.Select(x => new Option(x.Id, $"#{x.Index} {x.Name.Replace("NVIDIA GeForce ", "")} · {x.Free} / {x.Total} MiB")),
        new("cpu", "CPU · llama.cpp")];

    async Task Inventory()
    {
        scanned = true;
        try
        {
            var devices = await WorkspaceRuntime.Devices(default);
            inventory = devices;
            var old = Key(device);
            updating = true;
            Set(device, Devices(devices), old);
            if (DevShots.Dir != null && Environment.GetEnvironmentVariable("AUDION_WORKSPACE_DEMO") == "1")
            {
                device.SelectedIndex = devices.Length > 0 ? 1 : device.ItemCount - 1;
                cloud["codex"].IsChecked = true;
                cloud["grok"].IsChecked = true;
                folder.Text = Environment.GetEnvironmentVariable("AUDION_SHOT_MODELS") ?? @"D:\AI\Models";
                old = Key(device);
            }
            if (Key(device) != old) await Dialogs.Info(Owner, T("Устройство недоступно", "Device unavailable"));
        }
        catch (Exception e) { Log.Error(e.Message); }
        finally { updating = false; Refresh(); }
    }

    async Task Suggest()
    {
        try
        {
            var disk = await LocalAiStorage.SuggestAsync(default);
            if (disk != null) folder.Text = disk.Folder;
            else await Dialogs.Info(Owner, T("Выбери папку на диске данных.", "Select a folder on a data drive."));
        }
        catch (Exception e) { Log.Error(e.Message); }
    }
    async Task Pick()
    {
        if (await Dialogs.PickFolder(Owner, Lang.T("Папка моделей")) is { } path) folder.Text = path;
    }

    void Refresh()
    {
        if (updating) return;
        updating = true;
        plan = null;
        result.Children.Clear();
        try
        {
            var local = Key(device) != "";
            assistant.IsVisible = storage.IsVisible = local;
            codexLocal.IsVisible = local && Key(device) != "cpu";
            connections.IsVisible = ideLocal.IsVisible = codexLocal.IsVisible;
            terminalHint.Text = ide.SelectedItem + T(" · Скопируй команду в PowerShell. Чат или API на этом ПК, без облачных агентов. Для API используй порт выше.",
                " · Copy a command into PowerShell. Local chat or API without cloud agents. API uses the port above.");
            var ids = cloud.Where(x => x.Value.IsChecked == true).Select(x => x.Key).ToArray();
            var leaders = ids.Select(id => new Option(id, Agents.Single(x => x.Id == id).Name)).ToList();
            if (local) leaders.Add(new("local", T("Локальный помощник", "Local assistant")));
            Set(leader, leaders);
            leader.IsEnabled = leaders.Count > 1;
            leader.PlaceholderText = T("Агенты не выбраны", "No agents selected");
            Local? config = null;
            if (local)
            {
                var cpu = Key(device) == "cpu";
                family.IsEnabled = !cpu;
                var gpu=inventory.FirstOrDefault(d=>d.Id==Key(device));
                var suggested=gpu==null ? null : Glimmer.Suggest(gpu);
                if (cpu) family.SelectedIndex = 0;
                else if (lastDevice!=Key(device) && suggested!=null)
                {
                    family.SelectedIndex=2;
                    Set(terminalProfile,terminalProfile.Items.OfType<Option>(),suggested);
                    context.Tokens=32768;
                }
                var hs = Harnesses(Key(family));
                Set(harness, hs.Select(x => new Option(x.Id, x.Name)));
                var h = hs.Single(x => x.Id == Key(harness));
                var preferBasalt = inventory.Any(x => x.Id == Key(device) && x.BasaltCompatible);
                Set(preset, Options(Key(family), h, cpu, preferBasalt)
                    .Select(p => new Option(p.Id, Glimmer.Is(p.Id) ? p.Name+" · "+GlimmerGuide.For(p.Id).Label : p.Name)), lastDevice == Key(device) ? null : suggested ?? "");
                lastDevice = Key(device);
                var selected = Key(preset);
                modelId.IsVisible = selected == "magnitude";
                if (selected != lastPreset)
                {
                    if (modelId.IsVisible && port.Value == 8080) port.Value = 10100;
                    if (lastPreset == "magnitude" && port.Value == 10100) port.Value = 8080;
                    lastPreset = selected;
                }
                config = new(Key(device), selected, h.Id, folder.Text?.Trim().Trim('"') ?? "", context.Tokens, (int)(port.Value ?? 8080),
                    modelId.IsVisible && !string.IsNullOrWhiteSpace(modelId.Text) ? modelId.Text.Trim() : null);
            }
            plan = Build(new(Key(ide), ids, Key(leader), config));
            Render(plan);
        }
        catch (Exception e) { result.Children.Add(Line(e.Message)); }
        finally { updating = false; }
    }

    void Render(Plan p)
    {
        var items = result.Children;
        items.Add(Ui.Text(p.Ide, "big"));
        var setup = Buttons(Ui.Btn("НАСТРОЙКИ IDE", () => open(p.Profile.Ide)),
            Ui.Btn("AI CLI", () => open("ai")), Ui.Btn("УСТАНОВИТЬ НА ЭТОТ ПК", () => _ = Install(p)));
        setup.IsEnabled = !Session.Busy;
        items.Add(setup);
        foreach (var route in p.Routes)
        {
            var label = route.Status switch {
                "vendor-extension" => T("✓ Расширение OpenAI", "✓ OpenAI extension"),
                "listed" => T("✓ В списке OpenAI","✓ Listed by OpenAI"),
                "vendor-cli" => T("✓ Штатный CLI","✓ Official CLI"),
                "vendor-acp" => "✓ ACP",
                "sdk" => T("SDK · сверить вход и оплату","SDK · check sign-in and billing"),
                _ => T("○ Связь с IDE не проверена", "○ IDE integration unverified")
            };
            var badge = Line(label, true);
            if (route.Status != "check") badge.Foreground = new SolidColorBrush(Color.Parse(route.Status=="sdk"?"#D18B45":"#228B22"));
            Ui.Tip(badge, route.Source);
            items.Add(Ui.VStack(2, Line((p.Profile.Leader == route.Agent ? "★ " : "↳ ") + route.Auth +
                T(" · по тарифу", " · plan limits")), badge));
        }
        if (p.Routes.Length == 0) items.Add(Line(T("Облачные агенты отключены", "Cloud agents off"), true));
        if (p.Profile.Local is { } l)
        {
            items.Add(Ui.Rule());
            items.Add(Line((p.Profile.Leader == "local" ? "★ " : "↳ ") + harness.SelectedItem + " → " + p.Preset!.Name));
            items.Add(Line(p.Endpoint + "\n" + p.Alias + (p.Effort == null ? "" : " · " + p.Effort), true));
            if (Glimmer.Is(l.Preset) || l.Preset is "qwen-q8" or "strata-sq10" or "strata-iq3" or "strata-iq3-dflash" or "strata-native" or "basalt" or "basalt-qwen4" or "llama-iq3-base")
                items.Add(Line(T("Обвязка выбирает клиент API. Веса без LoRA.", "Harness selects API client. No LoRA weights."), true));
            if (p.Preset.Engine == "llama.cpp")
                items.Add(Line(WorkspaceRuntime.LlamaServer() ?? T("Сначала установи llama.cpp", "Install llama.cpp first"), true));
            items.Add(Line(p.Preset.Status switch {
                "tested-rtx5070-0.1.73" => T("✓ Codex CLI · проверено на RTX 5070 · Strata 0.1.73", "✓ Codex CLI · tested on RTX 5070 · Strata 0.1.73"),
                "manual" => T("Ручное подключение · проверить ID", "Manual setup · check ID"),
                "preview" => T("Предпросмотр пакета · без LoRA", "Package preview · no LoRA"),
                "experimental" => T("Экспериментально · проверить совместимость", "Experimental · check compatibility"),
                "tested-api" => T("Проверено через API · RTX 5070", "API tested · RTX 5070"),
                "native" => T("Штатный пакет · сверить порт и ID в Local AI", "Native package · match port and ID in Local AI"),
                _ => T("Один слот · только локальный API", "One slot · local API only")
            }));
            if (p.Bytes > 0)
            {
                var size = Line($"{p.Bytes / 1e9:N2} GB · {l.Context:N0} " + T("токенов", "tokens"), true);
                Ui.Tip(size, string.Join("\n", p.Files.Select(x => x.Asset.File)));
                items.Add(size);
            }
            var actions = new List<Control>();
            if (p.Files.Length > 0) actions.Add(Ui.Btn("СКАЧАТЬ", () => _ = Download(p)));
            if (p.Preset.Engine is "llama.cpp" or "Basalt" || IsStrataFile(l.Preset))
                actions.Add(Ui.Btn("ЗАПУСТИТЬ", () => _ = Start(p), "run"));
            else if (p.Preset.Engine != "Magnitude") actions.Add(Ui.Btn("МОДЕЛИ", () => open("strata-models")));
            actions.Add(Ui.Btn("ДВИЖКИ", () => open(p.Preset.Engine == "llama.cpp" ? "local-ai-light" : "strata-engines")));
            actions.Add(Ui.Btn("ПРОВЕРИТЬ API", () => _ = Probe(p)));
            actions.Add(Ui.Btn("КЛИЕНТ", () => _ = Dialogs.Info(Owner, WorkspaceRuntime.Client(p))));
            var row = Buttons(actions.ToArray());
            row.IsEnabled = !Session.Busy;
            items.Add(row);
        }
        if (ownsBasalt && BasaltKit.Running) items.Add(Ui.Btn("ОСТАНОВИТЬ BASALT", () => { BasaltKit.Stop(); ownsBasalt = false; Refresh(); }));
        if (strataPreset != null) items.Add(Ui.Btn("ОСТАНОВИТЬ STRATA", () => _ = StopStrata()));
        if (server is { HasExited: false }) items.Add(Ui.Btn(glimmerRunning ? "ОСТАНОВИТЬ STRATA" : "ОСТАНОВИТЬ LLAMA.CPP", Stop));
        if (p.Profile.Leader.Length == 0)
            items.Add(Line(T("Выбери GPU или CPU для локальной модели. Для работы только с IDE оставь текущий выбор.", "Select a GPU or CPU for a local model. Keep this selection to use the IDE alone."), true));
        else items.Add(Line(T("★ Ведущий агент. Задания передаются вручную.", "★ Lead agent. Tasks are handed off manually."), true));
    }

    async Task Install(Plan p)
    {
        var ideProduct = IdeKit.Find(p.Profile.Ide);
        var portable = (ideProduct == null || ideProduct.Portable.Length > 0) && Session.Settings.Mode(p.Profile.Ide) == "portable";
        var agents = p.Routes.Where(x=>WorkspacePlan.NeedsCli(p.Profile.Ide,x.Agent)).Select(x => AiKit.Agents.Single(a => a.Id == x.Agent)).ToArray();
        var list = new List<string> { p.Ide + " · " + (portable ? "Portable" : "Windows") };
        list.AddRange(agents.Select(x => x.Name + " · CLI"));
        var installLlama = p.Preset?.Engine == "llama.cpp" && WorkspaceRuntime.LlamaServer() == null;
        if (installLlama) list.Add("llama.cpp · WinGet");
        if (p.Preset?.Engine == "Strata") list.Add("Strata Terminal");
        if (p.Preset?.Engine == "Basalt") list.Add("Basalt · Python 3.12 + CUDA");
        var info = T("Установить выбранные программы с настройками разделов? Вход, загрузка весов и запуск выполняются отдельно.",
            "Install the selected software using section settings? Sign-in, weights and launch are separate.");
        if (Session.Busy || !await Dialogs.Confirm(Owner, info + "\n\n" + string.Join("\n", list), "УСТАНОВИТЬ") || plan?.Hash != p.Hash) return;
        if (ideProduct == null)
        {
            if (!await Actions.InstallAsync("vscode")) return;
        }
        else if (!await Session.RunAsync(p.Ide, (progress, stop, ct) => IdeKit.InstallAsync(ideProduct, portable, progress, stop, ct))) return;
        foreach (var a in agents)
            if (!await Session.RunAsync(a.Name, (_, _, ct) => AiKit.InstallAsync(a, false, ct))) return;
        if (installLlama) await Session.RunAsync("llama.cpp", (_, stop, ct) => LightAiKit.InstallLlamaAsync(stop, ct));
        if (p.Preset?.Engine == "Basalt") await Session.RunAsync("Basalt", (progress, stop, ct) => BasaltKit.InstallAsync(Session.Settings, progress, stop, ct));
        if (p.Preset?.Engine == "Strata") await Session.RunAsync("Strata Terminal", (progress, _, ct) => LocalAiKit.InstallTerminalAsync(progress, ct));
    }

    async Task Save()
    {
        if (plan is not { } p) return;
        try
        {
            if (await Dialogs.SaveFile(Owner, "JSON", "workspace.json", "json", "JSON") is { } path)
                SafeFile.WriteAllText(path, JsonSerializer.Serialize(p.Profile, Json));
        }
        catch (Exception e) { await Dialogs.Info(Owner, e.Message); }
    }

    async Task LoadProfile()
    {
        try
        {
            if (await Dialogs.PickFile(Owner, "JSON", "JSON", "*.json") is not { } path) return;
            if (new FileInfo(path).Length > 65536) throw new InvalidDataException("Oversize profile");
            var r = Build(JsonSerializer.Deserialize<Request>(File.ReadAllText(path), Json)!).Profile;
            if (r.Local != null && !device.Items.OfType<Option>().Any(x => x.Id == r.Local.Device))
                throw new InvalidDataException(T("Устройство недоступно", "Device unavailable"));
            updating = true;
            foreach (var c in cloud) c.Value.IsChecked = r.Cloud.Contains(c.Key);
            void Choose(ComboBox b, string id) => b.SelectedItem = b.Items.OfType<Option>().Single(x => x.Id == id);
            Choose(device, r.Local?.Device ?? ""); Choose(ide, r.Ide);
            if (r.Local is { } l)
            {
                lastDevice=l.Device;
                Choose(family, Presets.Single(x => x.Id == l.Preset).Family);
                context.Tokens = l.Context; port.Value = l.Port;
                loadedFolder = l.Folder.Length > 0;
                folder.Text = loadedFolder ? l.Folder : Session.Settings.ModelPath(Environment.MachineName);
            }
            updating = false; Refresh();
            if (r.Local is { } local)
            {
                Choose(harness, local.Harness); Choose(preset, local.Preset);
                modelId.Text = local.ModelId;
                port.Value = local.Port;
            }
            if (r.Leader.Length > 0) Choose(leader, r.Leader);
        }
        catch (Exception e) { updating = false; Refresh(); await Dialogs.Info(Owner, e.Message); }
    }

    async Task Download(Plan p)
    {
        if (p.Profile.Local!.Folder.Length == 0) { folder.BringIntoView(); folder.Focus(); await Pick(); return; }
        long size = 0, partial = 0;
        if (!await Session.RunAsync("SHA-256", async (_, _, ct) => size = await WorkspaceRuntime.Missing(p, ct))) return;
        if (size == 0) { await Dialogs.Info(Owner, "SHA-256 ✓"); return; }
        try
        {
            foreach (var f in p.Files)
            {
                var file = Path.Combine(p.Profile.Local.Folder, f.Asset.File);
                if (!File.Exists(file)) partial += WorkspaceDownload.Existing(file, f.Asset);
            }
        }
        catch (IOException ex) { await Dialogs.Info(Owner, ex.Message); return; }
        if (await Dialogs.Confirm(Owner, $"Hugging Face · {(size - partial) / 1e9:N2} GB\n{p.Profile.Local.Folder}\n" +
            string.Join("\n", p.Files.Select(a => a.Asset.File)), "СКАЧАТЬ") && plan?.Hash == p.Hash)
            await Session.RunAsync(p.Alias!, (progress, _, ct) => WorkspaceRuntime.Prepare(p, progress, ct));
    }

    async Task Start(Plan p)
    {
        if (server is { HasExited: false } || BasaltKit.Running || BasaltServerKit.Running || strataPreset != null)
        {
            await Dialogs.Info(Owner, T("Сначала останови запущенный профиль.", "Stop the running profile first."));
            return;
        }
        if (!await Dialogs.Confirm(Owner,
            $"{p.Alias} · {p.Endpoint} · {p.Profile.Local!.Context:N0}\n{p.Profile.Local.Folder}", "ЗАПУСТИТЬ") || plan?.Hash != p.Hash) return;
        if (p.Preset?.Engine == "Basalt" || IsStrataFile(p.Profile.Local.Preset))
        {
            await Session.RunAsync(p.Preset!.Engine, async (_, _, ct) =>
            {
                var l = p.Profile.Local;
                if (p.Preset!.Engine == "Basalt")
                {
                    if (await WorkspaceRuntime.Missing(p, ct) != 0) throw new IOException("Download the selected weights first");
                    var gpu = await WorkspaceRuntime.GpuIndex(p, ct);
                    var glimmer=p.Preset.Family=="glimmer";
                    var model = glimmer ? new BasaltKit.Model(p.Preset.Name,"",Path.GetFileName(p.Files.Single().Asset.File),l.Context)
                        : BasaltKit.Models.Single(x => x.File == Path.GetFileName(p.Files.Single().Asset.File));
                    await BasaltKit.StartAsync(model with { Context = l.Context }, l.Folder, l.Port, null, null, ct, gpu, p.Alias, glimmerDraft:glimmer ? false : null);
                    ownsBasalt = true;
                }
                else
                {
                    async Task<bool> AcceptEngine() => await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                        Dialogs.Confirm(Owner, T("Загрузить компонент Strata для выбранной модели из канала обновлений проекта?",
                            "Download the selected engine from the Strata update channel?"), "СКАЧАТЬ")) && plan?.Hash == p.Hash;
                    if(Glimmer.IsStrata(l.Preset))
                    {
                        var launch=LocalAgent.Select(new(l.Preset,l.Device,l.Folder,"web",false,l.Context,l.Port,DFlash:false),await WorkspaceRuntime.Devices(ct));
                        server=await Glimmer.Start(launch,AcceptEngine,ct);
                        glimmerRunning=true;
                        if(closed) Stop();
                    }
                    else await WorkspaceRuntime.StartStrata(p, AcceptEngine, name => strataPreset = name, ct);
                }
            });
            return;
        }
        await Session.RunAsync("llama.cpp", async (_, _, ct) =>
        {
            glimmerRunning=false;
            server = await WorkspaceRuntime.Start(p, ct);
            if (closed) { Stop(); return; }
            var process = server;
            process.Exited += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                Log.Raw($"llama.cpp · exit {process.ExitCode}");
                Refresh();
            });
            process.EnableRaisingEvents = true;
        });
    }

    async Task StopStrata()
    {
        if (strataPreset == null) return;
        await Session.RunAsync("Strata", async (_, _, ct) =>
        {
            await WorkspaceRuntime.StopStrata(strataPreset, ct);
            strataPreset = null;
        });
    }

    internal void Close()
    {
        closed = true;
        Stop();
    }

    void Stop()
    {
        try { if (server is { HasExited: false }) server.Kill(true); }
        catch (Exception e) { Log.Error(e.Message); }
    }

    async Task Probe(Plan p)
    {
        try { await Dialogs.Info(Owner, "✓ /v1/models · " + await WorkspaceRuntime.Probe(p, default)); }
        catch (Exception e) { await Dialogs.Info(Owner, e.Message); }
    }
}
