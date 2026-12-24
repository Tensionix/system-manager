using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;
using static AudionSystemManager.Kits.WorkspacePlan;

namespace AudionSystemManager.Views;

internal sealed class LocalAgentView : ScrollViewer
{
    sealed record Choice(string Id,string Title) { public override string ToString()=>Title; }
    static string T(string ru,string en) => Lang.Code=="en" ? en : ru;
    static ComboBox Box() => new() { HorizontalAlignment=HorizontalAlignment.Stretch };
    static TextBlock Line() => new() { TextWrapping=TextWrapping.Wrap,Classes={"body"} };
    static Grid Pair(Control a,Control b,string columns="*,*")
    {
        Grid.SetColumn(b,1);
        return new Grid {ColumnDefinitions=new(columns),ColumnSpacing=12,Children={a,b}};
    }
    static string? Id(ComboBox box) => (box.SelectedItem as Choice)?.Id;
    readonly ComboBox gpu=Box(), models=Box(), clients=Box();
    readonly StackPanel packages=Ui.VStack(6);
    readonly ModelGroups groups;
    readonly Dictionary<string,CheckBox> checks=new();
    readonly ComboBox draft=new(){ItemsSource=new[]{"DFlash 2 · Auto","DFlash 2 · On","DFlash 2 · Off"},SelectedIndex=0,VerticalAlignment=VerticalAlignment.Bottom};
    readonly CheckBox vision=new(){Content="Vision", IsChecked=true,VerticalAlignment=VerticalAlignment.Bottom};
    readonly NumericUpDown port=new(){Minimum=1024,Maximum=65535,Value=8081,FormatString="0",Width=138};
    readonly ContextPicker context=new();
    readonly TextBox folder=Ui.Field();
    readonly TextBlock hardware=Line(),summary=Line(),notes=Line();
    readonly Button apply,open,profile,bb;
    readonly StackPanel options;
    readonly Func<LocalAgent.Request,Task> activate;
    Device[] devices=[];
    LocalAgent.Plan? plan;
    int changes;
    bool working,loaded,updating;
    LocalTask? taskDefaults;
    readonly ComboBox taskPicker;
    Window Owner => (Window)TopLevel.GetTopLevel(this)!;

    public LocalAgentView(Func<LocalAgent.Request,Task> activate)
    {
        this.activate=activate;
        groups=new(packages,checks);
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
        clients.ItemsSource=LocalAgent.Clients.Select(id=>new Choice(id,id switch {
            "native"=>T("Сам движок · без IDE","Engine only · no IDE"),
            "web"=>T("Чат Dev Manager","Dev Manager chat"),
            "pi"=>"Pi CLI", "bb-pi"=>"BB · Pi", "bb"=>"BB · Pi + Memory",
            "orca"=>"Orca · Pi", "t3code"=>"T3 Code · Pi",
            "orca-opencode"=>"Orca · OpenCode", "opencode"=>"OpenCode CLI",
            _=>throw new InvalidDataException(id)
        })).ToArray();
        clients.SelectedIndex=0;
        var scan=Ui.IconBtn("refresh-cw",()=>_=Scan(),"small","Обновить список устройств");
        var pick=Ui.IconBtn("folder-open",()=>_=Pick(),tip:"Папка моделей");
        var settings=Ui.Wrap(Ui.VStack(3,Ui.Note("Контекст"),context),Ui.VStack(3,Ui.Note("Порт"),port),vision,draft);
        foreach (var item in settings.Children) item.Margin=new Thickness(0,0,18,0);
        var portable=Ui.Btn("RTX 20–40",UsePortable,"small");
        ToolTip.SetTip(portable,T("Подобрать из папки моделей по свободной памяти. Ничего не устанавливает.",
            "Select existing models by available memory. Does not install anything."));
        taskPicker=TaskPicker.Create(ApplyTask,true);
        options=Ui.VStack(7,Pair(gpu,Ui.HStack(8,portable,scan),"*,Auto"),Pair(taskPicker,hardware,"Auto,*"),packages,
            Pair(Ui.VStack(4,Ui.Note(T("Запустить первой","Start first")),models),Ui.VStack(4,Ui.Note(T("Клиент","Client")),clients),"1.5*,*"),
            settings,Pair(Ui.Note("ПАПКА МОДЕЛЕЙ"),Pair(folder,pick,"*,Auto"),"Auto,*"));
        apply=Ui.Btn(T("ПОДГОТОВИТЬ","PREPARE"),()=>_=Prepare(),"run");
        open=Ui.Btn("СЕРВЕРЫ",()=>_=Open(),icon:"play");
        profile=Ui.Btn(T("ПРОФИЛЬ","PROFILE"),()=>{ if (plan?.ClientFolder is { } path) Exec.Open(path); },"small",icon:"folder-open");
        bb=BbControls.LaunchButton(()=>{
            if (plan is { Request.Client:"bb" or "bb-pi", ClientFolder: { } path } && BbLocal.Ready(path))
                Exec.Open(Path.Combine(path,"BB Local.cmd"));
        });
        var buttons=Ui.Wrap(apply,open,bb,profile);
        foreach(var b in buttons.Children)b.Margin=new Thickness(0,0,10,2);
        Content=Ui.VStack(10,Ui.Text("ЛОКАЛЬНЫЙ АГЕНТ","big"),
            Ui.Card(T("01   КОНФИГУРАЦИЯ","01   CONFIGURATION"),options),
            Ui.Card(T("02   ПЛАН УСТАНОВКИ","02   INSTALLATION PLAN"),Ui.VStack(8,summary,notes),right:buttons));
        ((Control)Content).Margin=new Thickness(16,12);
        gpu.SelectionChanged+=(_,_)=>Suggest();
        vision.IsCheckedChanged+=(_,_)=>Suggest(keepModel:true);
        models.SelectionChanged+=(_,_)=>Changed();
        clients.SelectionChanged+=(_,_)=>Changed();
        port.ValueChanged+=(_,_)=>Changed();
        context.Changed+=Changed;
        draft.SelectionChanged+=(_,_)=>Changed();
        folder.TextChanged+=(_,_)=>Changed();
        Session.BusyChanged+=Buttons;
        Buttons();
    }

