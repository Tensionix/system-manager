using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Threading;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

internal sealed class BasaltServerView : ScrollViewer
{
    readonly ContextPicker _context = new();
    readonly ComboBox _model = new() { ItemsSource = BasaltKit.Models, SelectedIndex = 0, MinWidth = 250 };
    readonly TextBox _data = new() { Classes = { "field" } };
    readonly TextBox _port = new() { Text = BasaltKit.Port.ToString(), Width = 66, Classes = { "field" } };
    readonly TextBox _networkPort = new() { Text = "8080", Width = 66, Classes = { "field" } };
    readonly ComboBox _address = new() { MinWidth = 138 };
    readonly TextBox _clients = new() { Classes = { "field" } };
    readonly CheckBox _network = new();
    readonly CheckBox _autoStart = new();
    readonly TextBlock _plan = Ui.Note("");
    readonly TextBlock _status = Ui.Note("");
    readonly StackPanel _networkFields;
    readonly Button _apply, _start, _stop, _export, _key, _panel;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    bool _suggested;
    bool _loaded;
    bool _hasConfig;

    Window? Owner => TopLevel.GetTopLevel(this) as Window;

    public BasaltServerView()
    {
        GlimmerLabels.Models(_model);
        _clients.MinWidth = 200;
        Avalonia.Automation.AutomationProperties.SetName(_data, Lang.T("ПАПКА МОДЕЛЕЙ"));
        Avalonia.Automation.AutomationProperties.SetName(_model, Lang.T("МОДЕЛИ"));
        _plan.TextWrapping = _status.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        _plan.IsVisible = false;
        _network.Content = Ui.Text("ДОСТУП В LAN / VPN");
        _autoStart.Content = Ui.Text("ЗАПУСКАТЬ ПРИ ВХОДЕ В WINDOWS");
        _networkFields = Ui.VStack(8, Spaced(Ui.HStack(8, Ui.Label("IPv4 сервера"), _address),
                Ui.HStack(8, Ui.Label("Порт клиентов"), _networkPort)),
            Ui.Label("IPv4 клиентов через запятую"), _clients,
            Ui.Note("Клиенты получают доступ к API из списка адресов. Панель Basalt открывается на сервере. Для удалённых клиентов используй частную VPN."));
        _network.IsCheckedChanged += (_, _) => _networkFields.IsVisible = _network.IsChecked == true;
        _networkFields.IsVisible = false;
        _apply = Button("УСТАНОВИТЬ И ЗАПУСТИТЬ", ApplyAsync, "run");
        _start = Button("ЗАПУСТИТЬ СОХРАНЁННЫЙ", () => Run("ЗАПУСТИТЬ BASALT", (_, _, ct) => BasaltServerKit.StartAsync(ct)));
        _stop = Button("ОСТАНОВИТЬ", () => Run("ОСТАНОВИТЬ BASALT", (_, _, ct) => BasaltServerKit.StopAsync(ct)));
        _export = Button("СОХРАНИТЬ MD ДЛЯ КЛИЕНТА", ExportAsync);
        _key = Button("КОПИРОВАТЬ КЛЮЧ", CopyKeyAsync);
        _panel = Button("ПАНЕЛЬ НА СЕРВЕРЕ", () => Run("ОТКРЫТЬ ПАНЕЛЬ", (_, _, _) =>
        {
            Exec.Open("http://127.0.0.1:" + BasaltServerKit.Saved()!.Port + "/");
            return Task.CompletedTask;
        }));
        var folder = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        var pick = Button("ВЫБРАТЬ ПАПКУ", PickAsync);
        Grid.SetColumn(pick, 1);
        folder.Children.Add(_data);
        folder.Children.Add(pick);

        var body = Ui.VStack(10, Ui.Text("СЕРВЕР BASALT", "big"),
            Ui.Card("МОДЕЛЬ И ПАПКА", Ui.VStack(8, folder,
                Spaced(_model, Ui.HStack(8, Ui.Label("Контекст"), _context), Ui.HStack(8, Ui.Label("Порт Basalt"), _port)),
                Ui.Note("Проверка покажет размер загрузки и свободное место. Размещение весов и кэша определяет выбранная модель в Basalt.")),
                icon: ProductMarks.Icon("basalt")),
            Ui.Card("ДОСТУП", Ui.VStack(8, Spaced(_network, _autoStart), _networkFields)),
            Ui.Card("РАЗВЁРТЫВАНИЕ", Ui.VStack(8, _plan,
                Ui.Wrap(Button("ПРОВЕРИТЬ ПЛАН", InspectAsync), _apply, _start, _stop), _status)),
            Ui.Card("КЛИЕНТЫ", Ui.Wrap(_export, _key, _panel)));
        body.Margin = new Thickness(18, 14);
        Content = body;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        _timer.Tick += (_, _) => Refresh();
        Session.BusyChanged += Refresh;
        AttachedToVisualTree += async (_, _) =>
        {
            if (!_loaded)
            {
                Load(); _loaded = true;
                if (!_hasConfig && await Glimmer.Detect() is {Engine:"Basalt"} pack && !_hasConfig && _model.SelectedIndex==0)
                {
                    _model.SelectedItem=BasaltKit.Models.Single(x=>x.File==Path.GetFileName(pack.Artifact.Asset.File));
                    _context.Tokens=32768;
                }
            }
            if (!_hasConfig && string.IsNullOrWhiteSpace(_data.Text))
                _data.Text = Session.Settings.ModelPath(Environment.MachineName);
            _timer.Start();
            Refresh();
            if (!_suggested && string.IsNullOrWhiteSpace(_data.Text))
            {
                _suggested = true;
                await SuggestAsync();
            }
        };
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }

