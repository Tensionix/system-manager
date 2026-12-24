using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using AudionSystemManager.Core;

namespace AudionSystemManager.Views;

/// <summary>
/// DOWNLOADS: what the buttons have downloaded into Download\ - installers and portable archives. The folder can be carried to another
/// machine with the program: the sections take the newest file of their kind from it. What is not needed goes to the Recycle Bin.
/// </summary>
public sealed class DownloadsView : UserControl
{
    sealed record Item(string Path, string Name, long Size, DateTime Changed, string Kit);

    readonly StackPanel _rows = new() { Spacing = 0 };
    readonly TextBlock _total = Ui.Text("");
    readonly Button _clear;

    public DownloadsView()
    {
        var open = Ui.Btn("ПАПКА ЗАГРУЗОК", () => Exec.Open(Paths.Downloads), "small", "Открыть папку Download в Проводнике.");
        _clear = Ui.Btn("ВСЁ В КОРЗИНУ", () => _ = ClearAsync(), "small danger", "Переместить всё, что лежит в Download, в Корзину. Нужное скачается снова при установке.");
        var head = Ui.HStack(10, Ui.Text("Всего:", "caption"), _total, open, _clear);
        var card = Ui.Card("ЗАГРУЗКИ", Ui.VStack(8, head, _rows),
            "Папка Download рядом с программой: установщики и портативные архивы, которые скачали кнопки СКАЧАТЬ, УСТАНОВИТЬ и РАЗВЕРНУТЬ. Разделы берут из неё самый свежий файл своего вида, " +
            "а прежний того же вида убирают, когда скачан новый. Папку можно унести на другую машину вместе с программой — ставить можно будет без сети.");
        Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new StackPanel { Margin = new Thickness(14, 12, 18, 14), Spacing = 12, Children = { card } },
        };
        Session.Refresh += () => { if (IsEffectivelyVisible) Refresh(); };
        AttachedToVisualTree += (_, _) => Refresh();
        PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && IsVisible) Refresh(); };
    }

    static string KitOf(string name) =>
        name.StartsWith("PowerShell-", StringComparison.OrdinalIgnoreCase) ? "pwsh"
        : name.StartsWith("Microsoft.WindowsTerminal", StringComparison.OrdinalIgnoreCase) ? "terminal"
        : name.StartsWith("python-", StringComparison.OrdinalIgnoreCase) ? "python"
        : name.StartsWith("VSCode", StringComparison.OrdinalIgnoreCase) ? "vscode" : "";

    void Refresh()
    {
        var items = new List<Item>();
        try
        {
            foreach (var file in new DirectoryInfo(Paths.Downloads).EnumerateFiles())
                items.Add(new Item(file.FullName, file.Name, file.Length, file.LastWriteTime, KitOf(file.Name)));
        }
        catch { }
        items = items.OrderBy(i => Array.IndexOf(Actions.Kits, i.Kit) is var n && n < 0 ? 99 : n).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
        _rows.Children.Clear();
        if (items.Count == 0) _rows.Children.Add(Ui.Note("Пусто. Установщики и архивы появятся здесь, когда их скачают разделы."));
        foreach (var item in items)
        {
            var it = item;
            var icon = it.Kit.Length > 0 ? Actions.Icon(it.Kit, 15) : Ui.Icon("file-text", 15, false, "TextMuted");
            var name = Ui.Text(it.Name, "mono");
            var meta = Ui.Text(Lang.F("{0} · {1:dd.MM.yyyy HH:mm}", Kits.Kit.Size(it.Size), it.Changed), "caption");
            var show = Ui.Btn("ПОКАЗАТЬ", () => Exec.Reveal(it.Path), "small", "Показать файл в Проводнике.", "folder-open");
            var remove = Ui.Btn("В КОРЗИНУ", () => Remove(it.Path), "small", "Переместить файл в Корзину.");
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto"), ColumnSpacing = 10 };
            icon.VerticalAlignment = VerticalAlignment.Center;
            name.VerticalAlignment = meta.VerticalAlignment = VerticalAlignment.Center;
            show.Margin = remove.Margin = new Thickness(0);
            Grid.SetColumn(icon, 0); Grid.SetColumn(name, 1); Grid.SetColumn(meta, 2); Grid.SetColumn(show, 3); Grid.SetColumn(remove, 4);
            grid.Children.Add(icon); grid.Children.Add(name); grid.Children.Add(meta); grid.Children.Add(show); grid.Children.Add(remove);
            var row = new Border { Child = grid };
            row.Classes.Add("row");
            _rows.Children.Add(row);
        }
        _total.Text = Lang.F("{0} в {1} файлах", Kits.Kit.Size(items.Sum(i => i.Size)), items.Count);
        _clear.IsEnabled = items.Count > 0 && !Session.Busy;
        Lang.Walk(_rows);
    }

    void Remove(string path)
    {
        if (Session.Busy) { Session.Notify(Lang.F("Занято: {0}", Session.BusyText), Level.Warn); return; }
        if (Exec.ToRecycleBin(path)) Session.Notify(Lang.F("В Корзине: {0}", Path.GetFileName(path)), Level.Ok);
        else Session.Notify(Lang.F("Не удалось переместить в Корзину: {0}", Path.GetFileName(path)), Level.Bad);
        Session.Changed();
        Refresh();
    }

    async Task ClearAsync()
    {
        if (Session.Owner is not { } owner) return;
        if (!await Dialogs.Confirm(owner, Lang.T("Переместить всё содержимое папки Download в Корзину?"), "В КОРЗИНУ", true)) return;
        foreach (var file in Directory.EnumerateFiles(Paths.Downloads).ToList()) Exec.ToRecycleBin(file);
        Session.Notify(Lang.T("Папка Download очищена: файлы в Корзине."), Level.Ok);
        Session.Changed();
        Refresh();
    }
}
