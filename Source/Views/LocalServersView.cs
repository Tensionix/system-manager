using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;
using static AudionSystemManager.Kits.WorkspacePlan;

namespace AudionSystemManager.Views;

internal sealed class LocalServersView : Grid
{
    sealed record CardChoice(Device Device)
    {
        public override string ToString() => Device.Id == "cpu" ? "CPU" :
            $"#{Device.Index}  {Device.Name.Replace("NVIDIA GeForce ", "")} · {Device.Total / 1024d:0.#} GiB";
    }

    static string T(string ru, string en) => Lang.Code == "en" ? en : ru;
    static Grid Row(string columns, params Control[] children)
    {
        var row = new Grid { ColumnDefinitions = new(columns), ColumnSpacing = 10 };
        for (int i = 0; i < children.Length; ++i)
        {
            Grid.SetColumn(children[i],i);
            row.Children.Add(children[i]);
        }
        return row;
    }
    readonly TextBlock freeLabel=Ui.Note(""),diskLabel=Ui.Text("","body"),ramLabel=Ui.Text("","body"),gpuLabel=Ui.Text("","body");
    readonly DispatcherTimer resourceTimer=new(){Interval=TimeSpan.FromSeconds(1)};
    readonly System.Diagnostics.Stopwatch launchTime=new();
    LocalAiStorage.Volume[] drives=[];
    bool readingGpu, loadingDrives;
    DateTime nextGpu;
    string gpuReading="—", measuredId="";
    bool initialSelection=true;
    readonly Dictionary<string,ToggleButton> tabs = new();
    readonly ComboBox models = new() { HorizontalAlignment=HorizontalAlignment.Stretch };
    readonly ComboBox devices = new() { HorizontalAlignment=HorizontalAlignment.Stretch };
    readonly ContextPicker context = new();
    readonly NumericUpDown port = new() { Minimum=1024, Maximum=65535, Value=8081, FormatString="0", Width=145 };
    readonly ComboBox output = new() { Width=110 }, effort = new() { Width=140 }, budget = new() { Width=170 };
    readonly CheckBox json = new() { Content="JSON", VerticalAlignment=VerticalAlignment.Bottom };
    readonly Button chatButton, benchmark, saveReport, saveProfile,saveExcel,runTests;
    readonly ComboBox suite=new(){Width=175},testLimit=new(){Width=92};
    readonly CheckBox retryTest=new(){IsChecked=true};
    readonly List<LocalBenchmark.Report> history=[];
    readonly StackPanel benchPanel;
    readonly StackPanel attempts=Ui.VStack(3);
    readonly TextBlock testNote=Ui.Note("");
    readonly Expander attemptList=new();
    readonly TextBlock scores=Ui.Note("");
    LocalBenchmark.Report? result;
    readonly StackPanel generation;
    readonly ToggleButton tune;
    readonly ComboBox taskPicker;
    ChatGeneration.Capabilities? capabilities;
    (string Id, int Context, bool Images, string Language)? generationKey;
    int[] budgetValues = [];
    readonly TextBox folder = Ui.Field();
    readonly CheckBox pleSsd = new() { Content=T("PLE с SSD","PLE from SSD"), VerticalAlignment=VerticalAlignment.Bottom };
    readonly CheckBox dflash = new() { Content="DFlash 2" };
    readonly ComboBox draftMode=new(){ItemsSource=new[]{"DFlash 2 · Auto","DFlash 2 · On","DFlash 2 · Off"},SelectedIndex=0,VerticalAlignment=VerticalAlignment.Bottom};
    readonly ComboBox projectorType=new(){ItemsSource=new[]{"Q8_0","BF16"},SelectedIndex=0,VerticalAlignment=VerticalAlignment.Bottom};
    readonly ComboBox tower=new(){ItemsSource=new[]{"CPU","GPU"},SelectedIndex=0,VerticalAlignment=VerticalAlignment.Bottom};
    readonly CheckBox vision = new() { Content="Vision" };
    readonly CheckBox managerChat = new() { Content=T("Чат Dev Manager","Dev Manager chat") };
    readonly CheckBox automatic = new() { Content="Открыть Web после запуска", IsChecked=true };
    readonly TextBlock state = Ui.Text("","body"), details = Ui.Note(""), info = Ui.Text("","body");
    readonly Button start, stop, web, native, export, copyApi, copyId, refresh;
    readonly StackPanel options;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly TextBlock decode = Ui.Text("—"), prefill = Ui.Text("—"), vram = Ui.Text("—"),
        utilization = Ui.Text("—"), temperature = Ui.Text("—");
    readonly TextBlock decodeLabel = Ui.Note("DECODE"), prefillLabel = Ui.Note("PREFILL");
    readonly Grid metrics;
    CancellationTokenSource? sampling;
    BasaltMetrics? sample;
    bool unavailable;
    Device[] cards = [];
    string engine = "", saved = "", error = "";
    bool scanning, closing;
    LocalServer? current;
    Task? transition;
    Window Owner => (Window)TopLevel.GetTopLevel(this)!;
    Device? SelectedDevice => (devices.SelectedItem as CardChoice)?.Device;
    LocalServer.Model? SelectedModel => models.SelectedItem as LocalServer.Model;
    string Folder => folder.Text?.Trim().Trim('"') ?? "";

