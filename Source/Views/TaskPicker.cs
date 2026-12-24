using Avalonia.Controls;
using Avalonia.Layout;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

internal static class TaskPicker
{
    internal static void Caption(ComboBox picker, LocalTask? task=null)
    {
        picker.PlaceholderText=Lang.Code=="en" ? task?.En ?? "Choose task…" : task?.Ru ?? "Выбрать задачу…";
    }

    internal static ComboBox Create(Action<LocalTask> apply,bool wizard=false)
    {
        var box=new ComboBox { HorizontalAlignment=HorizontalAlignment.Stretch, Width=250 };
        Avalonia.Automation.AutomationProperties.SetAutomationId(box,"local-task");
        void Labels()
        {
            var en=Lang.Code=="en";
            Caption(box);
            box.ItemsSource=LocalTask.All.Select(x=>{
                var family=x.Blackwell.Split('-')[0] switch {
                    "glimmer"=>"Glimmer","qwen4"=>"Qwen4","inkling"=>"Inkling",_=>"Gemma" };
                return $"{(en ? x.En : x.Ru)} · {family} · {x.Context/1024}K"+(x.Vision ? " · Vision" : "");
            }).ToArray();
            ToolTip.SetTip(box,wizard ?
                (en ? "Replace the model selection and launch settings. Review before preparing." :
                    "Заменит выбор моделей и настройки запуска. Проверь план перед подготовкой.") :
                (en ? "Apply launch and Web settings without starting a server." :
                    "Подставит параметры сервера и Web-чата без запуска."));
        }
        Labels();
        Lang.Changed+=Labels;
        box.SelectionChanged+=(_,_)=>{
            var index=box.SelectedIndex;
            if(index>=0)
            {
                box.SelectedIndex=-1;
                apply(LocalTask.All[index]);
            }
        };
        return box;
    }
}
