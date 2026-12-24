using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

/// <summary>
/// What goes into VS Code, chosen in a window of its own: the settings of the author and every extension of the three lists, a box each, in
/// the sections the lists are written in. It opens before an install, an unpacking and ТОЛЬКО РАСШИРЕНИЯ - what is ticked is what is done -
/// and by ВЫБРАТЬ РАСШИРЕНИЯ on the page. The ticks are kept in the settings of the program only when the window is left by its main button.
/// </summary>
public static class ExtensionsWindow
{
    /// <summary>
    /// Shows the window; true when it is left by <paramref name="go"/> (the ticks are kept then), false when it is closed. With
    /// <paramref name="withSettings"/> the settings of the author are part of the choice; <paramref name="portable"/> says which VS Code
    /// is asked what is installed already.
    /// </summary>
    public static async Task<bool> AskAsync(Window owner, string go, bool withSettings, bool portable)
    {
        var result = false;
        await Build(owner, go, withSettings, portable, answer => result = answer).ShowDialog(owner);
        return result;
    }

    /// <summary>The window as it opens before an install, for the pictures of DevShots (AUDION_SHOT_ONLY=vscode-choice).</summary>
    internal static Window ForShot(Window owner) => Build(owner, "УСТАНОВИТЬ", true, false, _ => { });

    static Window Build(Window owner, string go, bool withSettings, bool portable, System.Action<bool> answer)
    {
        var s = Session.Settings;
        var sections = VsCodeKit.Sections();
        var installed = VsCodeKit.InstalledExtensions(VsCodeKit.ExtensionsFolder(s, portable));
        var window = new Window
        {
            Title = MainWindow.ProgramName,
            Width = System.Math.Clamp(owner.ClientSize.Width, 600, 980),
            Height = System.Math.Clamp(owner.ClientSize.Height, 380, 620), MinWidth = 600, MinHeight = 380,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
        };

        // ------------------------------------------------ the settings of the author
        var settings = new CheckBox { Content = "Настройки автора: settings.json, клавиши и сниппеты Audion", IsChecked = s.Option("vscode.settings", true) };
        ToolTip.SetTip(settings, "Положить настройки Audion (Presets\\VSCode\\settings.json, а с ними клавиши и сниппеты, если они есть в наборе). Прежние откладываются рядом с датой в имени. Без галочки настройки редактора не трогаются.");
        var ripgrep = new CheckBox { Content = "ripgrep для Todo Tree", IsChecked = s.Option("vscode.ripgrep", true), Margin = new Thickness(28, 0, 0, 0) };
        ToolTip.SetTip(ripgrep, "Todo Tree ищет пометки через ripgrep. Путь к нему внутри VS Code меняется с каждым обновлением, поэтому берётся отдельно установленный (нет — ставится через WinGet, без прав) и его настоящий путь пишется в настройки.");
        void Follow() => ripgrep.IsEnabled = settings.IsChecked == true;
        settings.IsCheckedChanged += (_, _) => Follow();
        Follow();

        // ------------------------------------------------ the extensions, by their lists and sections
        var boxes = new List<(CheckBox Box, VsCodeKit.Section Section, string Id)>();
        var count = Ui.Note("");
        void Count()
        {
            var on = boxes.Where(b => b.Box.IsChecked == true).ToList();
            count.Text = Lang.F("Отмечено {0} из {1}; уже стоит {2} из отмеченных.", on.Count, boxes.Count, on.Count(b => installed.Contains(b.Id)));
        }
        var lists = new StackPanel { Spacing = 12 };
        foreach (var group in sections.OrderBy(section => section.List == "ai" ? 0 : section.List == "core" ? 1 : 2).GroupBy(section => section.List))
        {
            var groupBody = new StackPanel { Spacing = 4 };
            foreach (var section in group)
            {
                if (groupBody.Children.Count > 0)
                {
                    var separator = new Border { Height = 1, Margin = new Thickness(0, 2) };
                    Ui.Paint(separator, Border.BackgroundProperty, "SepInk");
                    groupBody.Children.Add(separator);
                }
                var name = Ui.Text(section.Name, "caption");
                name.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
                name.VerticalAlignment = VerticalAlignment.Center;
                if (section.Note.Length > 0) ToolTip.SetTip(name, section.Note);
                var panel = new WrapPanel { Orientation = Orientation.Horizontal };
                foreach (var id in section.Ids)
                {
                    var box = new CheckBox { Content = VsCodeView.Short(id), IsChecked = VsCodeKit.On(s, section, id), Margin = new Thickness(0, 0, 14, 0) };
                    ToolTip.SetTip(box, id + "\n" + (installed.Contains(id) ? Lang.T("Установлено.") : Lang.T("Не установлено.")) + (section.Note.Length > 0 ? "\n\n" + section.Note : ""));
                    box.IsCheckedChanged += (_, _) => Count();
                    boxes.Add((box, section, id));
                    panel.Children.Add(box);
                }
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("150,*"), ColumnSpacing = 10 };
                Grid.SetColumn(panel, 1);
                row.Children.Add(name);
                row.Children.Add(panel);
                groupBody.Children.Add(row);
            }
            lists.Children.Add(Ui.Card(VsCodeView.ListTitle(group.Key), groupBody, VsCodeView.ListTip(group.Key)));
        }
        Count();

        void Tick(System.Func<(CheckBox Box, VsCodeKit.Section Section, string Id), bool> on)
        {
            foreach (var b in boxes) b.Box.IsChecked = on(b);
        }
        var all = Ui.Btn("ВСЕ", () => Tick(_ => true), "small", "Отметить все расширения трёх списков.");
        var byLists = Ui.Btn("ПО СПИСКАМ", () => Tick(b => VsCodeKit.DefaultOn(b.Section)), "small",
            "Отметить как задумано списками: ядро целиком, из ИИ-агентов — Claude, Codex и Kilo Code, необязательные — нет.");
        var none = Ui.Btn("СНЯТЬ ВСЁ", () => Tick(_ => false), "small", "Снять все галочки: VS Code встанет без расширений.");

        // ------------------------------------------------ the answer
        var ok = Ui.Btn(go, () =>
        {
            foreach (var (box, section, id) in boxes) VsCodeKit.Set(s, section, id, box.IsChecked == true, save: false);
            if (withSettings)
            {
                s.SetOption("vscode.settings", settings.IsChecked == true, true);
                s.SetOption("vscode.ripgrep", ripgrep.IsChecked == true, true);
            }
            s.Save();
            answer(true);
            window.Close();
        }, "run");
        var cancel = Ui.Btn("ОТМЕНА", () => window.Close());

        var top = Ui.VStack(10,
            Ui.Text("VS CODE: РАСШИРЕНИЯ И НАСТРОЙКИ", "cardtitle"),
            Ui.Note("Что поставить вместе с VS Code. Галочки запоминаются, когда окно закрыто кнопкой внизу; ОТМЕНА оставляет всё как было."));
        if (withSettings) top.Children.Add(Ui.VStack(4, settings, ripgrep));
        top.Children.Add(Ui.Wrap(all, byLists, none, count));
        top.Margin = new Thickness(0, 0, 0, 10);
        var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 12, 0, 0), Children = { ok, cancel } };
        var scroll = new ScrollViewer { Content = lists, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var dock = new DockPanel { Margin = new Thickness(20, 18) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        dock.Children.Add(top);
        dock.Children.Add(bottom);
        dock.Children.Add(scroll);
        window.Content = dock;
        Lang.Walk(window);
        Lang.Follow(count);
        window.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) window.Close(); };
        return window;
    }
}
