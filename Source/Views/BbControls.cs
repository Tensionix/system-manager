using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

internal static class BbControls
{
    static string T(string ru,string en)=>Lang.Code=="en" ? en : ru;
    static Window Owner=>Session.Owner!;
    internal static Button LaunchButton(Action click)
    {
        var b=Ui.Btn("BB LOCAL",click,"small");
        b.Content=Ui.HStack(7,ProductMarks.Icon("bb"),Ui.Label("BB LOCAL"));
        return b;
    }

    static async Task<string?> Pick()
    {
        var path=await Dialogs.PickFile(Owner,T("Выбери BB Local.cmd","Choose BB Local.cmd"),"BB Local","BB Local.cmd","*.cmd");
        if (path==null) return null;
        if (!BbLocal.ValidLauncher(path))
        {
            await Dialogs.Info(Owner,T("Выбери BB Local.cmd с профилем Pi и bin\\pi.cmd.","Select BB Local.cmd with a Pi profile and bin\\pi.cmd."));
            return null;
        }
        Session.Settings.SetFolder(BbLocal.LauncherKey,Path.GetDirectoryName(path));
        Session.Changed();
        return path;
    }

    internal static Control Launcher(Func<string> models)
    {
        async Task Open()
        {
            var script=BbLocal.Locate(Session.Settings,models()) ?? await Pick();
            if (script==null) return;
            if (BbLocal.Active)
            {
                await Dialogs.Info(Owner,T("BB уже открыт. Чтобы сменить профиль, полностью выйди из BB и нажми BB LOCAL снова.",
                    "BB is running. To switch profiles, quit BB and click BB LOCAL again.")+"\n"+script);
                return;
            }
            if (!BbLocal.Installed || LocalAgent.Node==null)
            {
                await Dialogs.Info(Owner,T("Подготовь BB и Pi в «Сценарии → Локальный агент».","Prepare BB and Pi in Scenarios → Local Agent."));
                return;
            }
            if (!BbLocal.ValidLauncher(script)) return;
            if (!string.Equals(Session.Settings.Folder(BbLocal.LauncherKey,""),Path.GetDirectoryName(script),StringComparison.OrdinalIgnoreCase))
            {
                if (!await Dialogs.Confirm(Owner,T("Запустить этот локальный профиль BB и запомнить его на этом ПК?",
                    "Run this local BB profile and remember it on this PC?")+"\n"+script,T("ЗАПУСТИТЬ","START"))) return;
                Session.Settings.SetFolder(BbLocal.LauncherKey,Path.GetDirectoryName(script));
            }
            Exec.Open(script);
        }
        var launch=LaunchButton(()=>_=Open());
        var choose=Ui.IconBtn("folder-open",()=>_=Pick(),"small",T("Выбрать другой BB Local.cmd","Select another BB Local.cmd"));
        launch.PointerEntered+=(_,_)=>ToolTip.SetTip(launch,BbLocal.Locate(Session.Settings,models()) ??
            T("Выбрать BB Local.cmd","Select BB Local.cmd"));
        return Ui.HStack(4,launch,choose);
    }

