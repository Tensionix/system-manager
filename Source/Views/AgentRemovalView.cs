using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;
using Plan = AudionSystemManager.Kits.AgentRemoval.Plan;

namespace AudionSystemManager.Views;

internal sealed class AgentRemovalView : ScrollViewer
{
    readonly Func<Plan,Task> backup;
    readonly StackPanel body = Ui.VStack(10);
    bool checking;
    static string T(string ru,string en) => Lang.Code=="en" ? en : ru;
    static TextBlock Note(string s)
    {
        var label=Ui.Note(s);
        label.TextWrapping=TextWrapping.Wrap;
        return label;
    }

    internal AgentRemovalView(Func<Plan,Task> backup)
    {
        this.backup=backup;
        Content=body;
        body.Margin=new Thickness(16,12,18,14);
        body.IsHitTestVisible=DevShots.Dir==null;
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
        Session.BusyChanged+=()=>body.IsEnabled=!Session.Busy && !checking;
        Lang.Changed+=()=> { if(IsVisible) _=RefreshAsync(); };
    }

    internal async Task RefreshAsync()
    {
        if(checking) return;
        checking=true;
        body.Children.Clear();
        body.Children.Add(Note(T("Проверяю пакеты, подписи и данные профиля…","Checking packages, signatures and profile data…")));
        try
        {
            var plans=DevShots.Dir!=null ? Examples() : await Task.Run(()=>AgentRemoval.Audit());
            body.Children.Clear();
            body.Children.Add(Ui.HStack(12,Ui.Label(T("НАСТОЛЬНЫЕ ПРИЛОЖЕНИЯ","DESKTOP APPS")),
                Ui.Btn(T("ПРОВЕРИТЬ","CHECK"),()=>_=RefreshAsync(),"small")));
            body.Children.Add(Note(T("Для смены аккаунта сначала попробуй выйти. Nuke удаляет приложение и локальные данные текущего пользователя. Общие данные CLI остаются.",
                "To switch accounts, try signing out first. Nuke removes the app and current user's local data. Shared CLI data stays.")));
            var columns=new Columns { Breakpoint=630,Gutter=16 };
            foreach(var p in plans.Where(x=>x.Desktop))
            {
                var app=p.Confirmation;
                var del=Ui.Btn(T("УДАЛИТЬ","UNINSTALL"),()=>_=ReviewAsync(p,true),"small danger");
                del.IsEnabled=p.CanApply;
                var card=Ui.Card(p.Name,Ui.VStack(5,Note(app+" Desktop  ·  "+p.Method+"  "+p.Version+"  ·  "+p.Size),
                    Ui.Wrap(Ui.Btn(T("ПЛАН","PLAN"),()=>_=ReviewAsync(p,false),"small"),
                        Ui.Btn(T("СОХРАНИТЬ","BACK UP"),()=>_=backup(p),"small"),del)));
                Columns.SetRight(card,app=="Claude");
                columns.Children.Add(card);
            }
            body.Children.Add(columns);
            var rows=Ui.VStack(9);
            foreach(var group in plans.Where(x=>!x.Desktop).GroupBy(x=>x.Id)) rows.Children.Add(Row(group.ToArray()));
            body.Children.Add(Ui.Card(T("КОНСОЛЬНЫЕ АГЕНТЫ (CLI)","COMMAND-LINE AGENTS (CLI)"),rows));
            body.Children.Add(Note(T("PATH — активная копия. Встроенные и неподтверждённые установки доступны только для проверки.",
                "PATH marks the active copy. Bundled and unverified installations are read-only.")));
            Lang.Walk(body);
        }
        catch(Exception ex)
        {
            body.Children.Clear();
            body.Children.Add(Note(ex.Message));
            body.Children.Add(Ui.Btn(T("ПОВТОРИТЬ","RETRY"),()=>_=RefreshAsync(),"small"));
        }
        finally { checking=false; body.IsEnabled=!Session.Busy; }
    }