    public LocalServersView(Action<string> go)
    {
        GlimmerLabels.Models(models);
        RowDefinitions = new("*,Auto");
        foreach (var (name,logo) in new[] { ("Basalt","basalt"), ("llama.cpp","llama"), ("Strata","strata") })
        {
            var tab = Ui.Chip(name);
            tab.MinHeight=36;
            tab.Content = Ui.HStack(8,ProductMarks.Icon(logo),VersionIndicator.Indicator(logo,true),Ui.Label(name));
            tab.HorizontalAlignment = HorizontalAlignment.Stretch;
            tab.HorizontalContentAlignment = HorizontalAlignment.Center;
            tab.Click += (_,_) => SelectEngine(name);
            tabs.Add(name,tab);
        }
        start = Ui.Btn("ЗАПУСТИТЬ", () => Begin(true), "run", icon:"play");
        stop = Ui.Btn("ОСТАНОВИТЬ", () => Begin(false));
        web = Ui.Btn("WEB", () => Open(true), icon:"external-link");
        chatButton = Ui.Btn(T("ЧАТ DEV MANAGER","DEV MANAGER CHAT"), () => Open(false), "small");
        native = Ui.Btn("ПАНЕЛЬ BASALT", () => Open(true), "small");
        export = Ui.Btn("OPENCODE", () => _ = SaveOpenCode(), "small", "СОХРАНИТЬ OPENCODE.JSON", "download");
        copyApi = Ui.Btn("API", () => _ = Copy(false), "small", "Копировать адрес API", "copy");
        copyId = Ui.Btn("MODEL ID", () => _ = Copy(true), "small", "Копировать ID модели", "copy");
        refresh = Ui.IconBtn("refresh-cw", () => _ = Scan(), "small", "Обновить список устройств");
        var heading = Row("*,Auto", Ui.Text("СЕРВЕРЫ","big"),
            Ui.HStack(7,Ui.Btn(T("ПРОФИЛЬ","PROFILE"),()=>_ = ImportProfile(),"small",icon:"folder-open"),Ui.Btn("ДВИЖКИ",()=>go(engine=="llama.cpp"?"local-ai-light":"strata-engines"),"small"),
                Ui.Btn("МОДЕЛИ",()=>go("strata-models"),"small"),refresh));
        details.TextWrapping = info.TextWrapping = state.TextWrapping = TextWrapping.Wrap;
        var browse = Ui.IconBtn("folder-open", () => _ = Pick(), tip:"Папка моделей");
        var remember = Ui.Btn("ЗАПОМНИТЬ НА ЭТОМ ПК", Remember,"small");
        var selectors = Row("*,*",Ui.VStack(4,Ui.Note("МОДЕЛЬ"),models),
            Ui.VStack(4,Ui.Note("УСТРОЙСТВО"),devices));
        tune = Ui.Chip("icon:sliders-horizontal|Генерация", "Настройки генерации для Web-чата");
        tune.VerticalAlignment=VerticalAlignment.Center;
        var fields = Ui.Wrap(Ui.VStack(4,Ui.Note("Генерация"),output),
            Ui.VStack(4,Ui.Note("Рассуждение"),effort),Ui.VStack(4,Ui.Note("Бюджет токенов"),budget),json,pleSsd);
        foreach (var control in fields.Children) control.Margin = new Thickness(0,0,16,0);
        var note=Ui.Note("Лимит включает рассуждение. В Web-чате настройки можно менять перед каждым запросом.");
        note.TextWrapping=TextWrapping.Wrap;
        generation=Ui.VStack(5,fields,note);
        generation.IsVisible=false;
        tune.IsCheckedChanged += (_,_) => generation.IsVisible=tune.IsChecked==true;
        if (DevShots.Dir != null && Environment.GetEnvironmentVariable("AUDION_SHOT_GENERATION")=="1")
            tune.IsChecked=true;
        output.SelectionChanged += (_,_) => UpdateBudget();
        effort.SelectionChanged += (_,_) => UpdateBudget();
        var settings = Ui.Wrap(Ui.VStack(4,Ui.Note("Контекст"),context),Ui.VStack(4,Ui.Note("Порт"),port),vision,tower,projectorType,dflash,draftMode,automatic,managerChat);
        foreach (var control in settings.Children) control.Margin = new Thickness(0,0,16,0);
        ToolTip.SetTip(managerChat,T("Дополнительный чат с настройками генерации. Без него откроется интерфейс движка.","Optional chat with generation settings. Leave off to use the engine interface."));
        managerChat.VerticalAlignment = dflash.VerticalAlignment = vision.VerticalAlignment = automatic.VerticalAlignment = VerticalAlignment.Bottom;
        ToolTip.SetTip(pleSsd,T("По умолчанию Strata выбирает режим. SSD экономит RAM, но может замедлить ввод. Нужен перезапуск.",
            "Strata selects automatically. SSD can save RAM at the cost of prompt speed. Restart required."));
        pleSsd.IsCheckedChanged += (_,_) => Changed();
        draftMode.SelectionChanged+=(_,_)=>Changed();
        projectorType.SelectionChanged+=(_,_)=>Changed();
        tower.SelectionChanged+=(_,_)=>Changed();
        dflash.IsCheckedChanged += (_,_) => Changed();
        vision.IsCheckedChanged += (_,_) => Changed();
        taskPicker=TaskPicker.Create(ApplyTask);
        options = Ui.VStack(7,Row("Auto,*",taskPicker,Row("*,*,*",tabs.Values.Cast<Control>().ToArray())),selectors,
            Ui.VStack(4,Ui.Note("ПАПКА МОДЕЛЕЙ"),Row("*,Auto,Auto",folder,browse,remember)),settings,generation);
        output.SelectionChanged+=(_,_)=>TaskPicker.Caption(taskPicker);
        effort.SelectionChanged+=(_,_)=>TaskPicker.Caption(taskPicker);
        budget.SelectionChanged+=(_,_)=>TaskPicker.Caption(taskPicker);
        json.IsCheckedChanged+=(_,_)=>TaskPicker.Caption(taskPicker);
        var buttons = Ui.Wrap(start,stop,web,BbControls.Launcher(()=>Folder),native,chatButton,export);
        foreach (var b in buttons.Children) b.Margin = new Thickness(0,0,8,2);
        Ui.Ink(decode,"Run");
        metrics = Row("1.45*,1.55*,1.1*,0.8*,0.8*",
            Ui.VStack(2,decodeLabel,decode), Ui.VStack(2,prefillLabel,prefill),
            Ui.VStack(2,Ui.Note("VRAM"),vram), Ui.VStack(2,Ui.Note("GPU"),utilization),
            Ui.VStack(2,Ui.Note("TEMP"),temperature));
        var resources=Ui.Wrap(freeLabel,diskLabel,ramLabel,gpuLabel);
        foreach (var label in resources.Children)
        {
            label.VerticalAlignment=VerticalAlignment.Center;
            label.Margin=new Thickness(0,0,14,2);
        }
        runTests=Ui.Btn(T("ПРОВЕРИТЬ","RUN TESTS"),()=>{
            if(current is {Alive:true} active && transition==null && !Session.Busy)
                transition=Measure(active);
        },"small");
        saveExcel=Ui.Btn("XLSX",()=>_ = SaveExcel(),"small");
        ToolTip.SetTip(saveExcel,T("Все прогоны этого сеанса","All runs in this session"));
        attemptList.Content=attempts;
        attemptList.IsVisible=false;
        testNote.TextWrapping=TextWrapping.Wrap;
        var limitCaption=Ui.Note("");
        limitCaption.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center;
        void BenchLabels(){
            limitCaption.Text=T("Вывод","Output");
            int selected=Math.Max(0,suite.SelectedIndex);
            suite.ItemsSource=Lang.Code=="en" ? new[]{"Quick","Practical","Extended"} : new[]{"Быстрый","Практический","Расширенный"};
            suite.SelectedIndex=selected;
            retryTest.Content=T("Повтор при лимите","Retry on limit");
            attemptList.Header=T("Результаты по заданиям","Results by task");
            BenchNote();
        }
        void BenchNote(){
            testNote.Text=suite.SelectedIndex switch{
                1=>T("14 задач с файлами и 2 проверки русского текста.","14 file tasks and 2 Russian text checks."),
                2=>T("Правки кода, цепочка действий, Vision и длинный ввод. Без Vision картинка пропускается.",
                    "Code patches, multiple steps, Vision and long input. Image skipped when Vision is off."),
                _=>T("Прогрев и 3 документа. Только синтетические данные.","Warm-up and 3 documents. Synthetic data only.")};
        }
        suite.SelectionChanged+=(_,_)=>BenchNote();
        BenchLabels();
        Lang.Changed+=BenchLabels;
        var testFields=Ui.Wrap(suite,limitCaption,testLimit,retryTest,runTests);
        foreach(var field in testFields.Children)field.Margin=new Thickness(0,0,9,3);
        ToolTip.SetTip(testLimit,T("Лимит ответа с рассуждениями. Авто — 1K для быстрого теста, иначе лимит профиля.","Output including reasoning. Auto uses 1K for Quick, otherwise the profile limit."));
        ToolTip.SetTip(retryTest,T("Один повтор с увеличением лимита, если есть место в окне. Обе попытки сохраняются.",
            "One retry with a higher limit if context permits. Both attempts are kept."));
        benchPanel=Ui.VStack(6,testFields,testNote,attemptList);
        benchPanel.IsVisible=false;
        benchmark=Ui.Btn(T("БЕНЧМАРК","BENCHMARK"),()=>benchPanel.IsVisible=!benchPanel.IsVisible,"small");
        saveReport=Ui.Btn("JSON",()=>_ = SaveResult(false),"small");
        saveProfile=Ui.Btn(T("СОХРАНИТЬ ПРОФИЛЬ","SAVE PROFILE"),()=>_ = SaveResult(true),"small");
        scores.TextWrapping=TextWrapping.Wrap;
        scores.Text=T("Выбери режим проверки в «Бенчмарк»","Choose a test suite in Benchmark");
        var top = Ui.VStack(10,heading,resources,Ui.Card("ЛОКАЛЬНЫЙ ЗАПУСК",Ui.VStack(8,options,benchPanel),right:Ui.HStack(8,benchmark,tune)),
            Ui.Card("ПОДКЛЮЧЕНИЕ",Ui.VStack(7,Row("Auto,*",state,info),details,metrics),
                right:Ui.HStack(6,copyApi,copyId)),
            Row("*,Auto,Auto,Auto",scores,saveReport,saveExcel,saveProfile));
        top.Margin = new Thickness(16,12);
        Children.Add(new ScrollViewer { HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, Content=top });
        var actions = Ui.VStack(7,Ui.Rule(),buttons);
        actions.Margin = new Thickness(16,0,16,8);
        Grid.SetRow(actions,1);
        Children.Add(actions);
        models.SelectionChanged += (_,_) => Changed();
        devices.SelectionChanged += (_,_) => { nextGpu=default; Changed(); };
        AttachedToVisualTree += (_,_) => { resourceTimer.Start(); _=ReadDrives(); };
        DetachedFromVisualTree += (_,_) => resourceTimer.Stop();
        resourceTimer.Tick += async (_,_) =>
        {
            if (closing || !IsEffectivelyVisible) return;
            if (launchTime.IsRunning && transition!=null && current is {} active)
            {
                var stage=active.Stage switch {
                    LocalServer.Phase.Verify => "SHA-256",
                    LocalServer.Phase.Plan => T("Проверка плана","Plan"),
                    LocalServer.Phase.Load => T("Загрузка","Loading"),
                    LocalServer.Phase.Api => "API",
                    _=>T("Запуск","Starting") };
                state.Text=$"{stage} · {(int)launchTime.Elapsed.TotalSeconds} "+T("с","s");
            }
            ShowResources();
            if (readingGpu || DateTime.UtcNow<nextGpu || SelectedDevice is not {} d || d.Id=="cpu") return;
            readingGpu=true;
            try
            {
                var gpu=(await WorkspaceRuntime.Devices(default)).FirstOrDefault(x=>x.Id==d.Id);
                measuredId=d.Id;
                gpuReading=gpu==null ? "—" : LocalResources.Capacity(gpu.Free/1024d,gpu.Total/1024d);
            }
            catch (Exception) { gpuReading="—"; }
            finally
            {
                readingGpu=false;
                nextGpu=DateTime.UtcNow.AddSeconds(SelectedDevice?.Id==d.Id ? 2 : 0);
                ShowResources();
            }
        };
        folder.TextChanged += (_,_) => Changed();
        port.ValueChanged += (_,_) => Changed();
        context.Changed += Changed;
        Session.BusyChanged += Update;
        void Explain()
        {
            var id=SelectedModel?.Id;
            ToolTip.SetTip(models,Glimmer.Is(id) ? GlimmerGuide.Tip(id!) : null);
            ToolTip.SetTip(projectorType,GlimmerGuide.Tip(projectorType.SelectedIndex==1 ? "bf16" : "q8"));
            ToolTip.SetTip(draftMode,T("Ускоряет генерацию и занимает VRAM. На 12 ГБ режим Auto оставляет DFlash 2 выключенным.",
                "Faster generation needs additional VRAM. Auto keeps DFlash 2 off on 12 GB."));
        }
        models.SelectionChanged+=(_,_)=>Explain();
        projectorType.SelectionChanged+=(_,_)=>Explain();
        Lang.Changed += Explain;
        Lang.Changed += Update;
        timer.Tick += async (_,_) =>
        {
            if (closing || transition != null || current == null) return;
            if (!current.Alive)
            {
                error = T("Сервер завершил работу.","The server has exited.");
                Begin(false);
            }
            else if (IsEffectivelyVisible) await SampleAsync(current);
        };
        Update();
    }