    public void Refresh() { if (!loaded && !working) _=Scan(); }
    async Task Pick()
    {
        if (await Dialogs.PickFolder(Owner,Lang.T("Папка моделей")) is { } path) folder.Text=path;
    }
    async Task Scan()
    {
        if (working) return;
        working=updating=true;
        hardware.Text=T("Проверяю RTX и память…","Checking RTX and memory…");
        plan=null;
        ++changes;
        Buttons();
        try
        {
            var ram=LocalAgent.RamGiB;
            var found=await WorkspaceRuntime.Devices(default);
            if (!loaded) vision.IsChecked=found.Any(d=>LocalAgent.IsRtx(d) && LocalAgent.Recommend(d,ram,true).Reason is "blackwell" or "glimmer");
            devices=LocalAgent.Rank(found,ram,vision.IsChecked==true);
            if (string.IsNullOrWhiteSpace(folder.Text))
            {
                var path=Session.Settings.ModelPath(Environment.MachineName);
                if (DevShots.Dir!=null) path=Environment.GetEnvironmentVariable("AUDION_SHOT_MODELS") ?? path;
                try { folder.Text=path.Length>0 ? path : (await LocalAiStorage.SuggestAsync(default))?.Folder; }
                catch (IOException) { folder.Text=""; }
            }
            gpu.ItemsSource=devices.Select(d=>new Choice(d.Id,$"#{d.Index}  {d.Name}  ·  {d.Total/1024d:0.#} GiB VRAM  ·  {ram} GiB RAM")).ToArray();
            gpu.SelectedIndex=devices.Length>0 ? 0 : -1;
            loaded=true;
        }
        catch(Exception ex){summary.Text=ex.Message;return;}
        finally { working=updating=false; Buttons(); }
        Suggest();
    }

    void ApplyTask(LocalTask task)
    {
        var card=devices.FirstOrDefault(x=>x.Id==Id(gpu));
        if(task.Check(card,LocalAgent.RamGiB,Lang.Code=="en") is {} message)
        {
            hardware.Text=message;
            return;
        }
        var model=task.ModelFor(card!);
        if (!checks.ContainsKey(model)) return;
        updating=true;
        try
        {
            taskDefaults=task;
            vision.IsChecked=task.Vision;
            foreach(var pair in checks) pair.Value.IsChecked=pair.Key==model;
            groups.Show(model);
            Choices(model);
            context.Tokens=task.Context;
            draft.SelectedIndex=2;
            hardware.Text=$"{T("Свободно","Free")} {card!.Free/1024d:0.#} GiB VRAM · {LocalServer.Catalog.Single(m=>m.Id==model).Engine} · Web {task.Limit/1024}K · {task.Effort}";
        }
        finally { updating=false; Changed(); }
    }

