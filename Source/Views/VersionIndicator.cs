using AudionSystemManager.Core;
using AudionSystemManager.Kits;
using Avalonia.Controls;

namespace AudionSystemManager.Views;

internal static class VersionIndicator
{
    static string T(string ru,string en)=>Lang.Code=="en"?en:ru;
    internal static string Key(string logo)=>logo switch {
        "basalt"=>"ide.basalt.zip","strata"=>"engine.strata","llama"=>LlamaUpdate.Key,
        "openvino"=>"engine.openvino",_=>"ide."+logo
    };

    internal static Control Indicator(string logo,bool compact=false)
    {
        var dot=Ui.Dot("CrumbInk",8);
        var label=Ui.Note("");
        var check=Ui.Btn("ПРОВЕРИТЬ",()=>_=Session.RunAsync(logo,(_,_,ct)=>ComponentUpdates.Check(Key(logo),ct)),"small");
        var row=compact ? Ui.HStack(0,dot) : Ui.HStack(8,dot,label,check);
        Watch(()=>{
            var s=ComponentUpdates.Get(Key(logo));
            Ui.SetDot(dot,s.Ink);
            var external=logo=="strata" && LocalAiKit.StrataTerminal is {} path && path!=LocalAiKit.StrataPortable;
            var text=external ? "CLI "+s.Text :
                s.Installed.Length==0 ? (s.Latest.Length==0 ? "—" : T("Доступна ","Available ")+s.Latest) :
                s.Update==null ? s.Text+" · "+T("не проверено","unchecked") : s.Text;
            label.Text=text;
            var tip=s.Update switch {
                true=>T("Есть обновление","Update available"),
                false=>T("Версия актуальна","Up to date"),
                _=>T("Версия не сверена","Version not compared")
            };
            ToolTip.SetTip(row,tip+" · "+text);
            check.IsEnabled=!Session.Busy;
        });
        return row;
    }

    internal static Button ActionButton(string logo,string initial,Func<Task> run)
    {
        var button=Ui.Btn(initial,()=>_=run(),"run");
        Watch(()=>{
            var s=ComponentUpdates.Get(Key(logo));
            var external=logo=="strata" && LocalAiKit.StrataTerminal is {} path && path!=LocalAiKit.StrataPortable;
            var installed=logo=="llama" ? LocalServer.LlamaExe!=null : s.Installed.Length!=0;
            Ui.SetLabel(button,Lang.T(s.Update==true?"ОБНОВИТЬ":installed?"ПЕРЕУСТАНОВИТЬ":initial));
            if(logo=="llama" && installed)
                Ui.SetLabel(button,s.Update==false ? T("АКТУАЛЬНО","UP TO DATE") : Lang.T("ОБНОВИТЬ"));
            button.IsVisible=!external;
            button.IsEnabled=!Session.Busy && !external && (logo!="llama" || !installed || s.Update==true);
        });
        return button;
    }

    static void Watch(Action paint)
    {
        ComponentUpdates.Changed+=()=>Session.UI(paint);
        Versions.Changed+=()=>Session.UI(paint);
        Session.BusyChanged+=paint;
        Lang.Changed+=paint;
        paint();
    }
}
