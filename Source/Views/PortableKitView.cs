using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

internal sealed class PortableKitView : ScrollViewer
{
    static string T(string ru,string en)=>Lang.Code=="en" ? en : ru;
    static TextBlock Line()=>new(){ TextWrapping=TextWrapping.Wrap,Classes={"body"} };
    static Grid Pair(Control left,Control right,string columns="*,Auto")
    {
        Grid.SetColumn(right,1);
        return new Grid{ColumnDefinitions=new(columns),ColumnSpacing=12,Children={left,right}};
    }
    readonly Dictionary<string,CheckBox> boxes=new();
    readonly TextBox folder=Ui.Field(),destination=Ui.Field(),engines=Ui.Field();
    readonly TextBlock summary=Line(),detail=Line();
    readonly CheckBox vision=new(){Content="Vision · llama.cpp / Strata",IsChecked=true},mtp=new(){Content="Gemma MTP / Glimmer DFlash 2"};
    readonly CheckBox smoke=new(){Content=T("Запустить каждый движок после сборки","Test each engine after packing"),IsChecked=true};
    readonly StackPanel form;
    readonly Button build,open;
    Window Owner=>(Window)TopLevel.GetTopLevel(this)!;
    PortableKit.Plan? plan;
    int revision;
    bool working;
    string? completed;

    Control Field(TextBox field,string label,bool output=false)
    {
        var pick=Ui.IconBtn("folder-open",async ()=>{
            if(await Dialogs.PickFolder(Owner,Lang.T(label)) is {} dir)
                field.Text=output ? Path.Combine(dir,"AI") : dir;
        },tip:label);
        field.TextChanged+=(_,_)=>Review();
        return Ui.VStack(3,Ui.Note(label),Pair(field,pick));
    }

    public PortableKitView()
    {
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
        var groups=Ui.VStack(6);
        var selector=new ModelGroups(groups,boxes);
        selector.Render(PortableKit.Catalog().Select(m=>new ModelGroups.Item(m.Id,m.Engine,m.Title,
            m.Files.Sum(f=>f.Bytes),m.Engine=="Strata" && m.Id.StartsWith("inkling-"))),
            null,false,_=>false,Review,engines:true);
        vision.IsCheckedChanged+=(_,_)=>Review();
        mtp.IsCheckedChanged+=(_,_)=>Review();
        smoke.IsCheckedChanged+=(_,_)=>Review();
        var extras=Ui.Wrap(vision,mtp);
        ToolTip.SetTip(smoke,T("Один локальный запрос на движок. Нужна свободная видеокарта. Комплект сохранится при ошибке.",
            "One local request per engine. Requires an idle GPU. The kit is kept if a test fails."));
        vision.Margin=new Thickness(0,0,20,0);
        engines.PlaceholderText="Авто · рядом с Models или в программе";
        destination.PlaceholderText="Новая папка, например D:\\Transfer\\AI";
        var paths=Ui.VStack(7,Pair(Field(folder,"Папка Models"),
            Field(engines,"Папка Portable с движками"),"*,*"),
            Field(destination,"Куда собрать · выбор родительской папки добавит AI",true));
        form=Ui.VStack(10,Ui.Card("01   ДВИЖКИ И МОДЕЛИ",Ui.VStack(7,groups,extras,smoke)),
            Ui.Card("02   ПАПКИ",paths));
        build=Ui.Btn("СОБРАТЬ",()=>_=Build(),"run",icon:"package-check");
        open=Ui.IconBtn("folder-open",()=>{if(completed!=null)Exec.Open(completed);},tip:"Открыть комплект");
        var refresh=Ui.IconBtn("refresh-cw",Review,tip:"Пересчитать");
        Content=Ui.VStack(10,form,Ui.Card("03   ПЛАН КОПИРОВАНИЯ",Ui.VStack(4,summary,detail),
            right:Ui.HStack(8,refresh,open,build)));
        ((Control)Content).Margin=new Thickness(16,12);
        Session.BusyChanged+=Buttons;
        Lang.Changed+=()=>{
            smoke.Content=T("Запустить каждый движок после сборки","Test each engine after packing");
            if(working)return;
            if(completed==null)Review();
            else summary.Text=T("Готово · SHA-256 проверен","Ready · SHA-256 verified");
        };
        Review();
    }