    async Task ReadDrives()
    {
        if (loadingDrives) return;
        loadingDrives=true;
        try { drives=await LocalAiStorage.VolumesAsync(default); }
        catch (Exception) { drives=[]; }
        finally { loadingDrives=false; }
    }

    void ShowResources()
    {
        var d=SelectedDevice;
        var gpu=d==null || d.Id=="cpu" ? "—" : (d.Id==measuredId ? gpuReading : "…");
        var disk=LocalResources.Disk(Folder,drives,T("Диск","Disk"));
        freeLabel.Text=T("Свободно / всего","Free / total");
        diskLabel.Text=disk;
        ramLabel.Text="RAM  "+LocalResources.Ram();
        gpuLabel.Text="VRAM  "+gpu;
    }

    void SetGeneration(ChatGeneration settings)
    {
        if (capabilities is not {} caps || !caps.Accepts(settings)) return;
        output.SelectedIndex=Array.IndexOf(caps.Limits,settings.Limit);
        effort.SelectedIndex=Array.IndexOf(caps.Efforts,settings.Effort);
        UpdateBudget();
        budget.SelectedIndex=0;
        json.IsChecked=settings.Json;
        generation.IsVisible=true;
        tune.IsChecked=true;
    }

    void ApplyTask(LocalTask task)
    {
        if (HasSession || scanning || Session.Busy) return;
        var card=SelectedDevice;
        if(task.Check(card,LocalAgent.RamGiB,Lang.Code=="en") is {} message)
        {
            error=message;
            Update();
            return;
        }
        var id=task.ModelFor(card!);
        SelectEngine(LocalServer.Catalog.Single(m=>m.Id==id).Engine);
        models.SelectedItem=models.Items.Cast<LocalServer.Model>().Single(m=>m.Id==id);
        context.Tokens=task.Context;
        vision.IsChecked=task.Vision;
        draftMode.SelectedIndex=2;
        dflash.IsChecked=pleSsd.IsChecked=false;
        projectorType.SelectedIndex=tower.SelectedIndex=0;
        Changed();
        SetGeneration(task.Chat);
        TaskPicker.Caption(taskPicker,task);
    }