    Control Row(Plan[] plans)
    {
        Plan current=plans[0];
        var info=Note("");
        info.TextTrimming=TextTrimming.CharacterEllipsis;
        var line=new Grid { ColumnDefinitions=new ColumnDefinitions("*,Auto"),ColumnSpacing=8 };
        var actions=Ui.Wrap();
        var remove=Ui.Btn(T("УДАЛИТЬ CLI","UNINSTALL CLI"),()=>_=ReviewAsync(current,true),"small danger");
        actions.Children.Add(Ui.Btn(T("ПЛАН","PLAN"),()=>_=ReviewAsync(current,false),"small"));
        actions.Children.Add(remove);
        var heading=Ui.Wrap(Ui.Label(current.Name));
        var left=Ui.VStack(3,heading,info);
        ComboBox? select=null;
        void Update()
        {
            info.Text=plans.Length==1 ? current.ToString() : current.Exe;
            ToolTip.SetTip(info,current.Exe);
            remove.IsEnabled=current.CanApply;
        }
        if(plans.Length>1)
        {
            var choices=plans.Select((p,i)=>$"{i+1} · {(p.Active?"PATH · ":"")}{p.Method} {p.Version}").ToArray();
            select=new ComboBox { ItemsSource=choices, SelectedIndex=0, Margin=new Thickness(10,0,0,0),MaxWidth=315 };
            select.SelectionChanged+=(_,_)=> { if(select.SelectedIndex>=0) { current=plans[select.SelectedIndex]; Update(); } };
            heading.Children.Add(select);
        }
        if(current.Id=="claude")
        {
            var profile=new CheckBox {
                Content=Note(T("Удалить также профиль Claude Code","Also remove the Claude Code profile")),
                IsEnabled=plans.All(p=>p.Exe=="" || p.CanApply) && plans.Length==1 &&
                    (DevShots.Dir!=null || Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".claude")) || current.CanApply)
            };
            profile.IsCheckedChanged+=(_,_)=> {
                if(select is {} combo) {
                    combo.SelectedIndex=0;
                    combo.IsEnabled=profile.IsChecked!=true;
                }
                current=plans[0] with { Purge=profile.IsChecked==true };
                Update();
                remove.IsEnabled=current.CanApply || profile.IsChecked==true;
            };
            left.Children.Add(profile);
            actions.Children.Insert(0,Ui.Btn(T("ЭКСПОРТ","BACK UP"),()=>_=BackupClaude(),"small"));
        }
        Update();
        Grid.SetColumn(actions,1);
        line.Children.Add(left);
        line.Children.Add(actions);
        return line;
    }

    async Task BackupClaude()
    {
        try { await backup((await Task.Run(()=>AgentRemoval.Audit("claude",true))).First()); }
        catch(Exception e) { Session.Notify(e.Message,Level.Bad); }
    }

    async Task ReviewAsync(Plan shown,bool apply)
    {
        if(Session.Busy || checking || Session.Owner is not {} owner || DevShots.Dir!=null) return;
        body.IsEnabled=false;
        try
        {
            var plans=await Task.Run(()=>AgentRemoval.Audit(shown.Id,shown.Purge));
            var p=plans.FirstOrDefault(x=>x.Desktop || x.Exe==shown.Exe || (shown.Purge && plans.Count==1));
            if(p==null) { await RefreshAsync(); return; }
            if(!apply || !p.CanApply) { await Dialogs.Info(owner,AgentRemoval.Describe(p)); return; }
            if(!await ConfirmAsync(owner,p)) return;
            var text="";
            await Session.RunAsync(p.Name,async (_,stop,_)=>{
                stop(false);
                var result=await AgentRemoval.Apply(p.Id,p.Token,p.Confirmation,p.Purge,true);
                text=result.Text;
                if(!result.Ok) throw new IOException(T("Остались компоненты. Проверь отчёт.","Components remain. Review the report."));
            });
            if(text!="") await Dialogs.Info(owner,text);
            await RefreshAsync();
        }
        catch(Exception ex) { await Dialogs.Info(owner,ex.Message); }
        finally { body.IsEnabled=!Session.Busy; }
    }

    static async Task<bool> ConfirmAsync(Window owner,Plan p)
    {
        bool needsBackup=p.Desktop||p.Purge;
        var dialog=new Window { Title=p.Name,Width=630,SizeToContent=SizeToContent.Height,CanResize=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.CenterOwner };
        var typed=new TextBox { PlaceholderText=T("Введи название","Type the name")+"  ·  "+p.Confirmation };
        var choice=new ComboBox { IsVisible=needsBackup,PlaceholderText=T("Резервная копия","Backup"),
            ItemsSource=new[]{T("Копия проверена вне удаляемых папок","Backup verified outside the affected folders"),T("Продолжить без копии","Continue without a backup")},HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch };
        var submit=Ui.Btn(T("УДАЛИТЬ","UNINSTALL"),()=>dialog.Close(true),"danger");
        submit.IsEnabled=false;
        void Enable()=>submit.IsEnabled=typed.Text==p.Confirmation && (!needsBackup||choice.SelectedIndex>=0);
        typed.TextChanged+=(_,_)=>Enable();
        choice.SelectionChanged+=(_,_)=>Enable();
        var summary=new TextBox { Text=AgentRemoval.Describe(p),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,MaxHeight=255 };
        ScrollViewer.SetVerticalScrollBarVisibility(summary,ScrollBarVisibility.Auto);
        var content=Ui.VStack(10,summary,choice,Ui.Label(T("Для подтверждения введи","To confirm, type")+"  "+p.Confirmation),typed,
            Ui.Wrap(Ui.Btn(T("ОТМЕНА","CANCEL"),()=>dialog.Close(false)),submit));
        content.Margin=new Thickness(16);
        dialog.Content=content;
        return await dialog.ShowDialog<bool>(owner);
    }

    static List<Plan> Examples()
    {
        var demo=new List<Plan>();
        foreach(var n in new[]{"Codex","Claude"})
            demo.Add(new(n.ToLowerInvariant()+"-desktop",n+" Nuke","MSIX","1.0", "",false,null,[new(AgentRemoval.ActionKind.Package,n,"",450000000)]));
        foreach(var a in AiKit.Agents)
            demo.Add(new(a.Id,a.Id=="codex"?"Codex CLI":a.Id=="grok"?"Grok Build CLI":a.Name,"Native","1.0",@"C:\Users\Example\bin\"+a.ExeName,true,null,[new(AgentRemoval.ActionKind.Recycle,a.ExeName)]));
        demo.Add(new("codex","Codex CLI",T("Встроенная","Bundled"),"1.0",@"C:\Program Files\WindowsApps\Example\codex.exe",false,null,[new(AgentRemoval.ActionKind.Unknown,"codex.exe")]));
        return demo;
    }
}
