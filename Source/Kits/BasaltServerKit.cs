using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AudionSystemManager.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;

namespace AudionSystemManager.Kits;

public static partial class BasaltServerKit
{
    public const string ModelId = "audion-basalt";
    public const string KeyVariable = "AUDION_BASALT_API_KEY";
    const string WorkerArgument = "--basalt-worker";
    const string StartupArguments = WorkerArgument + " --at-logon";
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public sealed record Plan(string Data, string ModelFile, int Port = BasaltKit.Port, string Address = "",
        int NetworkPort = 8080, string[]? Clients = null, bool AutoStart = false, int? Context = null)
    {
        [JsonIgnore] public Uri LocalApi => new UriBuilder("http", "127.0.0.1", Port, "/v1").Uri;
        [JsonIgnore] public Uri Api => Address.Length == 0 ? LocalApi : new UriBuilder("http", Address, NetworkPort, "/v1").Uri;
    }

    public sealed record Check(Plan Plan, BasaltKit.Model Model, BasaltKit.Weights Weights, string Gpu, long Free, bool ExistingSize);
    public sealed record State(int Pid, string Phase, string Error = "");

    static string Id => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Paths.Root.TrimEnd('\\').ToUpperInvariant())))[..16];
    static string Signal => @"Local\AudionBasalt-" + Id;
    static string Rule => "AudionBasalt-" + Id;
    static string App => Path.Combine(Paths.App, "AudionSystemManager.exe");
    static string Config => Path.Combine(Paths.Config, "basalt-server.json");
    static string Report => Path.Combine(Paths.State, "basalt-server.json");
    static string PowerShell => Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
    static string KeyFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Audion", "Basalt", Id);
    static string KeyFile => Path.Combine(KeyFolder, "api-key.txt");

    public static bool Running
    {
        get { using var stop = OpenSignal(); return stop != null; }
    }

    static EventWaitHandle? OpenSignal() => EventWaitHandle.TryOpenExisting(Signal, out var signal) ? signal : null;

    public static Plan? Saved() => File.Exists(Config) ? ReadPlan(Config) : null;

    public static Plan ReadPlan(string path) => JsonSerializer.Deserialize<Plan>(File.ReadAllText(path), Json)
        ?? throw new InvalidDataException(Lang.T("План сервера пуст."));

    public static State Status()
    {
        if (!File.Exists(Report)) return new(0, "stopped");
        try
        {
            using var stream = new FileStream(Report, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return JsonSerializer.Deserialize<State>(stream, Json) ?? new(0, "stopped");
        }
        catch (IOException) { return new(0, "stopped"); }
        catch (JsonException) { return new(0, "stopped"); }
    }

    internal static IPAddress PrivateAddress(string value)
    {
        if (IPAddress.TryParse(value, out var address) && address.AddressFamily == AddressFamily.InterNetwork &&
            address.ToString() == value)
        {
            var bytes = address.GetAddressBytes();
            if (bytes[0] == 10 || bytes[0] == 172 && bytes[1] is >= 16 and <= 31 ||
                bytes[0] == 192 && bytes[1] == 168 || bytes[0] == 100 && bytes[1] is >= 64 and <= 127)
                return address;
        }
        throw new InvalidOperationException(Lang.T("Укажи частный IPv4 LAN или VPN."));
    }

    public static string[] Addresses() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
        .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
        .Where(item => item.Address.AddressFamily == AddressFamily.InterNetwork)
        .Select(item => item.Address.ToString()).Where(IsPrivateAddress).Distinct().Order().ToArray();

    static bool IsPrivateAddress(string address)
    {
        try { _ = PrivateAddress(address); return true; }
        catch (InvalidOperationException) { return false; }
    }

    static BasaltKit.Model Model(Plan plan)
    {
        var model = BasaltKit.Models.SingleOrDefault(item => item.File == plan.ModelFile)
            ?? throw new InvalidDataException(Lang.T("Выбери модель из списка Basalt."));
        var context = plan.Context ?? model.Context;
        WorkspacePlan.CheckContext(context);
        return model with { Context = context };
    }

    static Plan Validate(Plan plan)
    {
        _ = Model(plan);
        var data = plan.Data?.Trim() ?? "";
        _ = LocalAiStorage.DataDrive(data);
        if (plan.Port is < 1 or > 65535 || plan.NetworkPort is < 1 or > 65535)
            throw new InvalidOperationException(Lang.T("Укажи порты от 1 до 65535."));
        var address = plan.Address?.Trim() ?? "";
        var clients = address.Length == 0 ? Array.Empty<string>() :
            (plan.Clients ?? Array.Empty<string>()).Select(ip => PrivateAddress(ip.Trim()).ToString()).Distinct().ToArray();
        if (address.Length != 0 && (!Addresses().Contains(address) || clients.Length == 0))
            throw new InvalidOperationException(Lang.T("Выбери IPv4 этого ПК и укажи IPv4 хотя бы одного клиента LAN или VPN."));
        return plan with { Data = Path.GetFullPath(data), Address = address, Clients = clients };
    }

    static string WeightPath(Plan plan) => Path.Combine(plan.Data, "Basalt", Model(plan).File);

    public static async Task<Check> InspectAsync(Plan plan, CancellationToken cancel)
    {
        plan = Validate(plan);
        var model = Model(plan);
        var gpu = (await BasaltKit.GpuAsync(cancel)).Split('|', 2)[1];
        var path = WeightPath(plan);
        var disk = LocalAiStorage.DataDrive(path);
        var weights = await BasaltKit.MetadataAsync(model, cancel);
        var file = new FileInfo(path);
        return new(plan, model, weights, gpu, disk.AvailableFreeSpace, file.Exists && file.Length == weights.Size);
    }

    public static async Task ApplyAsync(Plan plan, Settings settings, Progress progress, Action<bool> stoppable, CancellationToken cancel)
    {
        using var edit = new FileStream(Path.Combine(Paths.State, "basalt-setup.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (Running || BasaltKit.Running) throw new InvalidOperationException(Lang.T("Сначала останови Basalt."));
        var check = await InspectAsync(plan, cancel);
        plan = check.Plan;
        var previous = Saved();
        if (!check.ExistingSize && check.Free < check.Weights.Size)
            throw new IOException(Lang.F("Для модели нужно {0:N1} ГБ. Свободно {1:N1} ГБ.", check.Weights.Size / 1e9, check.Free / 1e9));
        if (PythonKit.ExecutableFor(settings, "3.12") == null)
        {
            Log.Step("Python 3.12 · portable");
            settings = new Settings { PythonLine = "3.12", Folders = new(settings.Folders), Options = new(settings.Options) };
            await PythonKit.DeployAsync(settings, progress, cancel);
        }
        if (!BasaltKit.Ready) await BasaltKit.InstallAsync(settings, progress, stoppable, cancel);
        Log.Step(check.Model.Name);
        await BasaltKit.DownloadModelAsync(check.Model, check.Weights, plan.Data, progress, cancel);
        EnsureKey();
        if (plan.Address.Length != 0 || !string.IsNullOrEmpty(previous?.Address))
            await FirewallAsync(plan, stoppable, cancel);
        SafeFile.WriteAllText(Config, JsonSerializer.Serialize(plan, Json));
        await StartAsync(cancel);
        await SetAutoStartAsync(plan.AutoStart, cancel);
    }

    static void EnsureKey()
    {
        var owner = WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("Windows user SID");
        var folder = new DirectoryInfo(KeyFolder);
        if (folder.Exists && folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Basalt key directory");
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(true, false);
        foreach (var sid in new[] { owner, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
            security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        if (folder.Exists) folder.SetAccessControl(security);
        else folder.Create(security);
        if (File.Exists(KeyFile)) { _ = ReadKey(); return; }
        using var key = new FileStream(KeyFile, FileMode.CreateNew);
        key.Write(Encoding.ASCII.GetBytes(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) + "\r\n"));
    }

    internal static string ReadKey()
    {
        var file = new FileInfo(KeyFile);
        if (!file.Exists || file.Length > 100 || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException(Lang.T("Ключ Basalt недоступен. Примени настройки сервера."));
        var key = File.ReadAllText(KeyFile).Trim();
        return key.Length == 64 && key.All(Uri.IsHexDigit) ? key : throw new InvalidDataException(Lang.T("Файл ключа Basalt повреждён."));
    }

    static string Quote(string value) => "'" + value.Replace("'", "''") + "'";
    static string Encode(string code) => Convert.ToBase64String(Encoding.Unicode.GetBytes("$ErrorActionPreference = 'Stop'\n" + code));

    static async Task FirewallAsync(Plan plan, Action<bool> stoppable, CancellationToken cancel)
    {
        var lookup = "$rule = Get-NetFirewallRule -Name " + Quote(Rule) + " -ErrorAction SilentlyContinue\n";
        var arguments = $"-Enabled True -Direction Inbound -Action Allow -Profile Any -Protocol TCP -LocalPort {plan.NetworkPort} " +
            $"-LocalAddress {Quote(plan.Address)} -RemoteAddress {string.Join(",", plan.Clients!.Select(Quote))} -Program {Quote(App)} -EdgeTraversalPolicy Block";
        var command = plan.Address.Length == 0 ? "if ($rule) { $rule | Remove-NetFirewallRule }" :
            $"if ($rule) {{ $rule | Set-NetFirewallRule {arguments} | Out-Null }} " +
            $"else {{ New-NetFirewallRule -Name {Quote(Rule)} -DisplayName 'Audion Dev Manager · Basalt API' {arguments} | Out-Null }}";
        cancel.ThrowIfCancellationRequested();
        stoppable(false);
        try
        {
            var code = await Exec.RunElevatedAsync(PowerShell, "-NoLogo -NoProfile -NonInteractive -EncodedCommand " + Encode(lookup + command));
            if (code != 0) throw new InvalidOperationException(Lang.F("Правило API в брандмауэре не применено · код {0}.", code));
        }
        finally { stoppable(true); }
    }

    static async Task SetAutoStartAsync(bool enable, CancellationToken cancel)
    {
        var link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Rule + ".lnk");
        if (!enable && !File.Exists(link)) return;
        var create = "$shell = New-Object -ComObject WScript.Shell\n" + $"$link = $shell.CreateShortcut({Quote(link)})\n";
        var ifForeign = $"if ($link.TargetPath -and ($link.TargetPath -ne {Quote(App)} -or $link.Arguments -ne {Quote(StartupArguments)})) {{ exit 2 }}\n";
        var edit = enable ? $"$link.TargetPath = {Quote(App)}\n$link.Arguments = {Quote(StartupArguments)}\n$link.WorkingDirectory = {Quote(Paths.Root)}\n$link.Save()" :
            $"Remove-Item -LiteralPath {Quote(link)}";
        var result = await Exec.RunAsync(PowerShell, new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand", Encode(create + ifForeign + edit) },
            cancel: cancel, timeoutMs: 12000);
        if (!result.Ok) throw new InvalidOperationException(Lang.T("Не удалось сохранить настройку автозапуска Basalt."));
    }

    public static async Task StartAsync(CancellationToken cancel)
    {
        if (Running || BasaltKit.Running) throw new InvalidOperationException(Lang.T("Basalt уже запущен."));
        _ = Saved() ?? throw new InvalidOperationException(Lang.T("Сначала примени настройки сервера."));
        using var process = Process.Start(new ProcessStartInfo(App, WorkerArgument)
            { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Paths.Root })
            ?? throw new InvalidOperationException(Lang.T("Basalt не удалось запустить."));
        try
        {
            while (!process.HasExited)
            {
                var status = Status();
                if (status.Pid == process.Id && status.Phase == "ready") return;
                await Task.Delay(350, cancel);
            }
            throw new InvalidOperationException(Status() is { } result && result.Pid == process.Id && result.Error.Length > 0
                ? result.Error : Lang.T("Сервер Basalt завершил запуск с ошибкой."));
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) await StopAsync(CancellationToken.None);
            throw;
        }
    }

    public static async Task StopAsync(CancellationToken cancel)
    {
        using (var signal = OpenSignal()) signal?.Set();
        for (var i = 0; i < 80 && Running; i++) await Task.Delay(250, cancel);
        if (Running) throw new TimeoutException(Lang.T("Basalt завершает работу. Проверь журнал."));
    }

    static void Record(string phase, string error = "") =>
        SafeFile.WriteAllText(Report, JsonSerializer.Serialize(new State(Environment.ProcessId, phase, error), Json));

    public static async Task<int> RunWorkerAsync(bool atLogon = false)
    {
        if (atLogon && Saved()?.AutoStart != true) return 0;
        using var signal = new EventWaitHandle(false, EventResetMode.ManualReset, Signal, out var created);
        if (!created) return 1;
        using var stop = new CancellationTokenSource();
        var watch = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => stop.Cancel(), null, Timeout.Infinite, true);
        WebApplication? gateway = null;
        var phase = "stopped";
        var error = "";
        try
        {
            Record("starting");
            var plan = Validate(Saved() ?? throw new InvalidDataException(Lang.T("Сначала примени настройки сервера.")));
            var key = ReadKey();
            using (var startup = CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
            {
                startup.CancelAfter(TimeSpan.FromMinutes(8));
                await BasaltKit.StartAsync(Model(plan), plan.Data, plan.Port, KeyFile, key, startup.Token);
                await ProveGenerationAsync(plan.LocalApi, key, startup.Token);
                if (plan.Address.Length != 0)
                {
                    var host = PrivateAddress(plan.Address);
                    gateway = BasaltApiGateway.Create(host, plan.NetworkPort, plan.Port,
                        plan.Clients!.Select(PrivateAddress).Append(host).ToHashSet(), key);
                    await gateway.StartAsync(startup.Token);
                    if (!(await LocalAiKit.ModelsAsync(plan.Api, startup.Token, key)).Contains(ModelId))
                        throw new InvalidDataException(Lang.T("Модель не видна через сетевой API."));
                }
            }
            Record("ready");
            Log.Ok(plan.Api.AbsoluteUri);
            while (BasaltKit.Running) await Task.Delay(1000, stop.Token);
            throw new InvalidOperationException(Lang.T("Процесс Basalt завершился."));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception ex)
        {
            phase = "failed";
            error = ex is OperationCanceledException ? Lang.T("Модель Basalt не ответила за время запуска.") : ex.Message;
            Log.Error(error);
        }
        finally
        {
            watch.Unregister(null);
            try
            {
                if (gateway != null)
                {
                    using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                    try { await gateway.StopAsync(shutdown.Token); }
                    catch (OperationCanceledException) { }
                    await gateway.DisposeAsync();
                }
            }
            finally { BasaltKit.Stop(); Record(phase, error); }
        }
        return phase == "failed" ? 1 : 0;
    }

    static async Task ProveGenerationAsync(Uri endpoint, string key, CancellationToken cancel)
    {
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
            { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 1024 * 1024 };
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint.AbsoluteUri + "/chat/completions");
        request.Headers.Authorization = new("Bearer", key);
        var message = new
        {
            model = ModelId, messages = new[] { new { role = "user", content = "Reply with OK." } }, max_tokens = 16, stream = false,
        };
        request.Content = new StringContent(JsonSerializer.Serialize(message), Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, cancel);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancel));
        if (!body.RootElement.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
            throw new InvalidDataException(Lang.T("Basalt открыл API, но не вернул результат генерации."));
    }
}
