using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Ellipse = Avalonia.Controls.Shapes.Ellipse;
using Avalonia.Layout;
using Avalonia.Threading;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

/// <summary>
/// The page of a section: the two modes on top (FOR THE SYSTEM | PORTABLE) - each its own panel of cards - and, under them, what both
/// modes share. The state is read off the window's thread (registry, files, versions of programs) and shown when it comes; again when
/// something changed, when the versions came, every few seconds while the page is on screen.
/// </summary>
public abstract class KitView : UserControl
{
    protected readonly string KitId;
    readonly ToggleButton _system, _portable;
    // every card of the page stands in these two columns; the groups show and hide their own with the mode
    readonly Columns _page = new();
    protected readonly CardGroup SystemPanel, PortablePanel, SharedPanel;
    bool _reading, _again;

    /// <summary>
    /// The cards of one mode, or those both modes share: they stand in the columns of the page, and a group shows or hides its own with
    /// the mode. A page adds a card as it did to a stack - SystemPanel.Children.Add(card) - and sends it right with <see cref="Right"/>.
    /// </summary>
    protected sealed class CardGroup
    {
        readonly Panel _host;
        readonly System.Collections.Generic.List<Control> _cards = new();
        bool _visible = true;

        public CardGroup(Panel host) => _host = host;
        public CardGroup Children => this;

        public void Add(Control card)
        {
            card.IsVisible = _visible;
            _cards.Add(card);
            _host.Children.Add(card);
        }

        public bool IsVisible
        {
            get => _visible;
            set { _visible = value; foreach (var c in _cards) c.IsVisible = value; }
        }
    }

    /// <summary>A card of the right column - what to do: the install, the options, the folder, the settings. The left one is what there is.</summary>
    protected static T Right<T>(T card) where T : Control { Columns.SetRight(card, true); return card; }

    /// <summary>The card of the portable mode in the right column, under its folder: what goes with the unpacking, and its buttons.</summary>
    protected static Border DeployCard(params Control[] parts) => Right(Ui.Card("РАЗВЁРТЫВАНИЕ", Ui.VStack(8, parts),
        "Портативная сборка в папке выше: как она разворачивается из свежего архива в Download и что с ней можно сделать."));