    public async Task UseProfile(LocalAgent.Request r)
    {
        if (HasSession || scanning || Session.Busy) throw new InvalidOperationException(T("Сначала останови сервер.","Stop the server first."));
        scanning=true;
        Update();
        try
        {
            cards=await WorkspaceRuntime.Devices(default);
            var choice=LocalAgent.Batch(r,cards)[0];
            if (r.WebDefaults is {} webDefaults && !ChatGeneration.For(choice).Accepts(webDefaults))
                throw new InvalidDataException(T("Проверь настройки Web в профиле.","Check the profile's Web settings."));
            folder.Text=r.Folder;
            SelectEngine(choice.Model.Engine);
            devices.SelectedItem=devices.Items.Cast<CardChoice>().Single(x=>x.Device.Id==r.Device);
            models.SelectedItem=models.Items.Cast<LocalServer.Model>().Single(x=>x.Id==(choice.Model.Vision ? "gemma-local" : r.Model));
            vision.IsChecked=choice.WithImages;
            dflash.IsChecked=pleSsd.IsChecked=false;
            draftMode.SelectedIndex=choice.DFlash ? 1 : 2;
            projectorType.SelectedIndex=choice.ProjectorKind=="bf16" ? 1 : 0;
            tower.SelectedIndex=choice.GlimmerVision=="gpu" ? 1 : 0;
            port.Value=r.Port;
            context.Tokens=r.Context;
            managerChat.IsChecked=r.Client=="web";
            automatic.IsChecked=LocalAgent.Direct(r.Client);
            if(r.WebDefaults is {} settings) SetGeneration(settings);
        }
        finally { scanning=false; Update(); }
    }

    public void Refresh()
    {
        if (current != null || transition != null || scanning) return;
        var path = Session.Settings.ModelPath(Environment.MachineName);
        if (DevShots.Dir != null) path = Environment.GetEnvironmentVariable("AUDION_SHOT_MODELS") ?? path;
        if (path.Length == 0)
        {
            var nearby = Path.Combine(Path.GetPathRoot(Paths.Root)!, "AI", "Models");
            if (!nearby.StartsWith(@"\\") && !nearby.StartsWith(Path.GetPathRoot(Environment.SystemDirectory)!,StringComparison.OrdinalIgnoreCase)
                && Directory.Exists(nearby)) path = nearby;
        }
        if (Folder.Length == 0 || Folder == saved) folder.Text = path;
        saved = path;
        _ = Scan();
    }