    internal static Control Browser()
    {
        var state=Ui.Note("");
        state.TextWrapping=TextWrapping.Wrap;
        var install=Ui.Btn(T("УСТАНОВИТЬ","INSTALL"),()=>{},"run",icon:"download");
        var check=Ui.Btn(T("ТЕСТ В ФОНЕ","HEADLESS"),()=>{},"small",icon:"play");
        var remove=Ui.Btn(T("УДАЛИТЬ","REMOVE"),()=>{},"small danger",icon:"trash");
        var visible=Ui.Btn(T("ТЕСТ В ОКНЕ","TEST WINDOW"),()=>{},"small",icon:"play");
        var card=Ui.Card("CHROMIUM · PI",state,right:Ui.HStack(8,install,check,visible,remove));
        BbBrowser.Plan? current=null;
        string? tested=null, testedProfile=null;
        void Refresh()
        {
            var models=BbBrowser.Models(Session.Settings);
            var launcher=BbLocal.Locate(Session.Settings,models);
            current=null;
            try
            {
                if (launcher!=null && models.Length!=0) current=BbBrowser.Inspect(models,launcher);
                if (testedProfile!=current?.Extension) tested=null;
                state.Text=current?.Installed==true ? tested ?? T("Попроси Pi открыть сайт в фоне или в окне. Вкладки и формы сохраняются до закрытия сеанса.",
                    "Ask Pi to open a site in headless or visible mode. Tabs and forms stay in the session.") :
                    T("Playwright · сеансы в фоне и в окне. Отдельно от личного Chrome и Browser Automation.",
                      "Playwright · open pages, click and take Vision screenshots separately from Chrome and Browser Automation.");
                ToolTip.SetTip(state,current?.Extension??"BB Local.cmd");
            }
            catch(Exception e){ state.Text=e.Message; }
            install.IsEnabled=!Session.Busy;
            check.IsEnabled=visible.IsEnabled=!Session.Busy && current?.Installed==true;
            remove.IsEnabled=!Session.Busy && (current?.Installed==true || current?.Upgrade==true);
            Ui.SetLabel(install,current?.Upgrade==true ? T("ОБНОВИТЬ","UPDATE") : current?.Installed==true ? T("ВОССТАНОВИТЬ","REPAIR") : T("УСТАНОВИТЬ","INSTALL"));
        }
        async Task Run(bool download,bool window=false)
        {
            try
            {
                var models=BbBrowser.Models(Session.Settings);
                var launcher=BbLocal.Locate(Session.Settings,models) ?? await Pick();
                if (launcher==null) return;
                if (models.Length==0)
                {
                    if (await Dialogs.PickFolder(Owner,T("Папка моделей","Models folder")) is not {} choice) return;
                    models=LocalAiStorage.ModelDirectory(choice);
                }
                var plan=BbBrowser.Inspect(models,launcher);
                if (download && !await Dialogs.Confirm(Owner,
                    T("Установить Chromium для фоновой работы и работы в окне? Подключить инструмент audion_browser к Pi? Агент сможет открывать сайты, нажимать кнопки и получать снимки. Используется отдельный временный профиль.",
                      "Install headless and visible Chromium and add audion_browser to Pi? The agent can open sites, click and take screenshots in a new temporary profile.")+
                    "\n\nPlaywright "+BbBrowser.Version+"\n"+plan.Runtime+"\n"+plan.Launcher,T("ПРОДОЛЖИТЬ","CONTINUE"))) return;
                tested=null;
                testedProfile=plan.Extension;
                var ok=await Session.RunAsync("Chromium",async (_,_,ct)=>{
                    var result=await BbBrowser.Run(plan,download,ct,window);
                    tested=(window?"Visible · ":"Headless · ")+"Chromium "+result.Chromium+" · Playwright "+result.Playwright+
                        (download ? T(" · открой новый чат Pi"," · open a new Pi chat") : T(" · клик проверен"," · click verified"));
                    Log.Ok(tested);
                });
                if(ok && download && string.IsNullOrEmpty(BbBrowser.Models(Session.Settings)))
                    LocalAiStorage.Remember(Session.Settings,models);
                Refresh();
                if (!ok) state.Text=T("Проверка не пройдена. Подробности в журнале.","Check failed. See the log.");
            }
            catch(Exception ex){state.Text=ex.Message;}
        }
        async Task Remove()
        {
            if (current==null || Session.Busy) return;
            try
            {
                var profile=current;
                var models=BbBrowser.Models(Session.Settings);
                var plan=await Task.Run(()=>BbBrowser.RemovalPlan(models,profile.Launcher));
                var text=plan.Shared ?
                    T("Переместить расширение выбранного Pi в Корзину? Общий Chromium остаётся для других профилей.",
                      "Recycle the selected Pi extension? Other profiles keep the shared browser.") :
                    T("Переместить Chromium, Playwright и расширение Pi в Корзину? Модели, чаты и личный Chrome сохранятся.",
                      "Recycle Chromium, Playwright and the Pi extension? Models, chats and personal Chrome stay in place.");
                if(!await Dialogs.Confirm(Owner,text+"\n\n"+plan.Extension+(plan.Shared?"":"\n"+plan.Runtime),T("УДАЛИТЬ","REMOVE"),true)) return;
                await Session.RunAsync("Chromium",(_,stop,ct)=>{
                    ct.ThrowIfCancellationRequested();
                    stop(false);
                    BbBrowser.Remove(plan);
                    Log.Ok(plan.Extension);
                    return Task.CompletedTask;
                });
                tested=null;
                Refresh();
            }
            catch(Exception e){await Dialogs.Info(Owner,e.Message);}
        }
        remove.Click+=(_,_)=>_=Remove();
        install.Click+=(_,_)=>_=Run(true);
        check.Click+=(_,_)=>_=Run(false);
        visible.Click+=(_,_)=>_=Run(false,true);
        Session.BusyChanged+=Refresh;
        Session.Refresh+=Refresh;
        card.AttachedToVisualTree+=(_,_)=>Refresh();
        Refresh();
        return card;
    }

