using System.Diagnostics;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;
using Avalonia.Controls;

namespace AudionSystemManager.Views;

internal static class RemoveApp
{
    internal static Button Button(string id,string name)
    {
        var b=Ui.Btn("УДАЛИТЬ",()=>_=Confirm(),"small danger");
        void Refresh()
        {
            b.IsEnabled=!Session.Busy;
            if(id=="llama") b.IsVisible=ComponentUpdates.Get("engine.llama.winget").Installed!="" && LlamaUpdate.Key=="engine.llama.winget";
            else if(id=="vscode") b.IsVisible=VsCodeKit.SystemExe()!=null;
            else b.IsVisible=ComponentUpdates.Get("ide."+id).Installed!="";
        }
        ComponentUpdates.Changed+=()=>Session.UI(Refresh);
        Session.BusyChanged+=Refresh;
        Refresh();
        async Task Confirm()
        {
            if(Session.Busy) return;
            try
            {
                var target=WindowsApps.Target(id);
                bool en=Lang.Code=="en";
                if(id=="llama")
                {
                    var version=LlamaUpdate.WingetVersion();
                    if(version=="" || File.Exists(LlamaUpdate.Exe)) return;
                    if(await Dialogs.Confirm(Session.Owner!,"WinGet · ggml.llamacpp · "+version+"\n"+
                        (en?"Uninstall the Windows package?":"Удалить пакет Windows?"),en?"UNINSTALL":"УДАЛИТЬ",true))
                        await Session.RunAsync(name,async (_,stop,ct)=>{
                            var winget=TerminalKit.Winget() ?? throw new IOException("WinGet");
                            ct.ThrowIfCancellationRequested();
                            if(File.Exists(LlamaUpdate.Exe) || LlamaUpdate.WingetVersion()!=version)
                                throw new IOException("Package changed");
                            stop(false);
                            var result=await Exec.RunAsync(winget,new[]{"uninstall","--id","ggml.llamacpp","--exact","--source","winget"},Log.Raw);
                            if(!result.Ok || LlamaUpdate.WingetVersion()!="") throw new IOException("WinGet · "+result.Code);
                        });
                    return;
                }
                if(id=="herdr")
                {
                    if(await Task.Run(HerdrRemoval.Plan) is not {} receipt)
                    {
                        await Dialogs.Info(Session.Owner!,HerdrRemoval.Folder+"\n"+(en?
                            "No matching installation record. Inspect the folder manually.":
                            "Нет совпадающей описи установки. Проверь содержимое папки вручную."));
                        return;
                    }
                    if(await Dialogs.Confirm(Session.Owner!,HerdrRemoval.Folder+"\n"+(en?
                        "Recycle Herdr App and remove its managed PATH entry? The shared herdr-core stays installed.":
                        "Переместить Herdr App в Корзину и убрать добавленный путь из PATH? Общий herdr-core останется."),
                        en?"REMOVE":"УДАЛИТЬ",true))
                        await Session.RunAsync(name,(_,stop,ct)=>{
                            ct.ThrowIfCancellationRequested();
                            stop(false);
                            HerdrRemoval.Remove(receipt);
                            return Task.CompletedTask;
                        });
                    return;
                }
                var warning=id=="strata-desktop" ? StrataDesktop.RemovalWarning(LocalAiKit.StrataTerminal,StrataDesktop.Bundled,en) : "";
                var heading=name+(warning=="" ? "" : "\n\n"+warning+"\n");
                if(target==null)
                {
                    if(await Dialogs.Confirm(Session.Owner!,heading+"\n"+(en?
                        "No unique supported uninstaller. Open Windows Installed apps to select the program manually?":
                        "Не удалось однозначно выбрать штатный деинсталлятор. Открыть список установленных приложений Windows для ручного выбора?"),
                        en?"OPEN":"ОТКРЫТЬ")) Exec.Open("ms-settings:appsfeatures");
                    return;
                }
                var exe=target.Value;
                if(!await Dialogs.Confirm(Session.Owner!,heading+"\n"+exe.Path+" "+exe.Arguments+"\n\n"+(en?
                    "Start the program's uninstaller? Check its options to keep your data.":
                    "Запустить штатное удаление? Проверь опции в окне деинсталлятора, чтобы сохранить личные данные."),
                    en?"UNINSTALL":"УДАЛИТЬ",true)) return;
                await Session.RunAsync(name,async (_,stop,ct)=>{
                    ct.ThrowIfCancellationRequested();
                    if(id=="strata-desktop") StrataDesktop.RequireStopped();
                    if(WindowsApps.Target(id)!=exe) throw new IOException("Uninstaller changed");
                    stop(false);
                    if(id=="strata-desktop")
                    {
                        if(warning!="") Log.Warn(warning);
                        Log.Info(en?"Waiting for the Strata Desktop uninstall wizard to finish…":"Жду завершения мастера удаления Strata Desktop…");
                    }
                    using var setup=Process.Start(new ProcessStartInfo(exe.Path,exe.Arguments)
                        {UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(exe.Path)!}) ?? throw new IOException(exe.Path);
                    var removed=id=="strata-desktop"
                        ? await StrataRemoval.WaitAsync(setup,Path.GetDirectoryName(exe.Path)!,()=>WindowsApps.Find(id).Any())
                        : await RemovedAsync(setup,id);
                    if(!removed)
                        throw new IOException(name+(en?" · removal not confirmed":" · удаление не подтверждено"));
                    else Log.Ok(name+(en?" · removed":" · удалено"));
                });
            }
            catch(Exception e){Log.Warn(e.Message);}
        }
        return b;
    }

    static async Task<bool> RemovedAsync(Process setup,string id)
    {
        await setup.WaitForExitAsync();
        return setup.ExitCode==0 && !WindowsApps.Find(id).Any();
    }
}