    async Task Scan()
    {
        if (scanning || current != null || transition != null) return;
        scanning=true;
        Update();
        try
        {
            cards=await WorkspaceRuntime.Devices(default);
            var hasBasaltModel=!LocalAgent.IsKitFolder(Folder) ||
                LocalServer.Catalog.Any(m=>m.Engine=="Basalt" && m.Available(Folder));
            var recommended=cards.OrderByDescending(c=>c.Free).Select(Glimmer.Suggest).FirstOrDefault(id=>id!=null);
            var preferred=recommended==null || LocalAgent.IsKitFolder(Folder) && !File.Exists(Path.Combine(Folder,Glimmer.Part(recommended)))
                ? null : Glimmer.Get(recommended).Engine;
            SelectEngine(engine.Length != 0 ? engine : preferred!=null ? preferred : cards.Any(d=>d.BasaltCompatible) && BasaltKit.Ready && hasBasaltModel
                ? "Basalt" : LocalAiKit.StrataTerminal != null && cards.Length > 0 ? "Strata" : "llama.cpp");
        }
        catch (Exception ex) { error=ex.Message; }
        finally { scanning=false; Update(); }
    }

    void SelectEngine(string name)
    {
        var oldDevice=SelectedDevice?.Id;
        var oldModel=SelectedModel?.Id;
        if (engine!=name)
        {
            vision.IsVisible=name!="Strata";
            vision.IsChecked=name=="Basalt";
        }
        engine=name;
        foreach (var (key,tab) in tabs) tab.IsChecked=key==name;
        var available=cards.Where(d=>name!="Basalt" || d.BasaltCompatible).OrderByDescending(d=>d.Free).ToList();
        if (name=="llama.cpp") available.Add(new("cpu","CPU"));
        var choices=available.Select(d=>new CardChoice(d)).ToArray();
        devices.ItemsSource=choices;
        devices.SelectedItem=choices.FirstOrDefault(x=>x.Device.Id==oldDevice) ?? choices.FirstOrDefault();
        var list=LocalServer.Catalog.Where(m=>m.Engine==name && !m.Vision).ToArray();
        models.ItemsSource=list;
        var preferred=SelectedDevice is {} card ? Glimmer.Suggest(card) : null;
        var suggested=preferred==null ? null : list.FirstOrDefault(m=>m.Id==preferred) ??
            list.FirstOrDefault(m=>m.Id==(name=="Strata" ? Glimmer.Small : Glimmer.Compact));
        if (LocalAgent.IsKitFolder(Folder) && suggested?.Available(Folder)!=true) suggested=null;
        models.SelectedItem=list.FirstOrDefault(m=>m.Id==oldModel) ?? suggested ??
            list.FirstOrDefault(m=>m.Available(Folder)) ?? list.First(m=>!Glimmer.Is(m.Id));
        if (SelectedModel?.Id!=oldModel && Glimmer.Is(SelectedModel?.Id))
        {
            context.Tokens=32768;
            vision.IsChecked=name=="Basalt" || File.Exists(Path.Combine(Folder,Glimmer.Part("q8")));
            draftMode.SelectedIndex=0;
        }
        if (initialSelection && name=="Strata" && SelectedDevice is {} gpu && SelectedModel?.Id==LocalServer.QwenId)
        {
            var advice=LocalAgent.PortableAdvice(gpu,LocalAgent.RamGiB,LocalResources.AvailableGiB(),
                part=>File.Exists(Path.Combine(Folder,part)));
            if (advice.Model==LocalServer.QwenId)
            {
                context.Tokens=advice.Context;
                vision.IsChecked=File.Exists(Path.Combine(Folder,LocalServer.QwenProjector));
            }
            else if(list.FirstOrDefault(m=>m.Id!=LocalServer.QwenId && m.Available(Folder)) is {} lighter)
                models.SelectedItem=lighter;
        }
        initialSelection=false;
        Changed();
    }

    LocalServer.Launch Selection()
    {
        var images = SelectedModel?.SupportsVision == true && vision.IsChecked == true;
        var model = images && SelectedModel!.Id=="gemma-local"
            ? LocalServer.Catalog.Single(m=>m.Id=="gemma-vision") : SelectedModel!;
        return new(model,Folder,SelectedDevice!,context.Tokens,(int)port.Value!,images) { ProjectorKind=projectorType.SelectedIndex==1 ? "bf16" : "q8",GlimmerVision=tower.SelectedIndex==1 ? "gpu" : "cpu",
            DFlash=Glimmer.Is(model.Id) ? draftMode.SelectedIndex switch {
                1=>true,2=>false,_=>Glimmer.AutoDraft(model.Id,SelectedDevice!,context.Tokens)
            } : model.Id==LocalServer.QwenId && dflash.IsChecked==true, PleSsd=model.Id==LocalServer.QwenId && pleSsd.IsChecked==true };
    }

    void SyncGeneration()
    {
        if (SelectedModel == null || !ValidContext(context.Tokens)) { generationKey=null; return; }
        var key = (SelectedModel.Id, context.Tokens, vision.IsChecked == true, Lang.Code);
        if (generationKey == key) return;
        generationKey = key;
        var caps = ChatGeneration.For(new(SelectedModel,Folder,SelectedDevice ?? new Device("cpu","CPU"),
            context.Tokens,8081,vision.IsVisible && vision.IsChecked==true));
        capabilities=null;
        output.ItemsSource = caps.Limits.Select(n=>$"{n/1024}K").ToArray();
        output.SelectedIndex = Array.IndexOf(caps.Limits,caps.DefaultLimit);
        effort.ItemsSource = caps.Efforts.Select(x=>x switch {
            "auto"=>T("Авто","Auto"),"off"=>T("Выкл.","Off"),"on"=>T("Вкл.","On"),_=>x }).ToArray();
        effort.SelectedIndex=0;
        effort.IsEnabled=caps.Efforts.Length>1;
        json.IsChecked=false;
        json.IsEnabled=caps.Json;
        capabilities=caps;
        testLimit.ItemsSource=new[]{T("Авто","Auto")}.Concat(caps.Limits.Select(n=>$"{n/1024}K")).ToArray();
        testLimit.SelectedIndex=0;
        budgetValues=[];
        UpdateBudget();
        if (SelectedModel.Id==LocalServer.QwenId && context.Tokens>=65536)
            budget.SelectedIndex=Array.IndexOf(budgetValues,16384);
    }

