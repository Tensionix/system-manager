using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

public sealed partial class AiTransferView
{
    readonly StackPanel _library = Ui.VStack(6);
    readonly StackPanel _actions;
    readonly TextBox _root = new() { PlaceholderText = "Диск, сетевая или облачная папка" };
    readonly TextBox _password = new() { PasswordChar = '●', Width = 216, PlaceholderText = "Пароль от 12 символов" };
    readonly TextBox _confirm = new() { PasswordChar = '●', Width = 216, PlaceholderText = "Повторить пароль" };
    readonly CheckBox _protect = new() { Content = "Защитить паролем" };
    readonly ComboBox _copies = new() { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
    readonly TextBlock _preset = Wrapped(""), _report = Wrapped("");
    readonly Button _diagnose = Ui.Btn("ПРОВЕРИТЬ В КЛИЕНТЕ", () => { }, "small");
    WrapPanel _choose = null!;
    Button _refresh = null!;
    static string LastFolder => Path.Combine(AiTransferKit.State, "folder.txt");

    static TextBlock Wrapped(string s)
    {
        var label = Ui.Note(s);
        label.TextWrapping = TextWrapping.Wrap;
        return label;
    }

    static bool Locked(string path) => path.EndsWith(".aibak", StringComparison.OrdinalIgnoreCase);
    string Folder => (_root.Text ?? "").Trim().Trim('"');

    Control LibraryControls()
    {
        try { if (File.Exists(LastFolder)) _root.Text = File.ReadAllText(LastFolder); }
        catch (Exception ex) { Log.Warn(ex.Message); }
        var pick = Ui.Btn("ВЫБРАТЬ", () => _ = PickLibraryAsync(), "small", icon:"folder-open");
        _refresh = Ui.Btn("ОБНОВИТЬ СПИСОК", () => _ = ListAsync(), "small");
        _choose = Ui.Wrap(Ui.Btn("ПРОВЕРИТЬ КОПИЮ", () =>
        {
            if (_copies.SelectedItem is Choice choice) _ = OpenBackupAsync(choice.Key);
        }, "small"));
        _root.TextChanging += (_, _) =>
        {
            _copies.ItemsSource = null;
            if (_import.Loaded)
            {
                _import.Loaded = false;
                _import.Path = null;
                _import.Plan = null;
                if (_importing) Rebuild();
            }
            RefreshControls();
        };
        _copies.SelectionChanged += (_, _) =>
        {
            if (_importing && _import.Loaded && Key(_copies) != _import.Path)
            {
                _import.Loaded = false;
                _import.Path = null;
                _import.Plan = null;
                Rebuild();
            }
        };
        _protect.IsCheckedChanged += (_, _) =>
        {
            _password.Text = _confirm.Text = "";
            RefreshControls();
        };
        var caption = Ui.Label("ПАПКА РЕЗЕРВНЫХ КОПИЙ");
        caption.Margin = new Thickness(0, 0, 9, 0);
        _library.Children.Add(Ui.Wrap(caption, pick,
            Ui.Btn("ОТКРЫТЬ", () => { if (Directory.Exists(Folder)) Exec.Open(Folder); }, "small"), _refresh));
        _library.Children.Add(_root);
        _library.Children.Add(_copies);
        _library.Children.Add(Ui.Wrap(_choose, _protect, _password, _confirm));
        return _library;
    }

    void RefreshControls()
    {
        _sourceToggle.IsVisible = _importing && _import.Loaded;
        _library.IsVisible = _importTools.IsVisible = !_sourceToggle.IsVisible || _sourceToggle.IsChecked == true;
        _body.Children[0].IsVisible = _profileToggle.IsChecked == true;
        _body.Children[1].IsVisible = _filtersToggle.IsChecked == true;
        _refresh.IsVisible = _importing;
        _protect.IsVisible = !_importing;
        _confirm.IsVisible = !_importing && _protect.IsChecked == true;
        _password.IsVisible = _importing || _confirm.IsVisible;
        _password.PlaceholderText = Lang.T(_importing ? "Пароль для AIBAK" : "Пароль от 12 символов");
        _copies.IsVisible = _choose.IsVisible = _importing && _copies.ItemCount > 0;
    }

    void Remember()
    {
        try
        {
            Directory.CreateDirectory(AiTransferKit.State);
            File.WriteAllText(LastFolder, Folder);
        }
        catch (Exception ex) { Log.Warn(ex.Message); }
    }

    async Task PickLibraryAsync()
    {
        if (Owner is not { } owner || await Dialogs.PickFolder(owner, Lang.T("ПАПКА РЕЗЕРВНЫХ КОПИЙ")) is not { } path) return;
        _root.Text = path;
        Remember();
        if (_importing) await ListAsync();
    }

    async Task ListAsync()
    {
        if (Owner is not { } owner) return;
        if (!_importing) Mode(true);
        if (!Path.IsPathFullyQualified(Folder)) { await PickLibraryAsync(); return; }
        _copies.ItemsSource = null;
        _import.Loaded = false;
        _import.Path = null;
        Rebuild();
        if (await RunAsync("ОБНОВИТЬ СПИСОК", "library", Folder, Guid.NewGuid(), true) is not { } result) return;
        Remember();
        var list = new List<Choice>();
        foreach (var item in result.GetProperty("items").EnumerateArray())
        {
            string path = S(item, "path");
            var count = item.GetProperty("count").GetInt32();
            var stamp = LocalDate(item);
            string state = Lang.T(S(item, "status") switch
            {
                "locked" => "Защищено", "online" => "Только в облаке", "unreadable" => "Ошибка чтения", _ => "Без проверки"
            });
            var details = count < 0 ? "" : " · " + S(item, "machine") + " · " + Lang.F("Диалогов {0}", count);
            list.Add(new(path, $"{stamp:dd.MM.yyyy HH:mm zzz} · {state}{details} · {Size(item.GetProperty("size").GetInt64())} · {Path.GetFileName(path)}"));
        }
        _copies.ItemsSource = list;
        _copies.SelectedIndex = list.Count > 0 ? 0 : -1;
        RefreshControls();
        if (list.Count == 0) await Dialogs.Info(owner, Lang.T("Копий в этой папке не найдено."));
    }

    async Task OpenBackupAsync(string path)
    {
        if (Owner is not { } owner) return;
        if (Locked(path) && string.IsNullOrWhiteSpace(_password.Text))
        {
            await Dialogs.Info(owner, Lang.T("Введи пароль для AIBAK и повтори проверку."));
            _password.Focus();
            return;
        }
        // Never allow an unsuccessful verification to leave an older backup actionable.
        _import.Loaded = false;
        _sourceToggle.IsChecked = false;
        _import.Checks.Clear();
        _import.Path = null;
        _import.Plan = null;
        _mapping.Text = "";
        _overwrite.IsChecked = _profileOverwrite.IsChecked = _allowPaths.IsChecked = false;
        _report.Text = "";
        Rebuild();
        await LoadAsync(_import, path);
    }

    async Task<string?> DestinationAsync(Window owner)
    {
        bool protect = _protect.IsChecked == true;
        if (protect && (string.IsNullOrWhiteSpace(_password.Text) || _password.Text.Length < 12 || _password.Text != _confirm.Text))
        {
            await Dialogs.Info(owner, Lang.T("Введи одинаковый пароль дважды. Минимум 12 символов."));
            return null;
        }
        var ext = protect ? "aibak" : "zip";
        var file = $"Audion-AI-{Environment.MachineName}-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.{ext}";
        if (Folder.Length == 0)
        {
            var picked = await Dialogs.SaveFile(owner, Lang.T("СОХРАНИТЬ"), file, ext, ext.ToUpperInvariant());
            if (picked == null) return null;
            if (!picked.EndsWith("." + ext, StringComparison.OrdinalIgnoreCase))
            {
                await Dialogs.Info(owner, Lang.T("Проверь расширение файла.") + " ." + ext);
                return null;
            }
            _root.Text = Path.GetDirectoryName(picked);
            Remember();
            return picked;
        }
        if (!Path.IsPathFullyQualified(Folder) || !Directory.Exists(Folder))
        {
            await Dialogs.Info(owner, Lang.T("Выбери доступную папку для копий."));
            return null;
        }
        Remember();
        return Path.Combine(Folder, file);
    }

    void Preset(string kind)
    {
        var current = Current;
        _overwrite.IsChecked = _profileOverwrite.IsChecked = false;
        current.NotesOnly = kind == "notes";
        current.Chats.Clear();
        current.Data.Clear();
        if (!current.NotesOnly)
            current.Chats.UnionWith(current.Entries.Where(x => !_importing || x.Complete).Select(x => x.Key));
        if (kind != "chats")
            current.Data.UnionWith(current.Categories.Where(x => current.NotesOnly ?
                x.Name is "memory" or "instructions" : x.Default).Select(x => x.Key));
        InvalidatePlan();
        Rebuild();
    }

    async Task MapAsync()
    {
        if (Owner is not { } owner) return;
        var source = Key(_project);
        if (source.Length == 0)
        {
            await Dialogs.Info(owner, Lang.T("Сначала выбери проект в фильтре диалогов."));
            return;
        }
        if (await Dialogs.PickFolder(owner, Lang.T("ВЫБРАТЬ НОВЫЙ ПУТЬ")) is not { } target) return;
        var lines = (_mapping.Text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(x => !x.StartsWith(source + " => ", StringComparison.OrdinalIgnoreCase));
        _mapping.Text = string.Join("\n", lines.Append($"{source} => {target}"));
    }
}
