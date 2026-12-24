using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

public sealed partial class AiTransferView
{
    static string Status(string code) => Lang.T(code switch
    {
        "readable" => "Текст прочитан", "archive" => "Только архив", "unknown" => "Текст не распознан",
        "invalid" => "Ошибка формата", "codex_read" => "Codex · список и ход проверены",
        "metadata" => "Codex · ход доступен, проверь название и проект",
        "grok_read" => "Grok · экспорт проверен", "missing" => "Нет в профиле",
        "not_listed" => "Нет в ожидаемом списке", "busy" => "Сначала закрой клиент",
        "unreadable" => "Клиент не прочитал чат", "files" => "Только файлы",
        "unavailable" => "CLI или версия недоступны", "different" => "Различаются файлы",
        "branches" => "Независимые ветки", "local_longer" => "Есть локальное продолжение",
        "backup_longer" => "Есть продолжение в копии", "equal_events" => "События совпадают",
        "ADD" => "Добавить", "REPLACE" => "Заменить", "CONFLICT" => "Конфликт", "SAME" => "Уже совпадает",
        _ => code
    });

    static void Inspection(Selection selection, JsonElement data)
    {
        var chats = data.GetProperty("chats").EnumerateArray().ToArray();
        foreach (var chat in chats)
            selection.Checks[S(chat, "key")] = Status(S(chat, "check")) + " · " +
                Lang.F("Сообщений {0}", chat.GetProperty("messages").GetInt32());
        var counts = chats.GroupBy(c => S(c, "check")).Select(g => $"{Status(g.Key)} · {g.Count()}");
        selection.Verified = string.Join("   ", new[] { Lang.T("Опись и SHA-256 проверены"), S(data, "machine"), S(data, "created") }
            .Concat(counts).Where(x => x.Length != 0));
    }

    static string ConversationSummary(JsonElement data)
    {
        var rows = data.GetProperty("conversations").EnumerateArray();
        var applied = data.TryGetProperty("restored", out _);
        string Label(string key) => !applied ? Status(key) : Lang.T(key switch
        {
            "ADD" => "Добавлено диалогов", "REPLACE" => "Заменено диалогов",
            "CONFLICT" => "Пропущено из-за конфликта", "SAME" => "Уже совпадает", _ => key,
        });
        return string.Join("   ", rows.GroupBy(x => S(x, "state") is { Length: > 0 } action ? action : S(x, "check"))
            .Select(g => $"{Label(g.Key)} · {g.Count()}"));
    }

    void ShowResults(JsonElement data)
    {
        foreach (var row in data.GetProperty("conversations").EnumerateArray())
        {
            var labels = new[] { "state", "relation", "check" }.Select(k => S(row,k)).Where(s => s.Length > 0).Select(Status);
            var text = string.Join(" · ", labels);
            if (row.TryGetProperty("common", out var common))
                text += " · " + Lang.F("Общих событий {0}, локально {1}, в копии {2}",
                    common.GetInt32(), row.GetProperty("local").GetInt32(), row.GetProperty("backup").GetInt32());
            Current.Checks[S(row,"key")] = text;
        }
        _report.Text = ConversationSummary(data);
        _report.IsVisible = _report.Text.Length > 0;
        RenderSessions();
    }

    async Task DiagnoseAsync()
    {
        if (Owner is not { } owner || !await Dialogs.Confirm(owner,
            Lang.T("Проверить выбранные ID в локальном профиле? Codex и Grok запустят CLI без отправки сообщений. Для Claude проверяется наличие файлов."), "ПРОВЕРИТЬ")) return;
        var result = await RunAsync("ПРОВЕРИТЬ В КЛИЕНТЕ", "diagnose", null, Guid.NewGuid(), true,
            Current, allowNewer: _allowNewerCli.IsChecked == true);
        if (result is { } data) ShowResults(data);
    }

    async Task ViewAsync(Entry chat)
    {
        if (Owner is not { } owner || _import.Path is not { } path) return;
        var query = new TextBox { PlaceholderText = Lang.T("Поиск по тексту диалога") };
        var body = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
        ScrollViewer.SetVerticalScrollBarVisibility(body, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        var window = new Window
        {
            Title = chat.Title, Width = 780, Height = 520, MinHeight = 300, MinWidth = 460,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
        };
        using var reader = new AiTransferKit.Viewer();
        var loading = false;
        window.Closing += (_, e) => { if (loading) e.Cancel = true; };
        var offset = 0;
        var filter = "";
        var previous = Ui.Btn("НАЗАД", () => { }, "small");
        var next = Ui.Btn("ДАЛЕЕ", () => { }, "small");
        var find = Ui.Btn("НАЙТИ", () => { }, "small");
        var tools = Ui.Wrap(find, previous, next, Ui.Btn("ЗАКРЫТЬ", window.Close, "small"));
        previous.Click += (_, _) => _ = Page(offset - 48000);
        next.Click += (_, _) => _ = Page(offset + 48000);
        find.Click += (_, _) => { filter = query.Text ?? ""; _ = Page(0); };
        var pane = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(query, Dock.Top);
        DockPanel.SetDock(tools, Dock.Bottom);
        pane.Children.Add(query);
        pane.Children.Add(tools);
        pane.Children.Add(body);
        window.Content = pane;
        async Task<bool> Page(int start)
        {
            loading = true;
            tools.IsEnabled = false;
            var result = await RunAsync("ЧИТАТЬ", "view", path, Guid.NewGuid(), true, _import,
                chat: chat.Key, query: filter, offset: start, reader: reader);
            loading = false;
            tools.IsEnabled = true;
            if (result is not { } data)
            {
                if (window.IsVisible) window.Close();
                return false;
            }
            offset = start;
            previous.IsEnabled = offset > 0;
            next.IsEnabled = data.GetProperty("more").GetBoolean();
            body.Text = S(data, "text") is { Length: > 0 } text ? text : Lang.T("Нет доступного текста по этому запросу.");
            if (data.GetProperty("partial").GetBoolean())
                body.Text += "\n\n" + Lang.T("Дальше повреждённая запись. Показана доступная часть диалога.");
            body.CaretIndex = 0;
            return true;
        }
        Lang.Walk(window);
        if (await Page(0)) await window.ShowDialog(owner);
    }
}