    void UsePortable()
    {
        if (devices.FirstOrDefault(x=>x.Id==Id(gpu)) is not {} card) return;
        try
        {
            var r=LocalAgent.PortableProfile(folder.Text ?? "",card,Id(clients) ?? LocalAgent.DefaultClient);
            updating=true;
            taskDefaults=null;
            vision.IsChecked=r.Vision;
            foreach(var pair in checks) pair.Value.IsChecked=pair.Key==r.Model;
            groups.Show(r.Model);
            Choices(r.Model);
            context.Tokens=r.Context;
            hardware.Text=$"RTX 20–40 · {card.Free/1024d:0.#} GiB VRAM · {LocalResources.AvailableGiB()} GiB RAM · "+
                (Glimmer.Is(r.Model) ? Glimmer.Get(r.Model).Title : r.Model==LocalServer.QwenId ? "Strata · Qwen4" : "llama.cpp · Inkling");
        }
        catch(Exception ex) { hardware.Text=ex.Message; }
        finally { updating=false; Changed(); }
    }

    void Suggest(bool keepModel=false)
    {
        if (updating) return;
        if (devices.FirstOrDefault(x=>x.Id==Id(gpu)) is not { } card)
        {
            hardware.Text=T("RTX не обнаружена. Для CPU открой Local AI → Серверы → llama.cpp.",
                "No RTX detected. For CPU use Local AI → Servers → llama.cpp.");
            groups.Clear(); models.ItemsSource=null;
            Changed();
            return;
        }
        updating=true;
        if(!keepModel) taskDefaults=null;
        var images=vision.IsChecked==true;
        var advice=LocalAgent.Recommend(card,LocalAgent.RamGiB,images);
        var root=folder.Text ?? "";
        if (!keepModel && LocalAgent.IsKitFolder(root))
        {
            // A copied kit should not start by offering a second download based on the host GPU alone.
            bool Present(string part)=>File.Exists(Path.Combine(root,part));
            var existing=LocalAgent.PortableAdvice(card,LocalAgent.RamGiB,LocalResources.AvailableGiB(),Present);
            var usual=LocalServer.Catalog.FirstOrDefault(m=>m.Id==advice.Model);
            if (usual?.Engine!="Basalt" || !usual.Available(root))
            {
                if (Glimmer.Is(existing.Model) || existing.Model==LocalServer.QwenId && LocalAiKit.StrataTerminal!=null ||
                    existing.Model=="inkling-local" && LocalServer.LlamaExe!=null)
                {
                    advice=existing;
                    images=Glimmer.Is(existing.Model) ? (!Glimmer.IsStrata(existing.Model) || Present(Glimmer.Part("q8"))) : Present(existing.Model==LocalServer.QwenId ? LocalServer.QwenProjector : LocalServer.InkProjector);
                }
                else if (usual?.Available(root)!=true)
                    advice=new(null,DefaultContext,"kit-manual");
                else if (usual.Id=="inkling-local")
                    images=Present(LocalServer.InkProjector);
                vision.IsChecked=images;
            }
        }
        var previous=keepModel ? checks.Where(x=>x.Value.IsChecked==true).Select(x=>x.Key).ToArray() : [];
        var selected=keepModel ? Id(models) : advice.Model;
        var candidates=LocalServer.Catalog.Where(m=>!m.Vision && (m.Engine!="Basalt" || card.BasaltCompatible));
        groups.Render(candidates.Select(m=>new ModelGroups.Item(m.Id,m.Engine,m.Title,
            LocalAgent.Files(new(m,"",card,DefaultContext,8081)).Sum(f=>f.Asset.Bytes),!m.SupportsVision)),
            selected,keepModel,id=>keepModel ? previous.Contains(id) : id==advice.Model,()=>Choices(Id(models)));
        Choices(selected);
        if (!keepModel) context.Tokens=advice.Context;
        hardware.Text=$"{T("Свободно","Free")} {card.Free/1024d:0.#} GiB VRAM · "+(advice.Reason switch {
            "glimmer"=>Glimmer.Get(advice.Model!).Engine+" · "+Glimmer.Get(advice.Model!).Title,
            "qwen-strata" => T("Из комплекта · Strata · Qwen4","From kit · Strata · Qwen4"),
            "llama" => T("Из комплекта · llama.cpp · Inkling","From kit · llama.cpp · Inkling"),
            "kit-manual" => T("Проверь память и выбери модель из комплекта.","Check memory and select a model from the kit."),
            "blackwell" => T("Blackwell · рекомендуется Basalt с выгрузкой части весов в RAM","Blackwell · recommended Basalt with RAM offload"),
            "strata" => T("Для текста рекомендуется Strata · IQ3_S","Recommended for text · Strata IQ3_S"),
            "vision" => T("Для изображений в llama.cpp нужен mmproj","Images in llama.cpp require mmproj"),
            "offload" => T("llama.cpp · часть весов в RAM","llama.cpp · partial RAM offload"),
            _ => T("Мало памяти. Закрой другие модели и обнови список.","Low memory. Close other models and refresh.")});
        updating=false;
        Changed();
    }