    void UpdateBudget()
    {
        if (capabilities is not { } caps || output.SelectedIndex<0 || effort.SelectedIndex<0) return;
        var limit=caps.Limits[output.SelectedIndex];
        var old=budget.SelectedIndex>=0 && budget.SelectedIndex<budgetValues.Length ? budgetValues[budget.SelectedIndex] : 0;
        budget.IsEnabled=caps.Budgets && caps.Efforts[effort.SelectedIndex]!="off";
        budgetValues=budget.IsEnabled ? [0,-1,..new[]{512,1024,2048,4096,8192,12288,16384,24576,32768,49152}.Where(n=>n<limit)] : [0];
        budget.ItemsSource=budgetValues.Select(n=>n switch {
            0=>T("Авто","Auto"), -1=>T("Без квоты","Uncapped"), 512=>"512", _=>$"{n/1024}K" }).ToArray();
        budget.SelectedIndex=Math.Max(0,Array.IndexOf(budgetValues,old));
    }

    void Changed() { TaskPicker.Caption(taskPicker); error=""; Update(); }
    string Issue()
    {
        if (engine == "Basalt" && !BasaltKit.Ready) return Lang.T("Сначала разверни Basalt и его зависимости.");
        if (engine == "Strata" && LocalAiKit.StrataTerminal == null) return Lang.T("Strata Terminal ещё не развёрнут.");
        if (engine == "llama.cpp" && LocalServer.LlamaExe == null) return T("Установи llama.cpp в разделе «Лёгкие движки».","Install llama.cpp under Light engines.");
        if (SelectedDevice == null) return engine=="Basalt" ? "Basalt · NVIDIA SM 12.0 · 580+" : T("Нет доступной NVIDIA GPU.","No available NVIDIA GPU.");
        if (SelectedModel == null) return Lang.T("МОДЕЛЬ");
        if (!ValidContext(context.Tokens)) return T("Проверь контекст.","Check context size.");
        if (Folder.Length==0) return Lang.T("Выбери папку на диске данных для весов и вспомогательных файлов.");
        try { LocalAiStorage.ModelDirectory(Folder); }
        catch (Exception ex) { return ex.Message; }
        if (!SelectedModel.Available(Folder)) return T("Нужны файлы · ","Files required · ") + SelectedModel.File +
            (SelectedModel.Extra == null ? "" : " + " + SelectedModel.Extra);
        if (port.Value is null or < 1024 or > 65535) return "1024–65535";
        if (Selection().Draft is {} draft && !File.Exists(Path.Combine(Folder,draft)))
            return "DFlash 2 · "+draft;
        if (SelectedModel.Id==LocalServer.QwenId && Selection().DFlash && !File.Exists(WorkspaceRuntime.QwenDraftPath(Folder))) return T("Нужен файл · ","File required · ")+WorkspaceRuntime.QwenDraftPath(Folder);
        if (Selection().Projector is { } projector && !File.Exists(Path.Combine(Folder,projector)))
            return T("Для Vision нужен файл · ","Vision requires · ") + projector;
        return "";
    }

    async Task SampleAsync(LocalServer server)
    {
        if (server.Config.Model.Engine != "Basalt" || sampling != null) return;
        using var request = new CancellationTokenSource();
        sampling = request;
        try
        {
            var result = await BasaltMetrics.ReadAsync(server.Config,request.Token);
            if (request.IsCancellationRequested || current != server || closing || !server.Alive) return;
            sample = result;
            unavailable = result == null;
            ShowMetrics();
        }
        finally { sampling = null; }
    }

    void ShowMetrics()
    {
        var m = sample;
        var unit = T(" т/с"," tok/s");
        var last = T(" · ПОСЛ."," · LAST");
        decodeLabel.Text = "DECODE" + (m is { Decode: not null, LiveDecode:false } ? last : "");
        prefillLabel.Text = "PREFILL" + (m is { Prefill: not null, LivePrefill:false } ? last : "");
        decode.Text = m?.Decode is double d ? $"{d:N1}{unit}" : "—";
        prefill.Text = m?.Prefill is double p ? $"{p:N0}{unit}" : "—";
        vram.Text = m?.VramGiB is double v ? $"{v:N1} GiB" : "—";
        utilization.Text = m?.Utilization is double u ? $"{u:N0} %" : "—";
        temperature.Text = m?.Temperature is double t ? $"{t:N0} °C" : "—";
        details.Text = unavailable ? T("Метрики временно недоступны.","Metrics temporarily unavailable.") :
            m?.LengthLimit == true ? T("Последний ответ достиг лимита токенов.","The last reply reached the token limit.") :
            T("Доступ только на этом компьютере.","Available only on this computer.");
    }

