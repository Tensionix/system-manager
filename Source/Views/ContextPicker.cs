using Avalonia.Controls;
using Avalonia.Layout;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

internal sealed class ContextPicker : StackPanel
{
    readonly ComboBox choices = new() { Width = 180 };
    readonly NumericUpDown custom = new() { Width = 180, Minimum = WorkspacePlan.MinContext, Maximum = WorkspacePlan.MaxContext,
        Increment = 2048, Value = WorkspacePlan.DefaultContext, FormatString = "0", IsVisible = false };
    public event Action? Changed;
    public int Tokens
    {
        get => choices.SelectedIndex is var i && i >= 0 && i < WorkspacePlan.ContextWindows.Length
            ? WorkspacePlan.ContextWindows[i] : (int)(custom.Value ?? WorkspacePlan.DefaultContext);
        set
        {
            if (!WorkspacePlan.ValidContext(value)) throw new ArgumentOutOfRangeException(nameof(value));
            var index = Array.IndexOf(WorkspacePlan.ContextWindows, value);
            if (index < 0) custom.Value = value;
            choices.SelectedIndex = index < 0 ? WorkspacePlan.ContextWindows.Length : index;
        }
    }

    public ContextPicker()
    {
        Spacing = 4;
        HorizontalAlignment = HorizontalAlignment.Left;
        choices.ItemsSource = WorkspacePlan.ContextWindows.Select(n => n == 1024 * 1024 ? $"1M · {n:N0}" : $"{n / 1024}K · {n:N0}")
            .Append(Lang.T("Своё значение")).ToArray();
        Avalonia.Automation.AutomationProperties.SetName(choices, Lang.T("Контекст"));
        choices.SelectionChanged += (_, _) =>
        {
            custom.IsVisible = choices.SelectedIndex == WorkspacePlan.ContextWindows.Length;
            Changed?.Invoke();
        };
        custom.ValueChanged += (_, _) => { if (custom.IsVisible) Changed?.Invoke(); };
        Tokens = WorkspacePlan.DefaultContext;
        Children.Add(choices);
        Children.Add(custom);
        var tip = Lang.T("Общее окно для запроса и ответа. Для 256K–1M проверь поддержку модели и движка, а также запас памяти. После изменения перезапусти модель.");
        Ui.Tip(choices, tip);
        Ui.Tip(custom, tip);
    }
}
