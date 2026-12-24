using AudionSystemManager.Core;
using System.Text.Json;
using System.Text.RegularExpressions;
using static AudionSystemManager.Kits.WorkspacePlan;

namespace AudionSystemManager.Kits;

// The library never executes code from a repository or changes the active profile.
internal static class ModelLibrary
{
    internal sealed record Entry(string Repository, string Revision, string Remote, FileSpec Asset)
    {
        public string Url => $"https://huggingface.co/{Repository}/resolve/{Revision}/{Remote}";
        public override string ToString() => $"{(Asset.File == "dflash2.safetensors" ? Asset.File : Remote)}  ·  {Asset.Bytes / 1e9:N2} GB";
    }

    public static Entry Pinned(Artifact a)
    {
        WorkspaceRuntime.Validate(a);
        var file = a.Asset.File;
        if (file == "dflash2.safetensors") return new(a.Repository, a.Revision, "model.safetensors", a.Asset);
        return new(a.Repository, a.Revision, file.StartsWith("Basalt/") ? Path.GetFileName(file) : file, a.Asset);
    }

    static readonly Lazy<Entry[]> Index = new(() => Presets.SelectMany(p => Harnesses(p.Family)
        .Where(h => Supports(p, h)).SelectMany(h => Packages(p, h)))
        .Concat(Glimmer.Sidecars).DistinctBy(a => a.Asset.Sha256).Select(Pinned)
        .Append(new Entry("jesdga/Gemma-4-Basalt","cb6c5e5d400c0a0640bc64974449ac3cb367bb8e",
            "Gemma-4-26B-A4B-it-NVFP4-F8.basalt",new("Basalt/Gemma-4-26B-A4B-it-NVFP4-F8.basalt",18425226881,
                "47b5c5a4fcabee663544a4a6b1f7551bfe780b4925b02b6f1cd0ff5ae8e2db9d")))
        .Append(GemmaFile("gemma-4-26B-A4B-it-qat-UD-Q4_K_XL.gguf",14249047104,
            "a7c5bc715f5ff8e99a3e8901ce7d2b42b402c669bf24f7c5250747633d0f5891"))
        .Append(new Entry("unsloth/Qwen4-35B-A3B-GGUF","85a51187d937d87d799be9a10fa30732ee31432c",
            LocalServer.QwenProjector,new(LocalServer.QwenProjector,902822144,
                "db3ccef727493272bd338ca87a3e186caaf5fe442118de1c561f7e07ac15a70e")))
        .Append(GemmaFile("mmproj-F16.gguf",1193058784,
            "d00f211a7d4f7fb19bd9b75d8e9342eccffb5920b08fd9562167560fdfcc5dd1"))
        .Append(new Entry("Xylolabs/Inkling-2-Mini-GGUF","6f66df7922545bb76062dd3669f621ffbf712cf9",
            Path.GetFileName(LocalServer.InkProjector),new(LocalServer.InkProjector,641806112,
                "73b64fc98003b6fd5dca85dae26da3fe292d6075978138d319bdcbe4528f5b15"))).ToArray());
    static Entry GemmaFile(string file,long size,string hash) =>
        new("unsloth/gemma-4-26B-A4B-it-qat-GGUF","7b92b5b28818151e8669af2e45e88d6086f490dd",
            file,new("llama.cpp/"+file,size,hash));
    public static Entry[] Known() => Index.Value;

    static bool Segment(string value) =>
        Regex.IsMatch(value, @"\A[A-Za-z0-9_-][A-Za-z0-9_.-]{0,159}\z") && !value.EndsWith('.') &&
        !Regex.IsMatch(value, @"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string Repository(string value)
    {
        const string prefix = "https://huggingface.co/";
        var repo = value.Trim().TrimEnd('/');
        if (repo.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) repo = repo[prefix.Length..];
        if (repo.Split('/') is not [var owner, var name] || !Segment(owner) || !Segment(name))
            throw new InvalidDataException("Hugging Face · owner/repository");
        return repo;
    }

    public static Entry[] Parse(string repo, string json)
    {
        repo = Repository(repo);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var sha = root.GetProperty("sha").GetString() ?? "";
        if (!Regex.IsMatch(sha, @"\A[a-f0-9]{40}\z")) throw new InvalidDataException("Hugging Face · revision");
        var list = new List<Entry>();
        foreach (var f in root.GetProperty("siblings").EnumerateArray())
        {
            var name = f.GetProperty("rfilename").GetString() ?? "";
            var sidecar = (repo, name) is ("incoai/Inkling-2-Mini-DFlash2", "model.safetensors") or
                ("strata-engine/Inkling-2-Mini-Strata", "Inkling-2-Mini-SQ-10.strata");
            if ((!sidecar && Path.GetExtension(name).ToLowerInvariant() is not (".gguf" or ".basalt")) ||
                name.Length > 240 || !name.Split('/').All(Segment) ||
                !f.TryGetProperty("lfs", out var lfs) || lfs.ValueKind != JsonValueKind.Object ||
                !lfs.TryGetProperty("sha256", out var digest) || digest.GetString() is not { } hash ||
                !Regex.IsMatch(hash, @"\A[a-f0-9]{64}\z") ||
                !f.TryGetProperty("size", out var size) || !size.TryGetInt64(out var length) || length <= 0) continue;
            list.Add(new(repo, sha, name, new(name, length, hash)));
        }
        return list.OrderBy(x => x.Remote, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static async Task<Entry[]> Query(string repo, CancellationToken ct)
    {
        repo = Repository(repo);
        var text = await Net.GetTextAsync($"https://huggingface.co/api/models/{repo}?blobs=true", 25, ct);
        return Parse(repo, text);
    }

    public static string Destination(string folder, Entry item, bool fromHub)
    {
        var root = LocalAiStorage.ModelDirectory(folder);
        var known = fromHub ? Known().FirstOrDefault(x => x.Asset.Sha256 == item.Asset.Sha256 &&
            x.Asset.Bytes == item.Asset.Bytes && x.Repository == item.Repository) : item;
        var path = known != null ? Path.Combine(root, known.Asset.File) :
            Path.Combine(root, "HuggingFace", item.Repository, item.Revision, item.Remote);
        path = Path.GetFullPath(path);
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Invalid model path");
        LocalAiStorage.DataDrive(path);
        if (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Model symlinks are not allowed");
        return path;
    }

    public static async Task<long> Remaining(string path, FileSpec file, CancellationToken ct)
    {
        if (!File.Exists(path)) return file.Bytes - WorkspaceDownload.Existing(path, file);
        if (new FileInfo(path).Length != file.Bytes ||
            !file.Sha256.Equals(await Net.Sha256Async(path, ct), StringComparison.OrdinalIgnoreCase))
            throw new IOException("SHA-256 · " + path + " · " + Lang.T("Выбери другую папку."));
        return 0;
    }
}
