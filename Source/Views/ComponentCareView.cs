using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

internal sealed class ComponentCareView : ScrollViewer
{
    static string T(string ru,string en)=>Lang.Code=="en"?en:ru;
    static TextBlock Line(string value)=>new(){Text=value,TextWrapping=TextWrapping.Wrap,Classes={"body"}};
    static string Folder=>Session.Settings.ModelPath(Environment.MachineName);
    static string Snapshot=>Path.Combine(Paths.State,"component-experiment.json");
    readonly StackPanel rows=Ui.VStack(10);
    readonly Action<string> go;
    bool working;
    public ComponentCareView(Action<string> navigate)
    {
        go=navigate;
        Content=rows;
        rows.Margin=new Thickness(16,12);
        Lang.Changed+=()=>{if(IsVisible)Refresh();};
        void RefreshIfIdle()=>Session.UI(()=>{if(IsVisible && !working && !Session.Busy)Refresh();});
        ComponentUpdates.Changed+=RefreshIfIdle;
        Versions.Changed+=RefreshIfIdle;
    }
    void Start(bool finish)
    {
        try
        {
            if(finish)
            {
                if(!AgentRecycle.Move(Snapshot))throw new IOException(Snapshot);
            }
            else
            {
                using var f=File.Open(Snapshot,FileMode.CreateNew);
                System.Text.Json.JsonSerializer.Serialize(f,new[]{Folder}.Concat(ComponentCare.List(Folder).Select(i=>i.Id)));
            }
        }
        catch(Exception ex){Log.Warn(ex.Message);}
        Refresh();
    }
    public void Refresh()
    {
        rows.Children.Clear();
        try
        {
            bool experiment=File.Exists(Snapshot);
            var prior=experiment?System.Text.Json.JsonSerializer.Deserialize<string[]>(File.ReadAllText(Snapshot))!:[];
            var inventory=ComponentAudit.List(Folder);
            var count=inventory.Count(row=>row.CanUpdate);
            var unknown=inventory.Count(row=>row.State=="unknown");
            var controls=Ui.Wrap(Ui.Btn(T("НАСТРОИТЬ","SET UP"),()=>go("local-agent"),"small"),
                Ui.Btn(T("ПРОВЕРИТЬ ВЕРСИИ","CHECK VERSIONS"),()=>_=Check(),"small"),
                Ui.Btn(T("ДВИЖКИ","ENGINES"),()=>go("strata-engines"),"small"),
                Ui.Btn(T("МОДЕЛИ","MODELS"),()=>go("strata-models"),"small"),
                Ui.Btn(experiment?T("ЗАВЕРШИТЬ НАБЛЮДЕНИЕ","END TRACKING"):T("НАЧАТЬ ЭКСПЕРИМЕНТ","START EXPERIMENT"),()=>Start(experiment),"small"));
            rows.Children.Add(Ui.Card(T("КОМПОНЕНТЫ","COMPONENTS"),Ui.VStack(6,controls,
                Line(T($"Доступно обновлений: {count}   ·   Версия не проверена: {unknown}   ·   Веса проверяются отдельно",
                       $"Updates available: {count}   ·   Unchecked: {unknown}   ·   Check model revisions separately")) ,
                Line(experiment?T("Отмечены новые компоненты в исходной папке. Завершение убирает только отметки.",
                    "New components in the original folder are marked. Ending only clears marks."):
                    T("Эксперимент отмечает новые переносные программы и веса. Системные приложения обслуживаются в IDE и Движках.",
                    "Track newly added portable apps and weights. Manage system apps under IDE and Engines.")),
                Ui.Note(Folder.Length>0?Folder:T("Укажи папку весов в разделе «Модели».","Choose the weights folder in Models.")))));
            foreach(var row in inventory)
            {
                var item=row.Item;
                bool model=item.Kind=="model";
                var version=row.State switch {
                    "update"=>item.Version+" → "+row.Latest,
                    "unknown"=>item.Version+T(" · Не проверено"," · Unchecked"),
                    _=>item.Version
                };
                string title=row.Name+"   "+version;
                if(item.Kind!="system" && experiment && prior.FirstOrDefault()==Folder && !prior.Contains(item.Id))title="＋ "+title;
                var remove=item.Kind=="system" ? Ui.Btn(T("УПРАВЛЕНИЕ","MANAGE"),()=>go(row.Page!),"small")
                    : Ui.Btn(T("В КОРЗИНУ","RECYCLE"),()=>_=Act(item,true),"small");
                remove.IsEnabled=item.Kind=="system" || row.CanRecycle;
                var update=Ui.Btn(model?T("ПРОВЕРИТЬ РЕВИЗИЮ","CHECK REVISION"):T("ОБНОВИТЬ","UPDATE"),()=>_=Act(item,false,row.Latest,row.Name),"small");
                update.IsEnabled=(model && item.Protection!="kit") || row.CanUpdate;
                var note=item.Protection switch {
                    "system"=>T("Удаление через установщик","Uninstall via installer"),
                    "kit"=>T("Защищено описью комплекта","Protected by kit manifest"),
                    "external"=>T("Нет записи установки","No installation record"),
                    _=>model?T("Новая ревизия сохраняется отдельно","New revisions stay separate"):T("Только программа","Application only")};
                var line=new Grid{ColumnDefinitions=new("Auto,*,Auto"),ColumnSpacing=12};
                var label=Line(row.Source+" · "+note);
                if(row.State is "update" or "current") Ui.Ink(label,row.State=="update"?"UpdateInk":"Run");
                Grid.SetColumn(label,1);Grid.SetColumn(update,2);
                line.Children.Add(remove);line.Children.Add(label);line.Children.Add(update);
                rows.Children.Add(Ui.Card(title,string.IsNullOrWhiteSpace(item.Path) ? line : Ui.VStack(7,Line(item.Path),line)));
            }
        }
        catch(Exception e){rows.Children.Add(Line(e.Message));}
        rows.IsEnabled=!working;
    }
    async Task Check()
    {
        if(working || Session.Busy)return;
        working=true;rows.IsEnabled=false;
        try
        {
            await Session.RunAsync(T("ВЕРСИИ","VERSIONS"),async (_,_,ct)=>{
                await ComponentAudit.Inspect(Folder,true,ct);
            });
        }
        finally{working=false;Refresh();}
    }
    async Task Act(ComponentCare.Item item,bool remove,string latest="",string name="")
    {
        if(working || Session.Busy)return;
        working=true;rows.IsEnabled=false;
        var owner=Session.Owner!;
        var folder=Folder;
        var id=item.Id;
        try
        {
            var check=T("ПРОВЕРКА","CHECK");
            if(remove)
            {
                var action=T("В КОРЗИНУ","RECYCLE");
                ComponentCare.Plan? plan=null;
                if(!await Session.RunAsync(check,(_,_,ct)=>Task.Run(()=>plan=ComponentCare.Review(id,folder,ct))))return;
                if(!await Dialogs.Confirm(owner,$"{item.Path}\n{plan!.Count} · {plan.Bytes:N0} B\nSHA-256 {plan.Digest[..12]}",action,true))return;
                await Session.RunAsync(action,(_,_,ct)=>Task.Run(()=>ComponentCare.Remove(id,folder,plan.Digest,ct)));
            }
            else if(item.Kind=="model")
            {
                ComponentCare.Revision? rev=null;
                if(!await Session.RunAsync(check,async (p,_,ct)=>{rev=await ComponentCare.UpdateModel(id,folder,null,p,ct);}))return;
                if(!rev!.Changed || File.Exists(rev.Path)){await Dialogs.Info(owner,"SHA-256 ✓\n"+rev.Path);return;}
                var download=T("СКАЧАТЬ","DOWNLOAD");
                if(!await Dialogs.Confirm(owner,$"{rev.Path}\n{rev.Remaining/1e9:N2} GB ↓\nSHA-256 {rev.Sha256}\n"+
                    T("Старая версия остаётся активной.","The old version stays active."),download))return;
                await Session.RunAsync(download,(p,_,ct)=>ComponentCare.UpdateModel(id,folder,rev.Digest,p,ct));
            }
            else
            {
                var v=new ComponentUpdates.Status(id,item.Version,latest);
                var action=T("ОБНОВИТЬ","UPDATE");
                if(!await Dialogs.Confirm(owner,name+"\n"+item.Path+"\n"+v.Text,action))return;
                await Session.RunAsync(action,(p,s,ct)=>ComponentUpdates.Upgrade(id,v.Latest,Session.Settings,p,s,ct));
            }
            await ComponentUpdates.Scan();
        }
        catch(Exception ex){await Dialogs.Info(owner,ex.Message);}
        finally{working=false;Refresh();}
    }
}