    void Update()
    {
        draftMode.IsVisible=Glimmer.Is(SelectedModel?.Id);
        projectorType.IsVisible=tower.IsVisible=Glimmer.IsStrata(SelectedModel?.Id) && vision.IsChecked==true;
        pleSsd.IsVisible=dflash.IsVisible=SelectedModel?.Id==LocalServer.QwenId;
        vision.IsVisible=SelectedModel?.SupportsVision ?? false;
        ShowResources();
        SyncGeneration();
        var idle = current == null && transition == null && !scanning;
        var live = current != null && transition == null && current.Alive;
        var issue = idle ? Issue() : "";
        options.IsEnabled=refresh.IsEnabled=idle && !Session.Busy;
        start.IsEnabled=options.IsEnabled && issue.Length==0;
        benchmark.IsEnabled=transition==null;
        runTests.IsEnabled=live && !Session.Busy;
        suite.IsEnabled=retryTest.IsEnabled=testLimit.IsEnabled=transition==null;
        saveExcel.IsVisible=history.Count!=0;
        saveReport.IsVisible=result!=null;
        saveProfile.IsVisible=live && Glimmer.Is(current?.Config.Model.Id);
        stop.IsEnabled=current!=null && transition==null && !Session.Busy;
        web.IsVisible=engine!="Basalt";
        web.IsEnabled=copyApi.IsEnabled=copyId.IsEnabled=live;
        export.IsEnabled=live;
        ToolTip.SetTip(vision, engine=="Basalt" ? T("Обработка изображений на GPU по запросу","Process images on GPU on demand")
            : T("Загрузить модуль mmproj выбранной модели","Load this model’s mmproj projector"));
        native.IsVisible=engine=="Basalt";
        native.IsEnabled=live;
        chatButton.IsVisible=live && managerChat.IsChecked==true;
        metrics.IsVisible=live && native.IsVisible;
        state.Text=scanning ? T("Проверяю устройства…","Checking devices…") :
            transition != null ? busyText : live ? T("●  Работает","●  Running") :
            current != null ? T("Проверь остановку","Check shutdown") : T("○  Остановлен","○  Stopped");
        Ui.Ink(state,live ? "Run" : "TextMain");
        info.Text=current is { Config:var c } ? $"{c.Api}   ·   {c.Model.Id}   ·   {c.Context:N0}" :
            SelectedModel != null && SelectedDevice != null && port.Value != null ? $"http://127.0.0.1:{port.Value}/v1   ·   {Selection().Model.Id}" : "";
        if (current?.Config.Model.Id==LocalServer.QwenId)
            info.Text+=current.Config.PleSsd ? T("   ·   PLE запрошен SSD","   ·   PLE requested SSD") : "   ·   PLE Auto";
        if (current?.Config.DFlash==true) info.Text+=T(" · DFlash 2 запрошен"," · DFlash 2 requested");
        if (idle && draftMode.IsVisible && SelectedModel!=null && SelectedDevice!=null && port.Value!=null)
            info.Text+=Selection().DFlash ? " · DFlash 2 ON" : " · DFlash 2 OFF";
        if (current?.Config.WithImages==true) info.Text+="   ·   Vision";
        details.Text=error.Length>0 ? error : issue.Length>0 ? issue : T("Доступ только на этом компьютере.","Available only on this computer.");
        if (metrics.IsVisible && error.Length == 0) ShowMetrics();
    }

    async Task ImportProfile()
    {
        try
        {
            if(await Dialogs.PickFile(Owner,"JSON","JSON","*.json") is not {} path) return;
            if(new FileInfo(path).Length>65536) throw new InvalidDataException("Profile > 64 KiB");
            var r=System.Text.Json.JsonSerializer.Deserialize<LocalAgent.Request>(await File.ReadAllTextAsync(path),Json);
            if(r==null || r.Additional is {Length:>0} || !Glimmer.Is(r.Model))
                throw new InvalidDataException("Glimmer · agent.json");
            await UseProfile(r with {Folder=LocalAiStorage.ModelDirectory(r.Folder)});
        }
        catch(Exception ex){await Dialogs.Info(Owner,ex.Message);}
    }

    internal void PreviewBenchmark() { benchPanel.IsVisible=true; suite.SelectedIndex=2; benchPanel.BringIntoView(); }

    async Task Measure(LocalServer active)
    {
        await Task.Yield();
        try
        {
            var mode=suite.SelectedIndex switch {1=>"practical",2=>"extended",_=>"quick"};
            int cap=testLimit.SelectedIndex>0 ? ChatGeneration.For(active.Config).Limits[testLimit.SelectedIndex-1] : 0;
            var settings=new LocalBenchmark.Options(mode,cap,Retry:retryTest.IsChecked==true);
            attemptList.IsVisible=false;
            result=null;
            scores.Text=busyText=T("Прогрев и проверка…","Warming up and testing…");
            Update();
            LocalBenchmark.Report? report=null;
            var ok=await Session.RunAsync("Benchmark",async (_,_,ct)=>report=await LocalBenchmark.Run(active,ct,settings,msg=>Dispatcher.UIThread.Post(()=>{if(transition!=null)scores.Text=msg;})));
            if(!ok || report==null){scores.Text=T("Проверка прервана","Test interrupted");return;}
            result=report;
            history.Add(report);
            attempts.Children.Clear();
            foreach(var m in report.Runs){
                var badge=Ui.Note($"{m.Id}  ·  #{m.Attempt}  ·  {BenchmarkWorkbook.Label(m.Status,Lang.Code=="en")}  ·  {m.GeneratedTokens?.ToString()??"–"}/{m.Limit}  ·  {m.Seconds:0.0} s");
                badge.TextWrapping=TextWrapping.Wrap;
                var dark=ActualThemeVariant==Avalonia.Styling.ThemeVariant.Dark;
                badge.Foreground=Brush.Parse(m.Status switch{
                    "ok"=>dark?"#69D8A5":"#116B44","wrong"=>dark?"#FF9696":"#AD212D",
                    "limit"=>dark?"#FFBF66":"#975000","loop"=>dark?"#C39AF5":"#7136A1",
                    _=>dark?"#B3C1D2":"#49596B"});
                ToolTip.SetTip(badge,new TextBlock{MaxWidth=440,TextWrapping=TextWrapping.Wrap,Text=m.Finish+" · "+m.Answer});
                attempts.Children.Add(badge);
            }
            attemptList.IsVisible=true;
            var speed=report.Runs.Where(r=>r.TokensPerSecond.HasValue).Select(r=>r.TokensPerSecond).Average();
            scores.Text=$"{report.Model} · {report.Context/1024}K · {report.FirstCorrect} → {report.Correct}/{report.Total} · "+
                $"{report.CorrectPerMinute:0.0} {T("верно/мин","correct/min")} · TTFT {report.Runs.Average(r=>r.FirstTokenSeconds):0.00} s · "+
                (speed.HasValue ? $"{speed:0.0} tok/s · " : "")+
                $"{T("Пропущено","Missing")} {report.Missing} · {T("Лишних","Extra")} {report.Extra}"+
                (report.PeakMiB.HasValue ? $" · VRAM {report.PeakMiB} MiB" : "")+
                (report.Headroom==false ? T(" · запас < 512 МиБ"," · < 512 MiB free") : "");
        }
        catch(Exception ex){scores.Text=ex.Message;}
        finally { transition=null;Update(); }
    }

