using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Views;

public sealed class IdeView : ScrollViewer
{
    internal Button Removal { get; }

    public IdeView(IdeKit.Product product)
    {
        var state = Ui.Note("");
        var latest = Ui.Note("");
        var check = Ui.Btn("ПРОВЕРИТЬ", () => _ = Session.RunAsync(product.Name, (_, _, cancel) => IdeKit.CheckAsync(product, cancel)), "small");
        var openSite = Ui.Btn("САЙТ", () => Exec.Open(product.Site), "small");
        Removal=RemoveApp.Button(product.Id,product.Name);
        var cards=Ui.VStack(12);
        if (product.Id=="bb")
        {
            cards.Children.Add(Ui.Card("BB",Ui.HStack(12,state,latest),right:Ui.HStack(8,check,openSite)));
            cards.Children.Add(BbControls.Browser());
            cards.Children.Add(BbControls.Recommendations());
        }
        else
        {
            cards.Children.Add(Ui.Text(product.Name,"big"));
            cards.Children.Add(Ui.Card("СОСТОЯНИЕ", Ui.VStack(7, state, latest, Ui.Wrap(check, openSite))));
            cards.Children.Add(Ui.Card("В СИСТЕМУ", Ui.Note(Description(product.Id))));
        }

        Button? archive = null, deploy = null, openFolder = null;
        if (product.Portable.Length > 0)
        {
            archive = Ui.Btn("СКАЧАТЬ ZIP", () => Download(true), "small");
            deploy = Ui.Btn("РАЗВЕРНУТЬ", () => Install(true), "run");
            openFolder = Ui.Btn("ПАПКА", () => Exec.Open(IdeKit.PortableFolder(product)), "small");
            cards.Children.Add(Ui.Card("ПОРТАТИВНО", Ui.VStack(7, Ui.Note(IdeKit.PortableFolder(product)),
                Ui.Note("Настройки портативной копии хранятся в папке data."), Ui.Wrap(archive, deploy, openFolder))));
        }

        Content = cards;
        cards.Margin = new Thickness(18, 14);
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        AttachedToVisualTree += (_, _) => Refresh();
        Session.Refresh += Refresh;
        Versions.Changed += () => Session.UI(Refresh);
        ComponentUpdates.Changed += () => Session.UI(Refresh);
        Session.BusyChanged += Refresh;
        Lang.Changed += Refresh;
        Refresh();

        void Refresh()
        {
            var current = ComponentUpdates.Get(IdeKit.VersionKey(product,false));
            Removal.IsVisible=current.Installed.Length>0;
            state.Text = current.Installed.Length == 0 ? Lang.T("не установлен") : Lang.F("Установлен {0} {1}.", product.Name, current.Installed);
            var published = IdeKit.LatestVersion(product, false);
            latest.Text = Lang.F("Последняя версия: {0}", published.Length == 0 ? Lang.T("не проверена") : published);
            check.IsEnabled = !Session.Busy;
            if (archive is not null) archive.IsEnabled = !Session.Busy;
            if (deploy is not null)
            {
                deploy.IsEnabled = !Session.Busy;
                var have=IdeKit.FileState(Path.Combine(IdeKit.PortableFolder(product),product.Exe)).Version;
                Ui.SetLabel(deploy,Lang.T(have.Length > 0 ? "ОБНОВИТЬ" : "РАЗВЕРНУТЬ"));
                if (Versions.Newer(have,IdeKit.LatestVersion(product,true)) == false) deploy.IsEnabled = false;
            }
            if (openFolder is not null) openFolder.IsEnabled = Directory.Exists(IdeKit.PortableFolder(product));
        }

        void Download(bool portable) => _ = Session.RunAsync(Lang.F("{0}: скачать", product.Name), async (progress, _, cancel) =>
            Log.Ok(await IdeKit.DownloadAsync(product, portable, progress, cancel)));

        void Install(bool portable) => _ = Session.RunAsync(Lang.F("{0}: установить", product.Name),
            (progress, stop, cancel) => IdeKit.InstallAsync(product, portable, progress, stop, cancel));
    }

    static string Description(string id) => id switch
    {
        "bb" => "Альфа для Windows x64. Для работы нужен Git for Windows.",
        "passenger" => "Среда C# и .NET. Для проектов требуется .NET SDK.",
        "herdr" => "Настольный Herdr для Windows x64. При необходимости устанавливается herdr-core.",
        _ => "Официальный установщик Windows x64 из стабильного канала.",
    };
}
