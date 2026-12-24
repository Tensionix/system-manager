using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

public static class HypervisorKit
{
    static readonly string[] Features = { "VirtualMachinePlatform", "HypervisorPlatform", "Microsoft-Hyper-V-All", "Containers-DisposableClientVM" };
    internal static readonly string[] Actions = { "wsl", "coexist", "native-vm", "hyperv-on", "hyperv-off", "sandbox-on", "sandbox-off", "restore" };
    sealed record Saved(string Launch, Dictionary<string, bool> Components);

    public static async Task StatusAsync(CancellationToken cancel)
    {
        const string script = """
            $ProgressPreference = 'SilentlyContinue'
            [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
            $computer = Get-CimInstance Win32_ComputerSystem -ErrorAction SilentlyContinue
            if ($computer) { "HypervisorPresent: $($computer.HypervisorPresent)" }
            $names = 'Microsoft-Windows-Subsystem-Linux','VirtualMachinePlatform','HypervisorPlatform','Microsoft-Hyper-V-All','Containers-DisposableClientVM'
            try {
                $features = Get-CimInstance Win32_OptionalFeature -ErrorAction Stop
                foreach ($name in $names) {
                    $state = ($features | Where-Object Name -eq $name).InstallState
                    $label = switch ($state) { 1 { 'Enabled' }; 2 { 'Disabled' }; 3 { 'Absent' }; default { 'Unknown' } }
                    "$($name): $label"
                }
            } catch { 'Optional Windows features: unavailable' }
            try {
                $guard = Get-CimInstance -Namespace root\Microsoft\Windows\DeviceGuard -ClassName Win32_DeviceGuard -ErrorAction Stop
                'VBS: ' + (@('Off','Configured','Running')[$guard.VirtualizationBasedSecurityStatus])
                "Memory integrity running: $($guard.SecurityServicesRunning -contains 2)"
                "Credential Guard running: $($guard.SecurityServicesRunning -contains 1)"
            } catch { 'Device Guard: unavailable for this account' }
            """;
        var host = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var result = await Exec.RunAsync(host, new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand",
            Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) }, Log.Raw, cancel);
        if (!result.Ok) throw new InvalidOperationException(Lang.F("Диагностика гипервизора завершилась с кодом {0}.", result.Code));
    }

    public static async Task<int> ChangeAsync(string action)
    {
        if (!Exec.IsAdmin || !Actions.Contains(action)) return 1;
        try
        {
            var folder = Path.Combine(Paths.State, "hypervisor");
            Directory.CreateDirectory(folder);
            var latest = Path.Combine(folder, "last.json");
            if (action == "restore")
            {
                var previous = JsonSerializer.Deserialize<Saved>(File.ReadAllText(latest)) ?? throw new InvalidDataException(latest);
                if (previous.Launch is not ("" or "Auto" or "Off") || previous.Components.Keys.Any(key => !Features.Contains(key)))
                    throw new InvalidDataException(latest);
                foreach (var (component, state) in previous.Components) await Feature(component, state);
                await Launch(previous.Launch);
                return 0;
            }

            var launch = await Command("bcdedit.exe", "/enum", "{current}");
            var match = Regex.Match(launch, @"(?im)^\s*hypervisorlaunchtype\s+(Auto|Off)\s*$");
            var components = new Dictionary<string, bool>();
            foreach (var item in Features)
            {
                var result = await Call("dism.exe", "/Online", "/English", "/Get-FeatureInfo", "/FeatureName:" + item);
                if (!result.Ok) continue;
                var state = Regex.Match(result.Out, @"(?im)^\s*State\s*:\s*(Enabled|Disabled)\s*$");
                if (!state.Success) throw new InvalidOperationException(Lang.F("Незавершённое изменение компонента: {0}", item));
                components[item] = state.Groups[1].Value.Equals("Enabled", StringComparison.OrdinalIgnoreCase);
            }
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            await Command("bcdedit.exe", "/export", Path.Combine(folder, stamp + ".bcd"));
            var snapshot = JsonSerializer.Serialize(new Saved(match.Success ? match.Groups[1].Value : "", components));
            SafeFile.WriteAllText(Path.Combine(folder, stamp + ".json"), snapshot);
            SafeFile.WriteAllText(latest, snapshot);

            switch (action)
            {
                case "wsl" or "coexist":
                    await Feature("VirtualMachinePlatform", true);
                    if (action == "coexist") await Feature("HypervisorPlatform", true);
                    await Launch("Auto");
                    break;
                case "native-vm": await Launch("Off"); break;
                case "hyperv-on" or "hyperv-off": await Feature("Microsoft-Hyper-V-All", action == "hyperv-on"); break;
                case "sandbox-on" or "sandbox-off": await Feature("Containers-DisposableClientVM", action == "sandbox-on"); break;
            }
            return 0;
        }
        catch (Exception ex) { Log.Error(ex.Message); return 1; }
    }

    static async Task Launch(string state)
    {
        if (state.Length > 0) { await Command("bcdedit.exe", "/set", "{current}", "hypervisorlaunchtype", state); return; }
        var current = await Command("bcdedit.exe", "/enum", "{current}");
        if (current.Contains("hypervisorlaunchtype", StringComparison.OrdinalIgnoreCase))
            await Command("bcdedit.exe", "/deletevalue", "{current}", "hypervisorlaunchtype");
    }

    static async Task Feature(string name, bool enabled)
    {
        var args = new List<string> { "/Online", "/English", enabled ? "/Enable-Feature" : "/Disable-Feature", "/FeatureName:" + name, "/NoRestart" };
        if (enabled) args.Add("/All");
        var result = await Call("dism.exe", args.ToArray());
        if (result.Code is not (0 or 3010)) throw new InvalidOperationException($"DISM {name}: {result.Code}");
    }

    static async Task<string> Command(string file, params string[] args)
    {
        var result = await Call(file, args);
        if (!result.Ok) throw new InvalidOperationException($"{file}: {result.Code}");
        return result.Out;
    }

    static Task<ExecResult> Call(string file, params string[] args) => Exec.RunAsync(Path.Combine(Environment.SystemDirectory, file), args, Log.Raw);
}
