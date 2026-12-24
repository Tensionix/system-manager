using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

internal sealed class ProviderGuideView : ScrollViewer
{
    sealed record Provider(string Name, string? Agent, string Native, string Api, string Boundary, string Docs)
    {
        public override string ToString() => Name;
    }

    public ProviderGuideView(Action<string> open)
    {
        var choices = new ComboBox { MinWidth = 212 };
        var body = Ui.VStack(10, Ui.Text("ПОДПИСКИ И API", "big"), choices);
        body.Margin = new Thickness(18, 14);
        Content = body;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        try
        {
            var providers = JsonSerializer.Deserialize<Provider[]>(File.ReadAllText(Paths.Data("llm-providers.json"))) ?? Array.Empty<Provider>();
            var details = new ContentControl();
            body.Children.Add(details);
            choices.SelectionChanged += (_, _) =>
            {
                if (choices.SelectedItem is not Provider provider) return;
                var agent = AiKit.Agents.FirstOrDefault(item => item.Id == provider.Agent);
                var actions = Ui.Wrap(Ui.Btn("ДОКУМЕНТАЦИЯ", () => Exec.Open(provider.Docs)),
                    Ui.Btn("РУКОВОДСТВО", () => Exec.Open(Path.Combine(Paths.Root, "Docs", "LLM_PROVIDERS_RU.md"))));
                if (agent != null)
                {
                    actions.Children.Add(Ui.Btn("УСТАНОВИТЬ CLI", () => _ = Session.RunAsync(agent.Name,
                        (_, _, ct) => AiKit.InstallAsync(agent, false, ct))));
                    actions.Children.Add(Ui.Btn("ВОЙТИ ЧЕРЕЗ CLI", () =>
                    {
                        if (AiKit.FindExe(agent).Length == 0) { open("ai"); return; }
                        if (agent.Id == "grok") AiKit.Start(agent); else AiKit.SignIn(agent);
                    }));
                }
                else
                {
                    actions.Children.Add(Ui.Btn("УСТАНОВИТЬ OPENCODE", () => _ = Session.RunAsync("OpenCode", LocalAiKit.InstallOpenCodeAsync)));
                    actions.Children.Add(Ui.Btn("НАСТРОЙКА OPENCODE", () =>
                    {
                        if (LocalAiKit.OpenCodeExe is { } exe) Exec.Launch(exe, "auth login");
                        else open("scenario-install");
                    }));
                }
                details.Content = Ui.VStack(10, Ui.Card("ШТАТНЫЙ ВХОД", Note(provider.Native)),
                    Ui.Card("API И ОПЛАТА", Note(provider.Api)), Ui.Card("УСЛОВИЯ ДОСТУПА", Note(provider.Boundary)), actions);
            };
            choices.ItemsSource = providers;
            choices.SelectedIndex = providers.Length != 0 ? 0 : -1;
        }
        catch (Exception ex) { body.Children.Add(Note(ex.Message)); }
    }

    static TextBlock Note(string text)
    {
        var note = Ui.Note(text);
        note.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        return note;
    }
}
