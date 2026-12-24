using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AudionSystemManager.Core;

/// <summary>
/// The network, the way the kits did it: the latest version from the /releases/latest redirect of GitHub first (no keys, no quota),
/// the GitHub API only when the redirect says nothing - it gives an anonymous address 60 calls an hour, and on the day those run out
/// downloading still has to work. Downloads go through a temporary name and are checked against a SHA-256 when the source gives one.
/// </summary>
public static class Net
{
    const string UserAgent = "Audion-System-Manager";

    static HttpClient? _client;

    public static HttpClient Client
    {
        get
        {
            if (_client != null) return _client;
            var handler = new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.All,
                ConnectTimeout = TimeSpan.FromSeconds(20),
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            };
            var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(60) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
            _client = client;
            return client;
        }
    }

    public static async Task<string> GetTextAsync(string url, int timeoutSeconds = 30, CancellationToken cancel = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.CacheControl = new() { NoCache = true };
        using var response = await Client.SendAsync(request, cts.Token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cts.Token);
    }

    /// <summary>true when the address answers 200 to HEAD (a file that is there), false on 404 and on any failure.</summary>
    public static async Task<bool> ExistsAsync(string url, CancellationToken cancel = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            cts.CancelAfter(TimeSpan.FromSeconds(20));
            using var request = new HttpRequestMessage(HttpMethod.Head, url);
            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            return response.IsSuccessStatusCode;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
        catch { return false; }
    }

    /// <summary>
    /// The tag of the latest release of a GitHub repository ("v7.6.7"). First the redirect of /releases/latest: the whole answer is the
    /// address it leads to. Then the API. null when neither answered.
    /// </summary>
    public static async Task<string?> LatestTagAsync(string repo, CancellationToken cancel = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            cts.CancelAfter(TimeSpan.FromSeconds(30));
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://github.com/{repo}/releases/latest");
            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            var tag = response.RequestMessage?.RequestUri?.AbsolutePath.TrimEnd('/').Split('/').LastOrDefault() ?? "";
            if (Regex.IsMatch(tag, @"^v?\d")) return tag;
            Log.Info(Lang.F("{0}: переадресация releases/latest ничего не дала, спрашиваю API GitHub", repo));
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
        catch (Exception ex) { Log.Info(Lang.F("{0}: переадресация releases/latest не сработала ({1}), спрашиваю API GitHub", repo, First(ex.Message))); }
        try
        {
            var json = await GetTextAsync($"https://api.github.com/repos/{repo}/releases/latest", 25, cancel);
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.GetProperty("tag_name").GetString();
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            Log.Warn(Lang.F("GitHub не отвечает ({0}): {1}", repo, First(ex.Message)));
            return null;
        }
    }

    static string First(string message) => message.Split('\n')[0].Trim();

    /// <summary>"v7.6.7", "v1.25.2733.0" - the number alone.</summary>
    public static string CleanTag(string tag) => Regex.Replace(tag.Trim(), @"^[vV]\.?", "");

    /// <summary>
    /// Downloads to a file with progress (done, total; total is 0 when the server does not say). The file appears under its name only
    /// when it is whole and, when <paramref name="sha256"/> is given, when its sum matches: a broken download never looks like a good one.
    /// </summary>
    public static async Task DownloadAsync(string url, string target, Action<long, long>? progress, CancellationToken cancel, string? sha256 = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var part = target + ".part";
        try
        {
            using (var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel))
            {
                response.EnsureSuccessStatusCode();
                long total = response.Content.Headers.ContentLength ?? 0;
                await using var from = await response.Content.ReadAsStreamAsync(cancel);
                await using var to = File.Create(part);
                var buffer = new byte[256 * 1024];
                long done = 0;
                var last = DateTime.MinValue;
                int read;
                while ((read = await from.ReadAsync(buffer, cancel)) > 0)
                {
                    await to.WriteAsync(buffer.AsMemory(0, read), cancel);
                    done += read;
                    if ((DateTime.UtcNow - last).TotalMilliseconds >= 200)
                    {
                        last = DateTime.UtcNow;
                        progress?.Invoke(done, total);
                    }
                }
                progress?.Invoke(done, total == 0 ? done : total);
                if (total > 0 && done != total) throw new IOException(Lang.F("скачано {0} байт из {1}", done, total));
            }
            if (!string.IsNullOrWhiteSpace(sha256))
            {
                var actual = await Sha256Async(part, cancel);
                if (!actual.Equals(sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    throw new IOException(Lang.F("контрольная сумма не совпала: ждали {0}, получили {1}", sha256.Trim().ToLowerInvariant(), actual));
                Log.Ok(Lang.T("Контрольная сумма SHA-256 совпала."));
            }
            File.Move(part, target, true);
        }
        finally
        {
            try { if (File.Exists(part)) File.Delete(part); } catch { }
        }
    }

    public static async Task<string> Sha256Async(string path, CancellationToken cancel = default)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, cancel);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>true when a is newer than b, comparing the numbers part by part: 1.142.0 is newer than 1.132.0, 7.6.10 than 7.6.9.</summary>
    public static bool IsNewer(string a, string b) => Compare(a, b) > 0;

    public static int Compare(string a, string b)
    {
        static List<int> Parts(string v)
        {
            var list = new List<int>();
            foreach (Match m in Regex.Matches(CleanTag(v), @"\d+")) list.Add(int.TryParse(m.Value, out var n) ? n : 0);
            return list;
        }
        var x = Parts(a); var y = Parts(b);
        for (int i = 0; i < Math.Max(x.Count, y.Count); i++)
        {
            int p = i < x.Count ? x[i] : 0, q = i < y.Count ? y[i] : 0;
            if (p != q) return p.CompareTo(q);
        }
        return 0;
    }

    /// <summary>"7.6.6 SHA: 2f1c..." or "1.132.0" - the leading number of a version text, "" when there is none.</summary>
    public static string Number(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var m = Regex.Match(text, @"\d+(\.\d+)+");
        return m.Success ? m.Value : "";
    }
}