    internal static Control Recommendations()
    {
        var rows=Ui.VStack(5);
        var note=Ui.Note("");
        var buttons=new Dictionary<string,Button>();
        var badges=new Dictionary<string,TextBlock>();
        bool loading=false;
        var check=Ui.Btn(T("ПРОВЕРИТЬ","CHECK"),()=>{},"small",icon:"refresh-cw");
        check.Click+=(_,_)=>_=Refresh();
        foreach (var item in BbPlugins.Catalog)
        {
            if (rows.Children.Count>0) rows.Children.Add(Ui.Rule());
            var row=new Grid{ColumnDefinitions=new("190,*,Auto,Auto"),ColumnSpacing=9};
            var title=Ui.Text(item.Name,"body");
            var description=Ui.Note(T(item.Ru,item.En));
            description.TextWrapping=TextWrapping.Wrap;
            var site=Ui.IconBtn("external-link",()=>Exec.Open(item.Url),"small",item.Url);
            var button=Ui.Btn("…",()=>_=Apply(item),"small");
            button.MinWidth=145;
            button.IsEnabled=false;
            buttons.Add(item.Id,button);
            var badge=Ui.Text("","body");
            badge.HorizontalAlignment=HorizontalAlignment.Center;
            Ui.Ink(badge,"Run");
            badges.Add(item.Id,badge);
            var cell=new Grid{MinWidth=145};
            cell.Children.Add(button);
            cell.Children.Add(badge);
            Control[] cells=[title,description,site,cell];
            for (int i=0;i<cells.Length;i++)
            {
                cells[i].VerticalAlignment=VerticalAlignment.Center;
                Grid.SetColumn(cells[i],i);
                row.Children.Add(cells[i]);
            }
            rows.Children.Add(row);
        }
        async Task Refresh()
        {
            if (loading) return;
            loading=true;
            check.IsEnabled=false;
            foreach(var badge in badges.Values) badge.IsVisible=false;
            foreach(var button in buttons.Values) { button.IsVisible=true;button.IsEnabled=false;Ui.SetLabel(button,"…"); }
            try
            {
                foreach(var state in await BbPlugins.List(default))
                {
                    var b=buttons[state.Id];
                    var action=state.Status switch {
                        "running"=>T("АКТИВЕН","ACTIVE")+" "+state.Version,
                        "conflict"=>T("ИСТОЧНИК?","SOURCE?"),
                        "disabled"=>T("ВКЛЮЧИТЬ","ENABLE"),
                        "missing"=>T("УСТАНОВИТЬ","INSTALL"),
                        _=>T("ПРОВЕРИТЬ","CHECK")};
                    if(state.Id=="connect") action=T("О CONNECT","ABOUT CONNECT");
                    if(state.Status=="running" && state.Id!="connect")
                    {
                        b.IsVisible=false;
                        var badge=badges[state.Id];
                        badge.Text=state.Id=="browser-automation" && state.Version=="0.1.1" ?
                            T("НЕТ WIN · 0.1.1","NO WIN · 0.1.1") : "✓ "+state.Version;
                        Ui.Ink(badge,state.Id=="browser-automation" && state.Version=="0.1.1" ? "SeaInk" : "Run");
                        badge.IsVisible=true;
                    }
                    Ui.SetLabel(b,action);
                    b.IsEnabled=state.Id=="connect" || state.Status is "missing" or "disabled";
                }
                note.Text=T("Первые четыре плагина созданы сообществом и работают с правами пользователя.",
                    "The first four plugins are community code running with your user privileges.");
            }
            catch(Exception)
            {
                note.Text=T("Запусти BB Local и нажми «Проверить». Для управления нужен Node.js.",
                    "Start BB Local and select Check. Node.js is required.");
                foreach (var button in buttons.Values) Ui.SetLabel(button,"—");
            }
            finally { loading=false; check.IsEnabled=true; }
        }
        async Task Apply(BbPlugins.Entry item)
        {
            if (!item.Installable) { Exec.Open(item.Url);return; }
            var warning=item.Repo!=null ? T("Плагин сообщества получит полные права пользователя.","Community code runs with full user privileges.") :
                T("Версия 0.1.1 не поддерживает автоматизацию на Windows.","Version 0.1.1 does not support automation on Windows.");
            if (!await Dialogs.Confirm(Owner,item.Name+"\n"+T(item.Ru,item.En)+"\n"+(item.Repo??item.Source)+"\n"+warning,
                T("УСТАНОВИТЬ / ВКЛЮЧИТЬ","INSTALL / ENABLE"))) return;
            rows.IsEnabled=check.IsEnabled=false;
            try
            {
                await Session.RunAsync("BB · "+item.Name,async (_,_,ct)=>{
                    var state=await BbPlugins.Install(item.Id,ct);
                    Log.Ok(item.Name+" · "+state.Version);
                });
            }
            finally { rows.IsEnabled=true; await Refresh(); }
        }
        var card=Ui.Card(T("РЕКОМЕНДУЕМЫЕ ПЛАГИНЫ","RECOMMENDED PLUGINS"),Ui.VStack(8,rows,note),
            right:Ui.HStack(8,Launcher(()=>BbBrowser.Models(Session.Settings)),check));
        card.AttachedToVisualTree+=(_,_)=>_=Refresh();
        return card;
    }
}
