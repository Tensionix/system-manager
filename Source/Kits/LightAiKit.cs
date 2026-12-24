using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

public static class LightAiKit
{
    public static readonly IdeKit.Product Lemonade = new("lemonade", "Lemonade",
        "https://lemonade-server.ai/docs/server/", "lemonade-sdk/lemonade", "lemonade.msi");
    public const string OpenVinoDocs = "https://docs.openvino.ai/2026/get-started/install-openvino/install-openvino-genai.html";
    public const string OpenVinoModel = "https://huggingface.co/OpenVINO/Qwen3-0.6B-int4-ov";
    public const string LlamaModel = "https://huggingface.co/Qwen/Qwen3-1.7B-GGUF";
    internal static string OpenVinoFolder => Paths.PortableDefault("OpenVINO GenAI");

    public static async Task InstallLlamaAsync(Action<bool> stoppable, CancellationToken cancel)
    {
        if(File.Exists(LlamaUpdate.Exe)) throw new IOException("Portable llama.cpp · Local AI");
        if(LocalServer.LlamaExe!=null && LlamaUpdate.WingetVersion()=="") throw new IOException("llama.cpp · unknown package");
        var winget = TerminalKit.Winget() ?? throw new InvalidOperationException(Lang.T("WinGet не найден: поставьте «Установщик приложений» из Магазина Windows"));
        cancel.ThrowIfCancellationRequested();
        stoppable(false);
        var result = await Exec.RunAsync(winget, new[] { LocalServer.LlamaExe==null?"install":"upgrade", "--id", "ggml.llamacpp", "--exact", "--source", "winget",
            "--accept-source-agreements", "--accept-package-agreements", "--disable-interactivity" }, Log.Raw);
        if (!result.Ok) throw new InvalidOperationException(Lang.F("WinGet вернул код {0}.", result.Code));
    }

    public static async Task InstallOpenVinoAsync(Settings settings, CancellationToken cancel)
    {
        var python = PythonKit.ExecutableFor(settings, "3.12");
        if (python == null) throw new InvalidOperationException(Lang.T("Для OpenVINO GenAI нужен Python 3.12 из раздела «Среда»."));
        ComponentCare.CheckInstall(OpenVinoFolder);
        if(Exec.RunningFrom(OpenVinoFolder,"python","pythonw").Count>0)throw new IOException("OpenVINO · running");
        if(Directory.Exists(OpenVinoFolder) && ComponentCare.List("").Any(x=>x.Id=="engine.openvino" && x.Protection!=""))
            throw new IOException("OpenVINO · external environment");
        await Task.Run(()=>Kit.Deploy("OpenVINO",stage=>File.WriteAllText(Path.Combine(stage,"pyvenv.cfg"),""),
            OpenVinoFolder,"pyvenv.cfg",[],recycleOld:true,verify:()=>Prepare(python,cancel).GetAwaiter().GetResult()),cancel);
    }

    static async Task Prepare(string python,CancellationToken cancel)
    {
        var setup = await Exec.RunAsync(python, new[] { "-E", "-m", "venv", OpenVinoFolder }, Log.Raw, cancel);
        if (!setup.Ok) throw new InvalidOperationException(Lang.F("Подготовка Python завершилась с кодом {0}.", setup.Code));
        var venv = Path.Combine(OpenVinoFolder, "Scripts", "python.exe");
        var install = await Exec.RunAsync(venv, new[] { "-E", "-m", "pip", "--isolated", "install", "--upgrade", "--no-input",
            "--disable-pip-version-check", "--index-url", "https://pypi.org/simple", "openvino-genai" }, Log.Raw, cancel);
        if (!install.Ok) throw new InvalidOperationException(Lang.F("Установка OpenVINO GenAI завершилась с кодом {0}.", install.Code));
        var probe = await Exec.RunAsync(venv, new[] { "-I", "-B", "-c",
            "import openvino_genai; from importlib.metadata import version; print(version('openvino-genai'))" }, Log.Raw, cancel);
        if (!probe.Ok) throw new InvalidOperationException(Lang.T("OpenVINO GenAI не загрузился в тесте импорта Python."));
        Log.Ok(OpenVinoFolder);
    }
}
