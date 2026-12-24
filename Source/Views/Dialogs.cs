using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using AudionSystemManager.Core;

namespace AudionSystemManager.Views;

/// <summary>The few questions the program asks: yes or no before what cannot be taken back, and a folder.</summary>
public static class Dialogs
{
    /// <summary>Asks before a change. Destructive confirmations use the coral danger style.</summary>
    public static async Task<bool> Confirm(Window owner, string text, string yes, bool danger = false)
    {
        var result = false;
        var window = new Window
        {
            Title = MainWindow.ProgramName,
            SizeToContent = SizeToContent.WidthAndHeight,
            MinWidth = 420, MaxWidth = 640,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
        };
        var message = new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 580 };
        Lang.Follow(message);
        var ok = Ui.Btn(yes, () => { result = true; window.Close(); }, danger ? "danger" : "run");
        var no = Ui.Btn("ОТМЕНА", () => window.Close());
        window.Content = new StackPanel
        {
            Margin = new Thickness(20, 18), Spacing = 16,
            Children =
            {
                new ScrollViewer { Content = message, MaxHeight = 390 },
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, no } },
            },
        };
        Lang.Walk(window);
        window.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) window.Close(); };
        await window.ShowDialog(owner);
        return result;
    }

    public static async Task Info(Window owner, string text)
    {
        var window = new Window
        {
            Title = MainWindow.ProgramName,
            SizeToContent = SizeToContent.WidthAndHeight,
            MinWidth = 420, MaxWidth = 720,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
        };
        // A read-only box, not a caption: the text (a long command line) can be selected and copied.
        var message = new TextBox { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsReadOnly = true, MaxWidth = 660, MaxHeight = 420, AcceptsReturn = true };
        message.Classes.Add("field");
        message.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        window.Content = new StackPanel
        {
            Margin = new Thickness(20, 18), Spacing = 16,
            Children = { message, new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { Ui.Btn("ПОНЯТНО", () => window.Close(), "run") } } },
        };
        Lang.Walk(window);
        window.KeyDown += (_, e) => { if (e.Key is Avalonia.Input.Key.Escape or Avalonia.Input.Key.Enter) window.Close(); };
        await window.ShowDialog(owner);
    }

    public static async Task<string?> PickFolder(Window owner, string title)
    {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    /// <summary>A file to read. The filter names the kinds shown first ("Списки", "*.txt", "*.lst"...); every file can still be chosen.</summary>
    public static async Task<string?> PickFile(Window owner, string title, string filterName, params string[] patterns)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title, AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType(Lang.T(filterName)) { Patterns = patterns }, FilePickerFileTypes.All },
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    /// <summary>The place of a file to write.</summary>
    public static async Task<string?> SaveFile(Window owner, string title, string suggestedName, string extension, string filterName)
    {
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title, SuggestedFileName = suggestedName, DefaultExtension = extension,
            FileTypeChoices = new[] { new FilePickerFileType(Lang.T(filterName)) { Patterns = new[] { "*." + extension } } },
        });
        return file?.TryGetLocalPath();
    }
}