    async Task SaveExcel()
    {
        try{
            if(history.Count>0 && await Dialogs.SaveFile(Owner,"Excel","Local-AI-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".xlsx","xlsx","Excel") is {} path)
                BenchmarkWorkbook.Save(path,history,Lang.Code=="en");
        }catch(Exception ex){await Dialogs.Info(Owner,ex.Message);}
    }

    async Task SaveResult(bool profile)
    {
        try
        {
            object? value=result;
            if(profile && current?.Config is {} c)
                value=new LocalAgent.Request(c.Model.Id,c.Device.Id,c.Folder,managerChat.IsChecked==true?"web":LocalAgent.DefaultClient,c.WithImages,c.Context,c.Port,
                    DFlash:c.DFlash,VisionDevice:c.GlimmerVision,Projector:c.ProjectorKind) {WebDefaults=c.ChatOptions};
            if(value!=null && await Dialogs.SaveFile(Owner,"JSON",profile?"agent.json":"benchmark.json","json","JSON") is {} path)
                SafeFile.WriteAllText(path,System.Text.Json.JsonSerializer.Serialize(value,Json));
        }
        catch(Exception ex){await Dialogs.Info(Owner,ex.Message);}
    }

    async Task Pick()
    {
        if (await Dialogs.PickFolder(Owner,Lang.T("Папка моделей")) is { } path)
        {
            folder.Text=path;
            SelectEngine(engine);
        }
    }

    void Remember()
    {
        try { folder.Text=saved=LocalAiStorage.Remember(Session.Settings,Folder); Session.Settings.Save(); Changed(); }
        catch (Exception ex) { error=ex.Message; Update(); }
    }

    string busyText="";
    void Begin(bool launch)
    {
        if (transition!=null || closing || Session.Busy) return;
        transition=Run(launch);
        Update();
    }

    async Task Run(bool launch)
    {
        await Task.Yield();
        try
        {
            if (launch)
            {
                error="";
                if (SelectedDevice==null || SelectedModel==null || port.Value==null) return;
                var caps=capabilities!;
                var c=Selection() with { ChatOptions = new(caps.Limits[output.SelectedIndex],
                    caps.Efforts[effort.SelectedIndex],budgetValues[budget.SelectedIndex],json.IsChecked==true) };
                bool enableChat=managerChat.IsChecked==true;
                var instance=current=new LocalServer(c);
                launchTime.Restart();
                busyText=T("Запускаю модель…","Starting model…");
                Update();
                async Task<bool> AcceptEngine() => await Dispatcher.UIThread.InvokeAsync(() => Dialogs.Confirm(Owner,
                    T("Скачать компонент Strata для этой модели?","Download the Strata engine component for this model?"),"СКАЧАТЬ"));
                var ok=await Session.RunAsync(c.Model.Title,async (_,_,ct) =>
                {
                    try { await instance.StartAsync(ct,AcceptEngine,enableChat); }
                    catch (Exception ex) { error=ex.Message; throw; }
                });
                if (!ok) { if (!instance.Alive) current=null; return; }
                timer.Start();
                if (automatic.IsChecked==true && !closing) Open(!enableChat);
            }
            else if (current is { } old)
            {
                sampling?.Cancel();
                sample=null;
                unavailable=false;
                busyText=T("Останавливаю…","Stopping…");
                Update();
                await old.DisposeAsync();
                current=null;
                timer.Stop();
            }
        }
        catch (Exception ex) { error=ex.Message; }
        finally { launchTime.Stop(); transition=null; nextGpu=default; Update(); }
    }

    void Open(bool dashboard)
    {
        if (current is { Alive:true } s) Exec.Open(dashboard ? s.Config.Root : s.Web);
    }

    async Task SaveOpenCode()
    {
        if (current is not { Alive:true, Config:var config }) return;
        try
        {
            if (await Dialogs.SaveFile(Owner, Lang.T("СОХРАНИТЬ OPENCODE.JSON"), "opencode.json", "json", "JSON") is not { } path) return;
            var json = LocalAiKit.OpenCodeConfig(new Uri(config.Api),config.Model.Id,false,
                context:config.Context,vision:config.WithImages);
            await using var target = new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            await target.WriteAsync(System.Text.Encoding.UTF8.GetBytes(json));
            Session.Notify(path,Level.Ok);
        }
        catch (Exception ex) { error=ex.Message; Update(); }
    }

    async Task Copy(bool id)
    {
        if (current is not { Alive:true } s || Owner.Clipboard is not { } clipboard) return;
        try
        {
            await clipboard.SetTextAsync(id ? s.Config.Model.Id : s.Config.Api);
            Session.Notify(T("Скопировано","Copied"),Level.Ok);
        }
        catch(Exception ex) { error=ex.Message; Update(); }
    }

    public bool HasSession => transition!=null || current!=null;
    public async Task CloseAsync()
    {
        closing=true;
        timer.Stop();
        sampling?.Cancel();
        try
        {
            if (transition is { } pending) { Session.CancelOperation(); await pending; }
            if (current != null) { await current.DisposeAsync(); current=null; }
        }
        finally { closing=false; }
    }
}