    static Button Button(string text, Func<Task> action, string? style = null) =>
        Ui.Btn(text, () => _ = action(), style);

    static WrapPanel Spaced(params Control[] controls)
    {
        var row = Ui.Wrap(controls);
        row.ItemSpacing = 16;
        row.LineSpacing = 8;
        return row;
    }

    void ShowPlan(string text)
    {
        _plan.Text = text;
        _plan.IsVisible = true;
    }

    void Load()
    {
        var addresses = BasaltServerKit.Addresses();
        _address.ItemsSource = addresses;
        try
        {
            if (BasaltServerKit.Saved() is not { } settings) return;
            _hasConfig = true;
            _data.Text = settings.Data;
            _port.Text = settings.Port.ToString();
            _networkPort.Text = settings.NetworkPort.ToString();
            _model.SelectedItem = BasaltKit.Models.FirstOrDefault(model => model.File == settings.ModelFile) ?? BasaltKit.Models[0];
            _context.Tokens = settings.Context ?? ((BasaltKit.Model)_model.SelectedItem!).Context;
            _clients.Text = string.Join(", ", settings.Clients ?? Array.Empty<string>());
            _address.SelectedItem = addresses.Contains(settings.Address) ? settings.Address : null;
            _network.IsChecked = !string.IsNullOrEmpty(settings.Address);
            _autoStart.IsChecked = settings.AutoStart;
        }
        catch (Exception ex) { ShowPlan(ex.Message); }
    }

    void Refresh()
    {
        var running = BasaltServerKit.Running;
        var status = BasaltServerKit.Status();
        _status.Text = running ? Lang.T(status.Phase == "ready" ? "Сервер готов" : "Сервер запускается") :
            status.Phase == "failed" ? status.Error : Lang.T("Сервер остановлен");
        _apply.IsEnabled = !Session.Busy && !running && !BasaltKit.Running;
        _start.IsEnabled = _apply.IsEnabled && _hasConfig;
        _stop.IsEnabled = running && !Session.Busy;
        _export.IsEnabled = _key.IsEnabled = _hasConfig && !Session.Busy;
        _panel.IsEnabled = running && status.Phase == "ready";
    }