    protected KitView(string kit, string systemHint, string systemTip, string portableHint, string portableTip)
    {
        KitId = kit;
        SystemPanel = new CardGroup(_page);
        PortablePanel = new CardGroup(_page);
        SharedPanel = new CardGroup(_page);
        _system = ModeButton("monitor", "В СИСТЕМУ", systemHint, systemTip, "system");
        _portable = ModeButton("usb", "ПОРТАТИВНО", portableHint, portableTip, "portable");
        // One switch at the head of the page, as wide as its words - not two halves over the two columns: those would read as if the left
        // column were the system and the right one the portable build, while both columns are the mode chosen here.
        var both = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), ColumnSpacing = 4 };
        Grid.SetColumn(_system, 0); Grid.SetColumn(_portable, 1);
        both.Children.Add(_system); both.Children.Add(_portable);
        var modes = new Border { Child = both, HorizontalAlignment = HorizontalAlignment.Left };
        modes.Classes.Add("modes");

        Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new StackPanel { Margin = new Thickness(14, 12, 18, 14), Spacing = 12, Children = { modes, _page } },
        };
        ShowMode();

        Session.Refresh += () => _ = RefreshAsync();
        Session.BusyChanged += () => { if (IsEffectivelyVisible) _ = RefreshAsync(); };
        Versions.Changed += () => Session.UI(() => _ = RefreshAsync());
        Lang.Changed += () => _ = RefreshAsync();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += (_, _) => { if (IsEffectivelyVisible && !Session.Busy) _ = RefreshAsync(); };
        timer.Start();
        AttachedToVisualTree += (_, _) => _ = RefreshAsync();
    }

    protected Button? PortableRemoval { get; set; }
    protected Button? SystemRemoval { get; set; }
    internal Button? Removal => Portable ? PortableRemoval : SystemRemoval;

    public bool Portable => Session.Settings.Mode(KitId) == "portable";

    ToggleButton ModeButton(string icon, string name, string hint, string tip, string mode)
    {
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, HorizontalAlignment = HorizontalAlignment.Center, Children = { Ui.Icon(icon, 15), Ui.Label(name) } };
        var line = new TextBlock { Text = hint, HorizontalAlignment = HorizontalAlignment.Center };
        line.Classes.Add("hint");
        var button = new ToggleButton { Content = new StackPanel { Spacing = 2, Children = { title, line } }, MinWidth = 250 };
        button.Classes.Add("mode"); button.Classes.Add("twoline"); button.Classes.Add(KitId);
        button.Name = $"Mode_{KitId}_{mode}";
        Avalonia.Automation.AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) =>
        {
            Session.Settings.SetMode(KitId, mode);
            ShowMode();
            Session.Changed();
        };
        return button;
    }

    void ShowMode()
    {
        var portable = Portable;
        _system.IsChecked = !portable; _portable.IsChecked = portable;
        SystemPanel.IsVisible = !portable; PortablePanel.IsVisible = portable;
    }

    /// <summary>The mode from outside (the shots): the same as a press.</summary>
    public void SetMode(string mode) { Session.Settings.SetMode(KitId, mode); ShowMode(); _ = RefreshAsync(); }

    // ------------------------------------------------------------ reading the state

    protected abstract object Read();
    protected abstract void Show(object snapshot);

    public async Task RefreshAsync()
    {
        if (_reading) { _again = true; return; }
        _reading = true;
        try
        {
            do
            {
                _again = false;
                ShowMode();
                var snapshot = await Task.Run(Read);
                Show(snapshot);
            } while (_again);
        }
        catch (Exception ex) { Log.Warn(Lang.F("{0}: состояние не прочитано ({1})", KitId, ex.Message)); }
        finally { _reading = false; }
    }

    protected static bool Free => !Session.Busy;

    // ------------------------------------------------------------ small pieces of the pages

    /// <summary>The light of a version: green - the latest, orange - not there or a newer one is out, gray - the source did not answer.</summary>
    protected static string VersionInk(KitState s) => !s.Installed ? "UpdateInk" : s.Newer == true ? "UpdateInk" : s.Newer == false ? "Run" : "CrumbInk";

    protected static string InstalledText(KitState s, string missing) =>
        !s.Installed ? Lang.T(missing) : s.Newer == true ? Lang.F("{0} → {1} — {2}", s.Version, s.Latest, s.Where) : Lang.F("{0} — {1}", s.Version, s.Where);

    protected static string LatestText(KitState s, string source) =>
        s.Latest.Length == 0 ? Lang.F("{0}: неизвестно", source) : Lang.F("{0}: {1}", source, s.Latest);

    protected static string DownloadedText(KitState s) =>
        s.Downloaded.Length == 0 ? Lang.T("пусто: скачается при установке")
        : Lang.F("{0} · {1}{2}", Path.GetFileName(s.Downloaded), Kit.Size(SizeOf(s.Downloaded)), s.DownloadDue ? Lang.T(" · есть новее") : "");

    static long SizeOf(string path) { try { return new FileInfo(path).Length; } catch { return 0; } }

    protected static (Ellipse Dot, TextBlock Text) Light() => (Ui.Dot("CrumbInk"), Ui.Text(""));

    /// <summary>A row of a card: a caption in the shared column, a light, a text, buttons.</summary>
    protected static TrimRow Row(string caption, Ellipse? dot, TextBlock text, params Control[] buttons)
    {
        // The caption in the column every row of the card shares (as Ui.HStack does it), the text on the width that is left.
        var label = Ui.Text(caption, "caption");
        label.VerticalAlignment = VerticalAlignment.Center;
        PixelGrid.Word(label);
        var cell = new Grid { VerticalAlignment = VerticalAlignment.Center, ColumnDefinitions = { new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "caption" } } };
        cell.Classes.Add("hcell");
        cell.Children.Add(label);
        var row = new TrimRow { Spacing = 10, Flex = text };
        row.Classes.Add("hrow");
        row.Children.Add(cell);
        if (dot != null) row.Children.Add(dot);
        text.TextWrapping = Avalonia.Media.TextWrapping.NoWrap;
        text.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
        text.VerticalAlignment = VerticalAlignment.Center;
        // the whole text in the tip, for when the row has no room for it
        text.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) ToolTip.SetTip(text, string.IsNullOrEmpty(text.Text) ? null : text.Text); };
        PixelGrid.Word(text);
        row.Children.Add(text);
        // a button keeps no margin of its own here: the row spaces its children, and a margin below would lift it off the middle
        foreach (var b in buttons) { b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(0); row.Children.Add(b); }
        return row;
    }

    /// <summary>The links of a card in its upper right corner.</summary>
    protected static Control Links(params (string Text, string Url, string Tip, string Icon)[] links)
    {
        var wrap = new WrapPanel();
        foreach (var (text, url, tip, icon) in links) wrap.Children.Add(Ui.Btn(text, () => Exec.Open(url), "small link", tip, icon));
        return wrap;
    }

    /// <summary>
    /// The folder of the portable build: a field (the path is taken on Enter or when the field is left - not on every key), ВЫБРАТЬ…, ОТКРЫТЬ,
    /// ПО УМОЛЧАНИЮ. An empty field is the default, Portable\&lt;name&gt; beside the program.
    /// </summary>
    protected Border FolderCard(string key, Func<string> current, string fallback, string tip)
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
            Session.Changed();
        }
        field.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) Take(); };
        field.LostFocus += (_, _) => Take();
        var choose = Ui.Btn("ВЫБРАТЬ…", () => _ = ChooseAsync(), "small", "Выбрать другую папку. Подходит пустая папка или папка, где эта программа уже развёрнута: при обновлении программа заменяет её файлы.");
        async Task ChooseAsync()
        {
            if (Session.Owner is not { } owner) return;
            var picked = await Dialogs.PickFolder(owner, Lang.T("Папка портативной сборки"));
            if (picked == null) return;
            field.Text = picked; Take();
        }
        var open = Ui.Btn("ОТКРЫТЬ", () => { var d = current(); if (Directory.Exists(d)) Exec.Open(d); else Session.Notify(Lang.F("Папки ещё нет: {0}", d), Level.Note); }, "small", "Открыть папку в Проводнике.");
        var reset = Ui.Btn("ПО УМОЛЧАНИЮ", () => { Session.Settings.SetFolder(key, null); field.Text = current(); Session.Changed(); }, "small",
            Lang.F("Вернуть папку по умолчанию: {0}", fallback));
        Session.Refresh += () => { if (!field.IsFocused) field.Text = current(); };
        return Ui.Card("ПАПКА", FolderRow(field, choose, open, reset), tip);
    }

    /// <summary>
    /// "Папка:", the field, the buttons: the field takes the width that is left, so a long path never pushes the buttons out of the card
    /// (it scrolls inside the field instead).
    /// </summary>
    protected static Grid FolderRow(TextBox field, params Control[] buttons)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.Classes.Add("hrow");
        var caption = Ui.Text("Папка:", "caption");
        caption.VerticalAlignment = VerticalAlignment.Center;
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star) { MinWidth = 200 });
        Grid.SetColumn(caption, 0); grid.Children.Add(caption);
        Grid.SetColumn(field, 1); grid.Children.Add(field);
        field.VerticalAlignment = VerticalAlignment.Center;
        foreach (var b in buttons)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            b.Margin = new Thickness(0);
            b.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(b, grid.ColumnDefinitions.Count - 1);
            grid.Children.Add(b);
        }
        return grid;
    }

    /// <summary>The portable folder to the Recycle Bin after a question: not while its program runs.</summary>
    protected static async Task RemoveFolderAsync(string folder, string marker, params string[] processes)
    {
        if (!Directory.Exists(folder)) { Session.Notify(Lang.F("Папки нет: {0}", folder), Level.Note); return; }
        if (Kit.FolderProblem(folder, marker) != null) { Session.Notify(Lang.F("В папке {0} нет {1}: она не похожа на портативную сборку и не удаляется", folder, marker), Level.Warn); return; }
        if (Exec.RunningFrom(folder, processes).Count > 0) { Session.Notify(Lang.T("Программа из этой папки запущена — закройте её и повторите"), Level.Warn); return; }
        if (Session.Owner is not { } owner) return;
        if (!await Dialogs.Confirm(owner, Lang.F("Переместить папку {0} в Корзину? Вместе с ней уйдут её настройки и всё, что в ней лежит.", folder), "В КОРЗИНУ", true)) return;
        if (Exec.ToRecycleBin(folder)) Session.Notify(Lang.F("В Корзине: {0}", folder), Level.Ok);
        else Session.Notify(Lang.F("Не удалось переместить в Корзину: {0}", folder), Level.Bad);
        Session.Changed();
    }

    /// <summary>A row of option chips: amber when on, the explanation in the tip; a change is kept at once.</summary>
    protected static ToggleButton OptionChip(string label, string tip, Func<bool> get, Action<bool> set)
    {
        var chip = Ui.Chip(label, tip, true);
        chip.IsChecked = get();
        chip.Click += (_, _) => { set(chip.IsChecked == true); Session.Changed(); };
        return chip;
    }

    /// <summary>
    /// The box of the author's settings of a section, the same on every page: ticked (the default) - the program goes in with the Audion
    /// settings; unticked - it goes in clean, with its own defaults, and what is on the machine is left alone. A change is kept at once.
    /// </summary>
    protected static CheckBox SettingsBox(string text, string tip, Func<bool> get, Action<bool> set)
    {
        var box = new CheckBox { Content = text, IsChecked = get() };
        ToolTip.SetTip(box, tip);
        box.Click += (_, _) => { set(box.IsChecked == true); Session.Changed(); };
        return box;
    }
}
