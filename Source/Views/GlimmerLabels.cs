using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

internal static class GlimmerLabels
{
    internal static void Models(ComboBox box)
    {
        void Render()
        {
            box.ItemTemplate=new FuncDataTemplate<object>((value,_)=>
            {
                var id=value switch
                {
                    LocalServer.Model local=>local.Id,
                    BasaltKit.Model basalt=>GlimmerGuide.FromFile(basalt.File),
                    _=>null
                };
                var text=value?.ToString() ?? "";
                if(!Glimmer.Is(id))return new TextBlock{Text=text,TextTrimming=TextTrimming.CharacterEllipsis};
                var guide=GlimmerGuide.For(id!);
                var title=new TextBlock{Text=text,TextTrimming=TextTrimming.CharacterEllipsis};
                return Ui.VStack(1,title,Ui.Note(guide.Label+" · "+guide.Size));
            });
        }
        Render();
        Lang.Changed+=Render;
    }
}
