using System;
using System.IO;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using AudionSystemManager.Core;

namespace AudionSystemManager.Views;

/// <summary>ABOUT: what this is, where it takes what it installs, the settings, the keys, the licence.</summary>
public sealed class AboutView : UserControl
{
    readonly Image _lockup = new() { Width = 189, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform };

    public static string Version
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? "0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    public AboutView()
    {
        var title = Ui.Text(MainWindow.ProgramName + " " + Version, "big");

        Control Site(string text, string url, string tip, string icon) => Ui.Btn(text, () => Exec.Open(url), "small link", tip, icon);
        var sites = Ui.Wrap(
            Site("AUDION.DEV", "https://audion.dev", "Сайт Audion: приложения и загрузки.", "external-link"),
            Site("TENSIONIX.COM", "https://tensionix.com", "Сайт Tensionix — автора программы.", "external-link"),
            Site("GITHUB", "https://github.com/Tensionix", "Tensionix на GitHub: исходные тексты и релизы.", "brand:github"));

        Control Link(string text, string url, string tip, string icon) => Ui.Btn(text, () => Exec.Open(url), "small link", tip, icon);
        var sources = Ui.VStack(6,
            Ui.Text("Откуда берётся:", "caption"),
            Ui.Wrap(
                Link("POWERSHELL", "https://github.com/PowerShell/PowerShell/releases", "PowerShell 7: релизы на GitHub (MSI и zip), суммы — hashes.sha256 релиза.", "brand:github"),
                Link("WINDOWS TERMINAL", "https://github.com/microsoft/terminal/releases", "Windows Terminal: релизы на GitHub (портативный zip); установленный — из Магазина Windows через WinGet.", "brand:github"),
                Link("PYTHON.ORG", "https://www.python.org/downloads/windows/", "Python: установщик и полный архив с python.org.", "external-link"),
                Link("VS CODE", "https://code.visualstudio.com/Download", "VS Code: сервис обновлений Microsoft (версия, адрес и сумма SHA-256).", "external-link"),
                Link("GIT FOR WINDOWS", "https://github.com/git-for-windows/git/releases", "Git for Windows: релизы на GitHub (установщик и PortableGit), суммы — из описания файлов релиза.", "brand:github"),
                Link("GITHUB CLI", "https://github.com/cli/cli/releases", "GitHub CLI: релизы на GitHub (MSI и zip), суммы — checksums.txt релиза.", "brand:github"),
                Link("CASCADIA", "https://github.com/microsoft/cascadia-code/releases", "Шрифт Cascadia: релизы на GitHub.", "brand:github"),
                Link("CLAUDE CODE", "https://code.claude.com/docs", "Claude Code: установщик Anthropic claude.ai/install.ps1.", "external-link"),
                Link("CODEX", "https://developers.openai.com/codex/cli", "Codex: установщик OpenAI chatgpt.com/codex/install.ps1.", "external-link"),
                Link("GROK BUILD", "https://x.ai/cli", "Grok Build: установщик xAI x.ai/cli/install.ps1.", "external-link"),
                Link("ANTIGRAVITY CLI", "https://antigravity.google/docs/install/", "Antigravity CLI: установщик Google antigravity.google/cli/install.ps1.", "external-link")));

        var about = Ui.Card("О ПРОГРАММЕ", Ui.VStack(8,
                _lockup,
                title,
                Ui.Note("Одно окно для рабочего окружения разработчика на Windows: PowerShell 7, Windows Terminal, Python 3.12–3.14, VS Code, Git с GitHub CLI — каждый установленным в систему или портативной папкой, " +
                        "со всеми опциями, которых не даёт менеджер пакетов, и с настройками Audion; и агенты в консоли — Claude Code, Codex, Grok Build, Antigravity CLI — со входом по подписке. " +
                        "Скачать, установить, развернуть, обновить, войти — кнопкой, без чёрного окна и ключей командной строки."),
                Ui.Note("Программа ничего не собирает и никуда не отправляет. Она обращается только к источникам самих программ — GitHub, python.org, сервису обновлений Microsoft, WinGet, установщикам агентов — узнать версии и скачать их; " +
                        "меняет только то, о чём вы попросили кнопкой, и спрашивает права администратора только для установки на всю машину. Всё, что она делает, записывается в журнал."),
                sources),
            "Скачанное лежит в папке Download, портативные сборки — в Portable (или там, где вы указали), настройки — в config рядом с программой: папку можно унести на другую машину целиком.",
            right: sites);

        var checkOnStart = Ui.Chip("ПРОВЕРЯТЬ ВЕРСИИ ПРИ ЗАПУСКЕ", "При запуске узнавать последние версии у GitHub, python.org, Microsoft и авторов агентов (ответ хранится шесть часов). Выключите — и программа не обратится к сети, пока вы сами не нажмёте ПРОВЕРИТЬ.", true);
        checkOnStart.IsChecked = Session.Settings.CheckOnStart;
        checkOnStart.Click += (_, _) => { Session.Settings.CheckOnStart = checkOnStart.IsChecked == true; Session.Settings.Save(); };
        var presets = Ui.Btn("ПАПКА НАСТРОЕК AUDION", () => Exec.Open(Paths.Presets), "small", "Открыть Presets: настройки Windows Terminal и VS Code и списки расширений, которые переносит программа. Их можно править: что в файлах, то и переносится.", "folder-open");
        var font = new Ui.ChipGroup(new (string, string, string?)[] { ("-1", "a", "Мельче"), ("0", "A", "Обычный размер шрифта"), ("1", "A+", "Крупнее") }, Session.Settings.FontStep.ToString());
        font.Changed += id => { Session.Settings.FontStep = int.Parse(id); Session.Settings.Save(); App.SetFontStep(Session.Settings.FontStep); };
        font.Panel.VerticalAlignment = VerticalAlignment.Center;
        var settings = Ui.Card("НАСТРОЙКИ", Ui.VStack(10,
                Ui.HStack(10, Ui.Text("Размер шрифта:", "caption"), font.Panel),
                Ui.Wrap(checkOnStart, presets)),
            "Настройки программы хранятся в config\\settings.json рядом с ней.");

        var keys = Ui.Card("КЛАВИШИ", Ui.VStack(4,
                Key("F1", "документация"), Key("Ctrl+1 … 6", "разделы POWERSHELL 7, TERMINAL, PYTHON, VS CODE, GIT, AI CLI"), Key("Ctrl+7, Ctrl+8", "ЗАГРУЗКИ, ABOUT"),
                Key("Ctrl+J", "журнал"), Key("Esc", "назад к разделу")));

        var licence = Ui.Card("ЛИЦЕНЗИЯ И ТОВАРНЫЙ ЗНАК", Ui.VStack(8,
                Ui.HStack(10, Ui.Text(MainWindow.ProgramName + " © 2026 Tensionix", "big"), Ui.Text("Apache License 2.0", "caption")),
                Ui.Note("Программа распространяется по лицензии Apache 2.0: её можно использовать, изменять и распространять на условиях лицензии; полный текст — в файле LICENSE рядом с программой."),
                Ui.Note("«Audion» и знак Audion — товарные знаки автора (Tensionix). Лицензия Apache 2.0 (раздел 6) не даёт права использовать это название и знак: копия или изменённая версия программы не должна выдаваться за Audion."),
                Ui.Wrap(Ui.Btn("ЛИЦЕНЗИЯ", () => OpenRootFile("LICENSE"), "small link", "Открыть текст лицензии Apache 2.0 (файл LICENSE).", "file-text"),
                        Ui.Btn("NOTICE", () => OpenRootFile("NOTICE"), "small link", "Открыть уведомление об авторстве, товарном знаке и чужих программах (файл NOTICE).", "file-text"))),
            "PowerShell, Windows Terminal, Python, VS Code, Git, GitHub CLI, Cascadia и агенты в консоли скачиваются у своих авторов по вашей кнопке и ставятся со своими лицензиями; программа лишь скачивает, ставит и настраивает их.");

        // the program on the left; on the right what can be set in it, its keys and its licence
        foreach (var card in new Control[] { settings, keys, licence }) Columns.SetRight(card, true);
        Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = new StackPanel { Margin = new Thickness(14, 12, 18, 14), Spacing = 12, Children = { new Columns { Children = { about, settings, keys, licence } } } },
        };
        ActualThemeVariantChanged += (_, _) => UpdateLockup();
        AttachedToVisualTree += (_, _) => UpdateLockup();
    }

    static Control Key(string key, string what)
    {
        var cap = new Border { Child = new TextBlock { Text = key, FontWeight = FontWeight.SemiBold }, VerticalAlignment = VerticalAlignment.Center };
        cap.Classes.Add("kbd"); cap.Classes.Add("pxbox");
        if (cap.Child is TextBlock word) { word.VerticalAlignment = VerticalAlignment.Center; PixelGrid.Word(word); }
        return Ui.HStack(10, cap, Ui.Text(what));
    }

    static void OpenRootFile(string name)
    {
        var path = Path.Combine(Paths.Root, name);
        if (File.Exists(path)) Exec.OpenText(path);
        else Session.Notify(Lang.F("Файла нет: {0}", path), Level.Warn);
    }

    void UpdateLockup() => _lockup.Source = Load(ActualThemeVariant == ThemeVariant.Light ? "Audion_Logo_Light_1600.png" : "Audion_Logo_Dark_1600.png");

    static Bitmap? Load(string name)
    {
        try { return new Bitmap(AssetLoader.Open(new Uri("avares://AudionSystemManager/Assets/brand/" + name))); }
        catch { return null; }
    }
}
