using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

// Switching a family only changes visibility. Checked packages stay in the shared plan.
internal sealed class ModelGroups
{
    internal sealed record Item(string Id,string Engine,string Title,long Bytes,bool TextOnly=false)
    {
        public string Family => Id.Split('-')[0] switch {
            "glimmer"=>"Glimmer 1.5", "qwen4"=>"Qwen4", "gemma"=>"Gemma 4", "inkling"=>"Inkling 2", _=>Title };
        public string Name => Glimmer.Is(Id) ? Glimmer.Get(Id).Build!.Replace("GSQ-RCO-","") : Id switch {
            "inkling-lora"=>"IQ3_S + Codex LoRA", "inkling-local" or "inkling-2-mini-custom-ista-iq3"=>"IQ3_S",
            "inkling-2-mini-custom-sq10"=>"SQ-10", "inkling-basalt"=>"NVFP4-MX8",
            "gemma-local"=>"Q4_K_XL","gemma-basalt"=>"NVFP4-F8",
            "qwen4-basalt"=>"NVFP4", "qwen4-strata" or LocalServer.QwenId=>"IQ3_XXS + n-gram Q8", _=>Title };
    }

    readonly Dictionary<string,(ToggleButton Button,StackPanel Page)> tabs=new();
    readonly Dictionary<string,Item> items=new();
    readonly Dictionary<string,CheckBox> boxes;
    readonly StackPanel root;
    string? active;
    public ModelGroups(StackPanel root,Dictionary<string,CheckBox> boxes)
    {
        this.root=root;
        this.boxes=boxes;
        Lang.Changed+=()=>{foreach(var m in items.Values) Caption(m);};
    }
    void Caption(Item m)
    {
        var box=boxes[m.Id];
        var en=Lang.Code=="en";
        var size=Glimmer.Is(m.Id) ? GlimmerGuide.For(m.Id).Size : $"{m.Bytes/1e9:0.##} "+(en?"GB":"ГБ");
        var type=Glimmer.Is(m.Id) ? GlimmerGuide.For(m.Id).Label : m.Id switch {
            "inkling-lora"=>en?"Codex adapter":"Адаптер Codex",
            "qwen4-strata" or LocalServer.QwenId=>en?"35B · lookup table":"35B · таблица подсказок",
            "qwen4-basalt"=>"35B · DFlash 2",
            "gemma-basalt" or "gemma-local"=>"26B · Vision",
            "inkling-basalt"=>"Mini · DSpark",
            _=>m.TextOnly ? (en?"Mini · text only":"Mini · только текст") : "Mini · Vision" };
        var line=Ui.Note(Glimmer.Is(m.Id) ? type+" · "+GlimmerGuide.Metric(m.Id,en) : type);
        line.TextWrapping=Avalonia.Media.TextWrapping.Wrap;
        var name=new TextBlock{Text=m.Name};
        var price=Ui.Note(size);
        var heading=Ui.Wrap(name,price);
        name.Margin=new Thickness(0,0,8,0);
        price.VerticalAlignment=VerticalAlignment.Center;
        box.Content=Ui.VStack(1,heading,line);
        AutomationProperties.SetAutomationId(box,"model-choice-"+m.Id);
        AutomationProperties.SetName(box,$"{m.Family} · {m.Engine} · {m.Name} · {type} · {size}");
        var tip=Glimmer.Is(m.Id) ? GlimmerGuide.Tip(m.Id) : m.Title+" · "+size+"\n"+type;
        ToolTip.SetTip(box,new TextBlock{Text=tip,MaxWidth=340,TextWrapping=Avalonia.Media.TextWrapping.Wrap});
    }
    public void Show(string? id)
    {
        if(id!=null && items.TryGetValue(id,out var m))Pick(m.Family);
    }
    void Pick(string family)
    {
        active=family;
        foreach(var (key,tab) in tabs)
        {
            tab.Page.IsVisible=key==family;
            tab.Button.IsChecked=key==family;
        }
    }
    public void Clear()
    {
        root.Children.Clear(); boxes.Clear(); tabs.Clear(); items.Clear();
    }
    public void Render(IEnumerable<Item> source,string? selected,bool preserve,Func<string,bool> check,Action changed,bool engines=false)
    {
        Clear();
        foreach(var item in source)items.Add(item.Id,item);
        if(items.Count==0)return;
        foreach(var item in items.Values)
        {
            boxes[item.Id]=new CheckBox{IsChecked=check(item.Id),Margin=new Thickness(0,2,6,2)};
            Caption(item);
        }
        if(engines)
        {
            var controls=Ui.Wrap();
            var bulk=Ui.Note("");
            bulk.VerticalAlignment=VerticalAlignment.Center;
            bulk.Margin=new Thickness(0,0,14,0);
            void SetTitle()=>bulk.Text=Lang.Code=="en" ? "Select across families" : "Выбрать во всех группах";
            SetTitle();
            Lang.Changed+=SetTitle;
            controls.Children.Add(bulk);
            foreach(var group in items.Values.GroupBy(x=>x.Engine))
            {
                var all=new CheckBox{Content=group.Key,Margin=new Thickness(0,0,18,0)};
                ToolTip.SetTip(all,"Отметить или снять всю группу");
                var members=group.Select(m=>boxes[m.Id]).ToArray();
                all.Click+=(_,_)=>{
                    var enable=members.Any(b=>b.IsChecked!=true);
                    foreach(var b in members)b.IsChecked=enable;
                };
                foreach(var b in members)b.IsCheckedChanged+=(_,_)=>{
                    var count=members.Count(x=>x.IsChecked==true);
                    all.IsChecked=count==0 ? false : count==members.Length ? true : null;
                };
                controls.Children.Add(all);
            }
            root.Children.Add(controls);
        }
        var bar=new UniformGrid{Rows=1,Columns=items.Values.Select(m=>m.Family).Distinct().Count()};
        var count=bar.Columns;
        bar.SizeChanged+=(_,e)=>{bar.Columns=e.NewSize.Width>=count*148 ? count : Math.Min(count,2);bar.Rows=(count+bar.Columns-1)/bar.Columns;};
        root.Children.Add(bar);
        foreach(var family in items.Values.GroupBy(m=>m.Family).OrderBy(g=>g.Key switch {
            "Glimmer 1.5"=>0,"Qwen4"=>1,"Inkling 2"=>2,"Gemma 4"=>3,_=>4}))
        {
            var button=Ui.Chip(family.Key);
            AutomationProperties.SetAutomationId(button,"model-family-"+family.First().Id.Split('-')[0]);
            button.HorizontalAlignment=HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment=HorizontalAlignment.Center;
            button.Margin=new Thickness(0,0,5,0);
            var total=Ui.Note("");
            button.Content=Ui.HStack(7,new TextBlock{Text=family.Key},total);
            var page=Ui.VStack(6);
            tabs[family.Key]=(button,page);
            button.Click+=(_,_)=>Pick(family.Key);
            bar.Children.Add(button);
            root.Children.Add(page);
            void UpdateCount()
            {
                var n=family.Count(m=>boxes[m.Id].IsChecked==true);
                total.Text=$"{n}/{family.Count()}";
                total.Opacity=n>0 ? 1 : .65;
                AutomationProperties.SetName(button,family.Key+" "+total.Text);
            }
            UpdateCount();
            foreach(var engine in family.GroupBy(m=>m.Engine))
            {
                if(page.Children.Count>0)page.Children.Add(Ui.Rule());
                var label=Ui.Text(engine.Key,"body");
                label.VerticalAlignment=VerticalAlignment.Center;
                var cells=new UniformGrid{Columns=1};
                var grid=new Grid{ColumnDefinitions=new("90,*"),ColumnSpacing=6};
                Grid.SetColumn(cells,1);
                grid.Children.Add(label);grid.Children.Add(cells);
                var number=engine.Count();
                cells.SizeChanged+=(_,e)=>{
                    var max=Math.Clamp((int)(e.NewSize.Width/195),1,4);
                    var rows=(number+max-1)/max;
                    cells.Columns=(number+rows-1)/rows;
                };
                foreach(var model in engine)
                {
                    var box=boxes[model.Id];
                    box.IsCheckedChanged+=(_,_)=>{UpdateCount();changed();};
                    cells.Children.Add(box);
                }
                page.Children.Add(grid);
            }
        }
        if(preserve && active!=null && tabs.ContainsKey(active))Pick(active);
        else if(selected!=null && items.ContainsKey(selected))Show(selected);
        else Pick(tabs.Keys.First());
    }
}
