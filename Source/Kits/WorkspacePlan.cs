using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

internal static class WorkspacePlan
{
    public const int DefaultContext = 16384;
    public const int MinContext = 2048, MaxContext = 1024 * 1024;
    public static readonly int[] ContextWindows =
        [MinContext, 4096, 8192, DefaultContext, 32768, 65536, 131072, 262144, 524288, MaxContext];
    public static bool ValidContext(int tokens) => tokens is >= MinContext and <= MaxContext;
    public static void CheckContext(int tokens)
    {
        if (!ValidContext(tokens)) throw new InvalidDataException($"Context: {MinContext}–{MaxContext}");
    }
    public sealed record Item(string Id, string Name);
    public sealed record Device(string Id, string Name, int Total = 0, int Free = 0, int Index = 0, bool BasaltCompatible = false);
    public sealed record Local(string Device, string Preset, string Harness, string Folder, int Context = DefaultContext, int Port = 8080,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ModelId = null);
    public sealed record Request(string Ide, string[] Cloud, string Leader, Local? Local = null, int Schema = 1);
    public sealed record FileSpec(string File, long Bytes, string Sha256);
    public sealed record Artifact(string Repository, string Revision, FileSpec Asset);
    public sealed record Harness(string Id, string Name, string ApiPath, string Repository, string Revision,
        string? Alias, FileSpec? AdapterF16, FileSpec? MergedQ8);
    sealed record Inkling(string Repository, string Revision, string File, long Bytes, string Sha256)
    {
        public Artifact Package => new(Repository, Revision, new(File, Bytes, Sha256));
    }
    sealed record InkCatalog(int SchemaVersion, Inkling BaseQ8, Inkling ExperimentalBase, Harness[] Harnesses);
    sealed record QwenBase(string Repository, string Revision, FileSpec Main, FileSpec[] RequiredNgramChooseOne);
    sealed record QwenCatalog(int SchemaVersion, QwenBase Base, Harness[] Harnesses);
    public sealed record Preset(string Id, string Name, string Engine, string Family, string Mode, string Status);
    public sealed record Route(string Agent, string Name, string Auth, string Status, string Source);
    public sealed record Plan(Request Profile, string Ide, Route[] Routes, Preset? Preset, string? Endpoint,
        string? Alias, string? Effort, Artifact[] Files, string[] Steps, string Hash)
    {
        public long Bytes => Files.Sum(x => x.Asset.Bytes);
    }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        { WriteIndented = true, AllowDuplicateProperties = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    static T CatalogFile<T>(string name) => JsonSerializer.Deserialize<T>(
        File.ReadAllText(Path.Combine(Paths.App, "config", name)), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    static readonly Lazy<InkCatalog> Ink = new(() => CatalogFile<InkCatalog>("inkling.json"));
    internal static Artifact InklingIq3 => Ink.Value.ExperimentalBase.Package;
    static readonly Lazy<Artifact> Sq10 = new(() => CatalogFile<Artifact>("inkling-sq10.json"));
    static readonly Lazy<Artifact> DFlash = new(() => CatalogFile<Artifact>("inkling-dflash2.json"));
    static readonly Lazy<Artifact> BasaltQwen = new(() => CatalogFile<Artifact>("basalt-qwen4.json"));
    static readonly Lazy<Artifact> Basalt = new(() => CatalogFile<Artifact>("basalt-inkling.json"));
    static readonly Lazy<QwenCatalog> Qwen = new(() => CatalogFile<QwenCatalog>("qwen4.json"));
    public static readonly Item[] Ides = [new("vscode", "VS Code"), .. IdeKit.Products.Select(x => new Item(x.Id, x.Name))];
    public static readonly Item[] Agents = AiKit.Agents.Select(x => new Item(x.Id, x.Name)).ToArray();
    public static readonly Preset[] Presets = [
        .. Glimmer.Profiles,
        new("strata-iq3", "Strata · ISTA-DASLab IQ3_S", "Strata", "inkling", "base", "tested-api"),
        new("strata-merged", "Strata · Q8_0 · merged", "Strata", "inkling", "merged", "experimental"),
        new("strata-iq3-dflash", "Strata · ISTA IQ3_S + DFlash 2", "Strata", "inkling", "draft", "experimental"),
        new("strata-sq10", "Strata · SQ-10 · 10.47 GB", "Strata", "inkling", "base", "experimental"),
        new("strata-native", "Strata · SQ-10 · Local AI", "Strata", "inkling", "native", "native"),
        new("basalt", "Basalt · NVFP4-MX8 · DSpark", "Basalt", "inkling", "native", "native"),
        new("magnitude", "Magnitude · Q8_0 · merged", "Magnitude", "inkling", "merged", "manual"),
        new("llama-merged", "llama.cpp · Q8_0 · merged", "llama.cpp", "inkling", "merged", "reference"),
        new("llama-lora", "llama.cpp · Q8_0 + LoRA", "llama.cpp", "inkling", "lora", "reference"),
        new("llama-base", "llama.cpp · Q8_0", "llama.cpp", "inkling", "base", "reference"),
        new("llama-iq3-base", "llama.cpp · ISTA IQ3_S", "llama.cpp", "inkling", "base", "reference"),
        new("llama-iq3", "llama.cpp · ISTA IQ3_S + LoRA", "llama.cpp", "inkling", "iq3", "experimental"),
        new("basalt-qwen4", "Basalt · NVFP4 · DFlash 2", "Basalt", "qwen4", "native", "tested-api"),
        new("qwen-q8", "Strata · IQ3_XXS + Q8_0", "Strata", "qwen4", "q8", "experimental"),
        new("qwen-bf16", "Strata · IQ3_XXS + BF16", "Strata", "qwen4", "bf16", "preview")
    ];
    public static Harness[] Harnesses(string family) => family == "inkling" ? Ink.Value.Harnesses : Qwen.Value.Harnesses;
    public static bool IsStrataFile(string? id) => Glimmer.IsStrata(id) || id is "strata-merged" or "strata-iq3" or "strata-iq3-dflash" or "strata-sq10" or "qwen-q8";
    public static bool Supports(Preset p, Harness h) => p.Mode != "merged" || h.MergedQ8 != null;
    public static Preset[] Options(string family, Harness h, bool cpu, bool preferBasalt = false) =>
        Presets.Where(p => p.Family == family && Supports(p, h) && (!cpu || p.Engine == "llama.cpp"))
            .OrderByDescending(p => cpu ? p.Id == "llama-lora" && h.Id != "codex" :
                preferBasalt ? p.Engine == "Basalt" : p.Id is "strata-iq3" or "qwen-q8").ToArray();

    public static object Catalog() => new { schema = 1, DefaultContext, ContextWindows, Ides, Agents, Presets, harnesses = Ink.Value.Harnesses.Select(
        h => new { h.Id, h.Name, h.ApiPath, merged = h.MergedQ8 != null, inklingOrder = Options("inkling", h, false).Select(p => p.Id) }), routes = Ides.Select(i =>
        new { ide = i.Id, agents = Agents.Select(a => Resolve(i.Id, a.Id)) }) };

    public static bool NeedsCli(string ide,string agent) => !(ide=="t3code" && agent=="grok");

    public static Route Resolve(string ide, string id,DateTime? asOf=null)
    {
        if (!Ides.Any(x => x.Id == ide)) throw new InvalidDataException("Unknown IDE");
        var a = Agents.FirstOrDefault(x => x.Id == id) ?? throw new InvalidDataException("Unknown cloud agent");
        var auth = id switch { "codex" => "ChatGPT · Codex CLI", "claude" => "Claude Code · CLI",
            "grok" => "Grok Build · CLI", _ => "Google · agy" };
        if(!NeedsCli(ide,id)) auth="Grok Build · SDK · T3 Code";
        if(ide=="bb" && id=="claude") auth="Claude Code · Agent SDK";
        var (status, docs) = (ide, id) switch {
            ("t3code","codex") => ("listed","https://learn.chatgpt.com/docs/sign-in-with-chatgpt"),
            ("bb","codex") => ("vendor-cli","https://developers.openai.com/codex/app-server"),
            ("orca","codex") => ("vendor-cli","https://orca.dev/docs/agents/codex"),
            ("bb","grok") => ("vendor-acp","https://docs.grok.com/build/cli/reference"),
            ("orca","grok") => ("vendor-cli","https://orca.dev/docs/agents/native-chat"),
            ("t3code","grok") => ("sdk","https://t3.codes/docs/providers-grok"),
            ("bb","claude") => ("sdk","https://code.claude.com/docs/en/legal-and-compliance"),
            ("t3code" or "orca","claude") => ("vendor-cli","https://code.claude.com/docs/en/legal-and-compliance"),
            ("bb" or "t3code","antigravity") => ("vendor-acp","https://antigravity.google/docs/cli/acp/"),
            ("orca","antigravity") => ("vendor-cli","https://orca.dev/docs/agents/antigravity"),
            ("vscode", "codex") => ("vendor-extension", "https://learn.chatgpt.com/docs/codex/ide"),
            ("zed", "antigravity") => ("vendor-acp", "https://antigravity.google/docs/ide/extensions/"),
            _ => ("check", AiKit.Agents.Single(x => x.Id == id).Site)
        };
        if ((asOf??DateTime.UtcNow).Date > new DateTime(2027, 1, 12)) status = "check";
        return new(id, a.Name, auth, status, docs);
    }

    public static Artifact[] Packages(Preset p, Harness h)
    {
        if (p.Family=="glimmer") return [Glimmer.Get(p.Id).Artifact];
        if (p.Id == "basalt-qwen4") return [BasaltQwen.Value];
        if (p.Id == "basalt") return [Basalt.Value];
        if (p.Id == "strata-sq10") return [Sq10.Value];
        if (p.Id is "strata-iq3" or "llama-iq3-base") return [InklingIq3];
        if (p.Id == "strata-iq3-dflash") return [Ink.Value.ExperimentalBase.Package, DFlash.Value];
        if (p.Mode == "native") return [];
        if (p.Family == "qwen4")
        {
            var b = Qwen.Value.Base;
            var suffix = p.Mode == "q8" ? "-Q8_0.gguf" : "-BF16.gguf";
            return [new(b.Repository, b.Revision, b.Main),
                new(b.Repository, b.Revision, b.RequiredNgramChooseOne.Single(x => x.File.EndsWith(suffix, StringComparison.Ordinal)))];
        }
        if (p.Mode == "merged") return [new(h.Repository, h.Revision,
            h.MergedQ8 ?? throw new InvalidDataException("No merged GGUF for this harness"))];
        var basis = p.Mode == "iq3" ? Ink.Value.ExperimentalBase.Package : Ink.Value.BaseQ8.Package;
        return p.Mode == "base" ? [basis] : [basis, new(h.Repository, h.Revision,
            h.AdapterF16 ?? throw new InvalidDataException("Missing LoRA"))];
    }

    public static Plan Build(Request r)
    {
        if (r.Schema != 1 || r.Cloud is null || r.Leader is null || r.Cloud.Distinct().Count() != r.Cloud.Length)
            throw new InvalidDataException("Invalid workspace schema or duplicate agents");
        var ide = Ides.SingleOrDefault(x => x.Id == r.Ide) ?? throw new InvalidDataException("Unknown IDE");
        var routes = r.Cloud.Select(id => Resolve(r.Ide, id)).ToArray();
        if (!(r.Leader == "local" && r.Local != null || r.Cloud.Contains(r.Leader) ||
            r.Leader == "" && r.Cloud.Length == 0 && r.Local == null)) throw new InvalidDataException("Invalid leader");
        var steps = new List<string> { "ide:" + ide.Id };
        steps.AddRange(routes.Where(a=>NeedsCli(ide.Id,a.Agent)).Select(a => "cli:" + a.Agent));
        Preset? preset = null;
        string? endpoint = null, alias = null, effort = null;
        Artifact[] files = [];
        if (r.Local is { } l)
        {
            CheckContext(l.Context);
            if (l.Port is < 1024 or > 65535 ||
                l.Device == null || !(l.Device == "cpu" || l.Device.StartsWith("GPU-", StringComparison.Ordinal) &&
                Guid.TryParseExact(l.Device[4..], "D", out _))) throw new InvalidDataException("Invalid GPU or port");
            if (l.Folder is null || l.Folder.Any(char.IsControl)) throw new InvalidDataException("Missing folder");
            if (!string.IsNullOrEmpty(l.Folder) && (!Path.IsPathFullyQualified(l.Folder) ||
                !char.IsAsciiLetter(l.Folder[0]) || l.Folder[1] != ':' || l.Folder[2..].Contains(':')))
                throw new InvalidDataException("Use an absolute local model folder");
            preset = Presets.SingleOrDefault(x => x.Id == l.Preset) ?? throw new InvalidDataException("Unknown preset");
            if (l.ModelId != null && (preset.Id != "magnitude" ||
                !System.Text.RegularExpressions.Regex.IsMatch(l.ModelId, @"\A[A-Za-z0-9][A-Za-z0-9.:_/-]{0,159}\z")))
                throw new InvalidDataException("Invalid Magnitude model ID");
            if (l.Device == "cpu" && preset.Engine != "llama.cpp") throw new InvalidDataException("CPU requires llama.cpp");
            if (Ink.Value.SchemaVersion != 1 || Qwen.Value.SchemaVersion != 1) throw new InvalidDataException("Catalog schema");
            var h = Harnesses(preset.Family).SingleOrDefault(x => x.Id == l.Harness) ?? throw new InvalidDataException("Unknown harness");
            if (preset.Id == "strata-merged" && h.Id == "codex")
                preset = preset with { Status = "tested-rtx5070-0.1.73" };
            files = Packages(preset, h);
            foreach (var file in files) WorkspaceRuntime.Validate(file);
            alias = preset.Family == "inkling" ? h.Alias : "qwen4-" + h.Id;
            alias = preset.Id switch {
                _ when preset.Family=="glimmer" => preset.Id,
                "magnitude" => l.ModelId ?? alias,
                "qwen-q8" => LocalServer.QwenId,
                "basalt-qwen4" => "qwen4-basalt",
                "basalt" => "inkling-basalt",
                "strata-merged" => "inkling-2-mini-custom-" + h.Alias,
                "strata-sq10" => "inkling-2-mini-custom-sq10",
                "strata-iq3" => "inkling-2-mini-custom-ista-iq3",
                "strata-iq3-dflash" => "inkling-2-mini-custom-ista-iq3-df",
                "strata-native" => "inkling-2-mini-sq-10",
                _ => alias
            };
            effort = preset.Family == "inkling" && h.Id == "codex" ? "high" : null;
            endpoint = $"http://127.0.0.1:{l.Port}" + (preset.Engine == "Magnitude" ? "/inference" : "") + h.ApiPath;
            steps.Add("engine:" + preset.Engine);
            steps.AddRange(files.Select(f => "weights:" + f.Asset.File));
            steps.Add("local:" + h.Id);
            steps.Add("probe:" + endpoint);
        }
        var plan = new Plan(r, ide.Name, routes, preset, endpoint, alias, effort, files, steps.ToArray(), "");
        return plan with { Hash = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(plan, Json))) };
    }
}
