using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

/// <summary>
/// AI CLI: Claude Code, Codex and Grok Build in the console, and the exotic Antigravity CLI last. One card per agent: its version against the
/// latest, whether it is signed in, and its buttons - install or update (by the installer and the commands of its authors), sign in (OAuth in
/// the browser, started by the CLI in a console window of its own), sign out, start. These agents live in the profile of the user: there is
/// no mode of installing here.
/// </summary>
public sealed class AiView : UserControl
{
    sealed class Row
    {
        public AiKit.Agent Agent = null!;
        public (Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text) Version, Signed;
        public Button Install = null!, SignIn = null!, SignOut = null!, Start = null!;
        public ToggleButton Pick = null!;
    }

    readonly List<Row> _rows = new();
    readonly List<Button> _busyButtons = new();
    bool _reading, _again;

    public AiView()
    {
        var s = Session.Settings;
        // the agents by turns left and right: they are alike, a column of four would leave half the window empty
        var cards = new Columns();
        foreach (var agent in AiKit.Agents)
        {
            var a = agent;
            var row = new Row { Agent = a, Version = (Ui.Dot("CrumbInk"), Ui.Text("")), Signed = (Ui.Dot("CrumbInk"), Ui.Text("")) };
            Button B(string text, Action click, string? classes, string tip) { var b = Ui.Btn(text, click, classes, tip); _busyButtons.Add(b); return b; }
            row.Install = B("УСТАНОВИТЬ", () => _ = Session.RunAsync(Lang.F("{0}: установить", a.Name), async (_, _, cancel) => await AiKit.InstallAsync(a, false, cancel)), "run",
                Lang.F("Ставит {0} установщиком его авторов ({1} | iex: в профиль пользователя, папка программы — в PATH пользователя, без прав администратора) или обновляет стоящий его собственной командой. Последняя версия уже стоит — ничего не делает.", a.Name, "irm " + a.Script));
            row.SignIn = B("ВОЙТИ", () => { if (AiKit.SignIn(a)) Session.Notify(Lang.F("{0}: вход открыт в отдельном окне консоли и в браузере.", a.Name), Level.Note); }, "small link",
                a.Login.Length > 0
                    ? Lang.F("Вход в {0} через браузер (OAuth): в отдельном окне консоли запускается {1} {2}, он открывает страницу входа. Если CLI о чём-то спросит — ответ там же.", a.Name, a.ExeName, a.Login)
                    : Lang.F("Вход в {0} через браузер: в отдельном окне консоли запускается {1}; без сохранённого входа он сам открывает страницу входа.", a.Name, a.ExeName));
            row.SignOut = B("ВЫЙТИ", () => _ = SignOutAsync(a), "small", Lang.F("Выход из аккаунта в {0} ({1} {2}).", a.Name, a.ExeName, a.Logout));
            // a CLI that signs out only from inside itself has no button for it here: its card says how
            row.SignOut.IsVisible = a.Logout.Length > 0;
            row.Start = Ui.Btn("ЗАПУСТИТЬ", () => { if (!AiKit.Start(a)) Session.Notify(Lang.F("{0} не установлен", a.Name), Level.Warn); }, "small", Lang.F("Открыть {0} в отдельном окне консоли, в папке пользователя.", a.Name));
            row.Pick = Ui.Chip("КНОПКОЙ ВНИЗУ", Lang.F("Ставить и обновлять {0} кнопкой УСТАНОВИТЬ внизу окна вместе с остальными отмеченными.", a.Name), true);
            row.Pick.IsChecked = AiKit.Picked(s, a);
            row.Pick.Click += (_, _) => { s.SetOption("ai." + a.Id, row.Pick.IsChecked == true, !a.Exotic); Session.Changed(); };

            var logo = a.Logo.StartsWith("icon:", StringComparison.Ordinal) ? Ui.Icon(a.Logo[5..], 22, false, "TextMain") : Ui.Logo(a.Logo, 22);
            logo.VerticalAlignment = VerticalAlignment.Top;
            logo.Margin = new Thickness(0, 2, 0, 0);
            var body = Ui.VStack(8,
                RowOf("Версия:", row.Version, row.Install, row.Start),
                RowOf("Вход:", row.Signed, row.SignIn, row.SignOut),
                Ui.Note(a.Note),
                Ui.Wrap(row.Pick));
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
            Grid.SetColumn(logo, 0); Grid.SetColumn(body, 1);
            line.Children.Add(logo); line.Children.Add(body);
            var card = Ui.Card(a.Name.ToUpperInvariant(), line, Lang.F("{0}: агент в консоли. Ставится в профиль пользователя.", a.Name),
                right: new WrapPanel { Children = { Ui.Btn("САЙТ", () => Exec.Open(a.Site), "small link", Lang.F("Документация {0}.", a.Name), "external-link") } });
            Columns.SetRight(card, _rows.Count % 2 == 1);
            cards.Children.Add(card);
            _rows.Add(row);
        }
        var note = Ui.Card("КАК ЭТО УСТРОЕНО", Ui.VStack(6,
                Ui.Note("Каждый агент ставится так, как его ставят авторы: их установщиком (PowerShell, irm … | iex) — в профиль пользователя, без прав администратора; его папка добавляется в PATH пользователя, новые консоли видят команду сразу."),
                Ui.Note("Вход — OAuth в браузере по вашей подписке: кнопка ВОЙТИ запускает команду входа самого CLI в отдельном окне консоли. Есть ли вход, программа видит по файлу, где CLI хранит вход, — только по тому, что файл есть; сам файл не читается и никуда не передаётся. Antigravity CLI хранит вход в диспетчере учётных данных Windows — его программа не проверяет.")),
            "Обновление: Claude Code, Grok и Antigravity — своими командами (claude update, grok update, agy update), Codex — тем же установщиком. Версия после обновления сверяется с последней: не сдвинулась — ещё раз установщиком авторов, и тогда старая версия — отказ, а не «готово».");
        Columns.SetRight(note, true);
        cards.Children.Add(note);
        Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new StackPanel { Margin = new Thickness(14, 12, 18, 14), Spacing = 12, Children = { cards } },
        };
        Session.Refresh += () => _ = RefreshAsync();
        Session.BusyChanged += () => { if (IsEffectivelyVisible) _ = RefreshAsync(); };
        Versions.Changed += () => Session.UI(() => _ = RefreshAsync());
        Lang.Changed += () => _ = RefreshAsync();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += (_, _) => { if (IsEffectivelyVisible && !Session.Busy) _ = RefreshAsync(); };
        timer.Start();
        AttachedToVisualTree += (_, _) => _ = RefreshAsync();
    }

    static TrimRow RowOf(string caption, (Avalonia.Controls.Shapes.Ellipse Dot, TextBlock Text) light, params Control[] buttons)
    {
        var label = Ui.Text(caption, "caption");
        label.VerticalAlignment = VerticalAlignment.Center;
        PixelGrid.Word(label);
        var cell = new Grid { VerticalAlignment = VerticalAlignment.Center, ColumnDefinitions = { new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "caption" } } };
        cell.Classes.Add("hcell");
        cell.Children.Add(label);
        var row = new TrimRow { Spacing = 10, Flex = light.Text };
        row.Classes.Add("hrow");
        row.Children.Add(cell);
        row.Children.Add(light.Dot);
        light.Text.TextTrimming = TextTrimming.CharacterEllipsis;
        light.Text.VerticalAlignment = VerticalAlignment.Center;
        PixelGrid.Word(light.Text);
        row.Children.Add(light.Text);
        foreach (var b in buttons) { b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(0); row.Children.Add(b); }
        return row;
    }

    async Task SignOutAsync(AiKit.Agent a)
    {
        if (Session.Owner is not { } owner) return;
        if (!await Dialogs.Confirm(owner, Lang.F("Выйти из аккаунта в {0}? Чтобы снова работать, нужно будет войти через браузер.", a.Name), "ВЫЙТИ", true)) return;
        await Session.RunAsync(Lang.F("{0}: выйти", a.Name), async (_, _, cancel) => await AiKit.SignOutAsync(a, cancel));
    }

    public async Task RefreshAsync()
    {
        if (_reading) { _again = true; return; }
        _reading = true;
        try
        {
            do
            {
                _again = false;
                var states = await Task.Run(AiKit.States);
                Show(states);
            } while (_again);
        }
        catch (Exception ex) { Log.Warn(Lang.F("{0}: состояние не прочитано ({1})", "ai", ex.Message)); }
        finally { _reading = false; }
    }

    void Show(List<AiKit.AgentState> states)
    {
        var free = !Session.Busy;
        foreach (var row in _rows)
        {
            var st = states.First(x => x.Agent.Id == row.Agent.Id);
            var ink = !st.Installed ? "UpdateInk" : st.Newer == true ? "UpdateInk" : st.Newer == false ? "Run" : "CrumbInk";
            Ui.SetDot(row.Version.Dot, ink);
            row.Version.Text.Text = !st.Installed ? (st.Latest.Length > 0 ? Lang.F("не установлен · последняя {0}", st.Latest) : Lang.T("не установлен"))
                : st.Newer == true ? Lang.F("{0} → {1} — {2}", st.Version, st.Latest, st.Exe) : Lang.F("{0} — {1}", st.Version.Length > 0 ? st.Version : "?", st.Exe);
            Ui.SetDot(row.Signed.Dot, st.SignedIn == true ? "Run" : "CrumbInk");
            row.Signed.Text.Text = st.SignedIn switch
            {
                true => Lang.T("вход выполнен"),
                false => Lang.T("вход не выполнен"),
                null => Lang.T("не проверяется: вход хранится в диспетчере учётных данных Windows"),
            };
            Ui.SetLabel(row.Install, Lang.T(!st.Installed ? "УСТАНОВИТЬ" : st.Newer == true ? "ОБНОВИТЬ" : "УСТАНОВИТЬ"));
            row.Install.IsEnabled = free && (!st.Installed || st.Newer != false);
            row.SignIn.IsEnabled = free && st.Installed;
            row.SignOut.IsEnabled = free && st.Installed && st.SignedIn == true;
            row.Start.IsEnabled = st.Installed;
            row.Pick.IsEnabled = free;
        }
    }
}