    void Choices(string? selected)
    {
        var list=LocalServer.Catalog.Where(m=>checks.TryGetValue(m.Id,out var b) && b.IsChecked==true)
            .Select(m=>new Choice(m.Id,m.Engine+" · "+m.Title)).ToArray();
        draft.IsVisible=list.Any(x=>Glimmer.Is(x.Id));
        vision.IsEnabled=list.Any(x=>LocalServer.Catalog.Any(m=>m.Id==x.Id && m.SupportsVision));
        models.ItemsSource=list;
        models.SelectedItem=list.FirstOrDefault(x=>x.Id==selected) ?? list.FirstOrDefault();
        Changed();
    }

    void Buttons()
    {
        options.IsEnabled=!working && !Session.Busy;
        apply.IsEnabled=options.IsEnabled && plan!=null;
        open.IsEnabled=options.IsEnabled && plan is {Install.Length:0} && plan.Files.All(f=>File.Exists(Path.Combine(plan.Request.Folder,f.Asset.File)))
            && (plan.ClientFolder==null || (LocalAgent.IsBb(plan.Request.Client) ? BbLocal.Ready(plan.ClientFolder) :
                File.Exists(Path.Combine(plan.ClientFolder,LocalAgent.Pi(plan.Request.Client) ? "pi.cmd" : "opencode.json"))));
        profile.IsVisible=open.IsEnabled && plan?.ClientFolder!=null;
        bb.IsVisible=LocalAgent.IsBb(Id(clients));
        bb.IsEnabled=profile.IsVisible;
    }