    public void Refresh()
    {
        if(string.IsNullOrWhiteSpace(folder.Text))folder.Text=Session.Settings.ModelPath(Environment.MachineName);
    }
    void Buttons()
    {
        form.IsEnabled=!working && !Session.Busy;
        build.IsEnabled=form.IsEnabled && plan?.Ready==true;
        open.IsVisible=completed!=null;
    }
    async void Review()
    {
        if(working)return;
        var now=++revision;
        plan=null;
        completed=null;
        Buttons();
        var ids=boxes.Where(x=>x.Value.IsChecked==true).Select(x=>x.Key).ToArray();
        vision.IsEnabled=ids.Any(id=>Glimmer.IsStrata(id) || id is "inkling-local" or "inkling-lora" or "gemma-local" or "qwen4-strata");
        mtp.IsEnabled=ids.Contains("gemma-local") || ids.Any(Glimmer.IsStrata);
        detail.Text=T("Только локальные файлы. Без профилей IDE и учётных записей.","Local files only. No IDE profiles or accounts.");
        summary.Text=T("Отметь модели. Нажатие на движок переключает всю группу.","Check models or click an engine to toggle its group.");
        if(ids.Length==0)return;
        var r=new PortableKit.Request(folder.Text?.Trim()??"",destination.Text?.Trim()??"",ids,
            vision.IsEnabled && vision.IsChecked==true,mtp.IsEnabled && mtp.IsChecked==true,engines.Text?.Trim(),smoke.IsChecked==true);
        try
        {
            var size=PortableKit.Selected(r).SelectMany(c=>c.Files).DistinctBy(x=>x.File).Sum(x=>x.Bytes);
            summary.Text=$"{T("Модели","Models")} · {ids.Length}   {size/1e9:0.##} GB   ·   "+T("Укажи папки","Choose folders");
            if(r.Folder=="" || r.Destination=="")return;
            await Task.Delay(320);
            if(now!=revision)return;
            var p=await Task.Run(()=>PortableKit.Inspect(r));
            if(now!=revision)return;
            plan=p;
            summary.Text=$"{T("Всего","Total")} {p.Bytes/1e9:0.##} GB   ·   {T("Свободно","Free")} {p.Free/1e9:0.##} GB   ·   {p.Models.Length} "+T("файлов моделей","model files");
            detail.Text=p.Missing.Length>0 ? T("Не хватает","Missing")+$" ({p.Missing.Length})\n"+string.Join("\n",p.Missing) :
                !p.Ready ? T("Недостаточно места.","Insufficient space.") :
                T("Независимая копия с проверкой SHA-256.","Independent copy with SHA-256 verification.");
            Buttons();
        }
        catch(Exception ex){if(now==revision)detail.Text=ex.Message;}
    }
    async Task Build()
    {
        if(working || Session.Busy || plan is not {Ready:true} p)return;
        var prompt=summary.Text+"\n"+string.Join(" · ",p.Engines)+"\n"+p.Request.Destination+"\n"+
            T("Создать новую папку с Dev Manager и выбранными файлами?","Create a new folder with Dev Manager and selected files?");
        if(!await Dialogs.Confirm(Owner,prompt,T("СОБРАТЬ","BUILD")) || p!=plan || Session.Busy)return;
        working=true;
        Buttons();
        try
        {
            PortableKit.Probe[] tests=[];
            var ok=await Session.RunAsync(T("КОМПЛЕКТ","KIT"),async (progress,stop,ct)=>tests=await PortableKit.Build(p,progress,ct));
            plan=null;
            if(ok)completed=p.Request.Destination;
            summary.Text=ok ? T("Готово · SHA-256 проверен","Ready · SHA-256 verified") : T("Сборка не завершена. Проверь журнал.","Build incomplete. Check the log.");
            detail.Text=ok ? Path.Combine(completed!,"Dev Manager.cmd") : "";
            if(ok && tests.Length>0){
                detail.Text+="\n"+string.Join(" · ",tests.Select(t=>t.Engine+" / "+t.Model+" — "+t.Status));
                if(tests.Any(t=>t.Status!="ok"))summary.Text=T("Копия проверена. Есть замечания к запуску.","Copy verified. Check engine tests.");
            }
        }
        finally {working=false; Buttons();}
    }
}