    async Task SuggestAsync()
    {
        try
        {
            var volume = await LocalAiStorage.SuggestAsync(CancellationToken.None);
            if (volume != null && string.IsNullOrWhiteSpace(_data.Text)) _data.Text = volume.Folder;
        }
        catch (Exception ex) { ShowPlan(ex.Message); }
    }

    async Task PickAsync()
    {
        if (Owner is { } owner && await Dialogs.PickFolder(owner, Lang.T("ПАПКА МОДЕЛЕЙ")) is { } path) _data.Text = path;
    }

    BasaltServerKit.Plan Plan()
    {
        var remote = _network.IsChecked == true;
        if (!int.TryParse(_port.Text, out var port) || !int.TryParse(_networkPort.Text, out var networkPort))
            throw new InvalidOperationException(Lang.T("Укажи порты от 1 до 65535."));
        if (remote && _address.SelectedItem is not string)
            throw new InvalidOperationException(Lang.T("Выбери IPv4 этого ПК и укажи IPv4 хотя бы одного клиента LAN или VPN."));
        return new(_data.Text ?? "", ((BasaltKit.Model)_model.SelectedItem!).File, port,
            remote ? _address.SelectedItem!.ToString()! : "", networkPort,
            (_clients.Text ?? "").Split(new[] { ',', ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries), _autoStart.IsChecked == true, _context.Tokens);
    }

    Task<bool> Run(string title, Func<Progress, Action<bool>, CancellationToken, Task> work) => Session.RunAsync(Lang.T(title), work);

    async Task<BasaltServerKit.Check?> CheckAsync()
    {
        BasaltServerKit.Check? result = null;
        try
        {
            var plan = Plan();
            if (!await Run("ПРОВЕРИТЬ ПЛАН", async (_, _, ct) => result = await BasaltServerKit.InspectAsync(plan, ct))) return null;
        }
        catch (Exception ex) { ShowPlan(ex.Message); return null; }
        if (result == null) return null;
        ShowPlan(Lang.F("{0} · {1:N1} ГБ весов · {2:N1} ГБ свободно\n{3}\n{4}",
            result.Model.Name + $" · {result.Model.Context:N0}", result.Weights.Size / 1e9, result.Free / 1e9, result.Gpu, result.Plan.Api.AbsoluteUri));
        return result;
    }

    async Task InspectAsync() => await CheckAsync();

    async Task ApplyAsync()
    {
        if (Owner is not { } owner || await CheckAsync() is not { } check) return;
        var message = _plan.Text + "\n\n" + Lang.T("Подготовить зависимости и модель, запустить Basalt и проверить генерацию?");
        if (check.Plan.Address.Length != 0)
            message += "\n" + Lang.F("Брандмауэр Windows разрешит API для следующих IPv4: {0}.", string.Join(", ", check.Plan.Clients!));
        if (!await Dialogs.Confirm(owner, message, "УСТАНОВИТЬ И ЗАПУСТИТЬ")) return;
        if (await Run("УСТАНОВИТЬ И ЗАПУСТИТЬ", (progress, stoppable, ct) =>
            BasaltServerKit.ApplyAsync(check.Plan, Session.Settings, progress, stoppable, ct))) Load();
        Refresh();
    }

    async Task ExportAsync()
    {
        if (Owner is not { } owner || await Dialogs.SaveFile(owner, Lang.T("СОХРАНИТЬ MD ДЛЯ КЛИЕНТА"), "Basalt-client.md", "md", "Markdown") is not { } path)
            return;
        Session.Quick(Lang.T("СОХРАНИТЬ MD ДЛЯ КЛИЕНТА"), () =>
        {
            SafeFile.WriteAllText(path, BasaltServerKit.ClientMarkdown(BasaltServerKit.Saved()!));
            Log.Ok(path);
        });
    }

    async Task CopyKeyAsync()
    {
        if (Owner?.Clipboard is not { } clipboard) return;
        try
        {
            await clipboard.SetTextAsync(BasaltServerKit.ReadKey());
            Session.Notify(Lang.T("Ключ скопирован."), Level.Ok);
        }
        catch (Exception ex) { Session.Notify(ex.Message, Level.Bad); }
    }
}