    async void Changed()
    {
        if (updating || working) return;
        TaskPicker.Caption(taskPicker,taskDefaults);
        int n=++changes;
        plan=null;
        Buttons();
        notes.Text="";
        summary.Text=T("Выбери RTX, модель и папку данных.","Select RTX, model and data folder.");
        if (Id(gpu) is not {} device || Id(models) is not {} model || Id(clients) is not {} client ||
            string.IsNullOrWhiteSpace(folder.Text) || port.Value==null) return;
        try
        {
            var extra=checks.Where(x=>x.Value.IsChecked==true && x.Key!=model).Select(x=>x.Key).ToArray();
            var hasTextOnly=LocalServer.Catalog.Any(x=>!x.SupportsVision && (x.Id==model || extra.Contains(x.Id)));
            var r=new LocalAgent.Request(model,device,folder.Text,client,vision.IsChecked==true && vision.IsEnabled,context.Tokens,(int)port.Value,extra,draft.IsVisible ? draft.SelectedIndex switch {1=>true,2=>false,_=>(bool?)null} : null);
            if (taskDefaults is {} task)
            {
                var card=devices.Single(d=>d.Id==device);
                if (model==task.ModelFor(card) && r.Context==task.Context && r.Vision==task.Vision && r.DFlash!=true)
                    r=r with {WebDefaults=task.Chat};
                else
                {
                    taskDefaults=null;
                    TaskPicker.Caption(taskPicker);
                    hardware.Text=$"{T("Свободно","Free")} {card.Free/1024d:0.#} GiB VRAM";
                }
            }
            await Task.Delay(180);
            if (n!=changes) return;
            var p=await LocalAgent.Inspect(r,Session.Settings,default);
            if (n!=changes) return;
            plan=p;
            var pendingBb=LocalAgent.IsBb(client) && !BbLocal.Ready(p.ClientFolder!);
            summary.Text=(p.Install.Length>0 ? string.Join(" → ",p.Install) :
                pendingBb ? T("Подготовить профиль BB","Prepare BB profile") : T("Компоненты на месте","Components installed"))+
                $"   ·   {T("Скачать веса","Weights to download")} {p.DownloadBytes/1e9:0.##} GB\n"+
                T($"Модели · {1+extra.Length}    Файлы · {p.Files.Length}    Всего · {p.Files.Sum(f=>f.Asset.Bytes)/1e9:0.##} GB",
                  $"Models · {1+extra.Length}    Files · {p.Files.Length}    Total · {p.Files.Sum(f=>f.Asset.Bytes)/1e9:0.##} GB")+
                (hasTextOnly ? T("    Strata Inkling · только текст","    Strata Inkling · text only") : "");
            notes.Text=client switch {
                "native"=>T("Только движок и выбранные файлы. На вкладке «Серверы» можно проверить запуск и открыть штатный интерфейс.",
                    "Engine and selected files only. Use Servers to test and open the engine interface."),
                "bb-pi"=>T("Только профиль Pi и BB Local.cmd. Плагины, общие настройки и BB Connect остаются без изменений. При необходимости включи Pi в BB.",
                    "Only the Pi profile and BB Local.cmd. Plugins, shared settings and BB Connect stay unchanged. Enable Pi in BB if needed."),
                "pi"=>T("Из рабочей папки вызови ","From your working folder run ")+Path.Combine(p.ClientFolder!,"pi.cmd"),
                "bb"=>T("BB · Pi + Memory + Memory Explorer. После подготовки запускай через BB LOCAL.",
                    "BB · Pi + Memory + Memory Explorer. After setup, reopen with BB LOCAL."),
                "web"=>T("Локальный чат без IDE. Запуск на вкладке «Серверы».","Local chat without an IDE. Start under Servers."),
                "orca" or "t3code"=>T("В настройках Pi укажи команду ","Set the Pi command to ")+Path.Combine(p.ClientFolder!,"pi.cmd"),
                _=>T("Открой папку профиля как проект OpenCode · ","Open this folder as an OpenCode project · ")+p.ClientFolder };
            Buttons();
        }
        catch (Exception ex) { if(n==changes)summary.Text=ex.Message; }
    }

    async Task Prepare()
    {
        if (plan is not { } p || working || Session.Busy) return;
        var manifest=string.Join("\n",p.Files.Select(x=>$"{x.Asset.File} · {x.Asset.Bytes/1e9:0.###} GB"));
        if (!await Dialogs.Confirm(Owner,summary.Text+"\n"+manifest+"\n"+p.Request.Folder+"\n"+notes.Text+
            (p.Request.Client=="bb" ? T("\nЗакрой BB перед настройкой. Мастер откроет BB и включит Pi и Memory. Memory Explorer от d-asensio получит полные права пользователя. Во всём BB отключатся ИИ для заголовков, сообщений коммитов и голоса.",
                "\nClose BB first. Setup opens BB and enables Pi and Memory. Memory Explorer by d-asensio runs with full user privileges. AI titles, commit messages and voice will be disabled across BB.") : "")+
            T("\nОбъём установщиков считается отдельно. Проверить SHA-256 и подготовить?","\nInstaller sizes are extra. Verify SHA-256 and prepare?"),
            T("ПОДГОТОВИТЬ","PREPARE")) || p!=plan) return;
        working=true;
        Buttons();
        try
        {
            if (await Session.RunAsync("ЛОКАЛЬНЫЙ АГЕНТ",(progress,stop,ct)=>LocalAgent.Prepare(p,Session.Settings,progress,stop,ct)))
            {
                plan=await LocalAgent.Inspect(p.Request,Session.Settings,default);
                summary.Text=plan.Install.Length==0 ? T("Готово · SHA-256 проверен. Открой «Серверы» и нажми «Запустить».",
                    "Ready · SHA-256 verified. Open Servers and select Start.") : T("Проверь установку · ","Check installation · ")+string.Join(", ",plan.Install);
            }
            else {plan=null;summary.Text=T("Проверь журнал и обнови список.","Check the log and refresh.");}
        }
        catch(Exception e){plan=null;summary.Text=e.Message;}
        finally { working=false; Buttons(); }
    }

    async Task Open()
    {
        if (plan==null) return;
        try { await activate(plan.Request); }
        catch(Exception e){summary.Text=e.Message;}
    }
}
