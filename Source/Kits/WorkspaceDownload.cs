using System.Net;
using System.Net.Http.Headers;
using AudionSystemManager.Core;
using static AudionSystemManager.Kits.WorkspacePlan;

namespace AudionSystemManager.Kits;

// Each partial belongs to a specific digest. Only append contiguous, verified ranges.
// The final name is reserved until the complete file passes SHA-256.
internal static class WorkspaceDownload
{
    const int BlockSize = 8 * 1024 * 1024;
    public static string Partial(string file, FileSpec asset) => file + "." + asset.Sha256 + ".part";

    public static long Existing(string file, FileSpec asset)
    {
        var part = new FileInfo(Partial(file, asset));
        if (!part.Exists) return 0;
        if (part.Attributes.HasFlag(FileAttributes.ReparsePoint) || part.Length > asset.Bytes)
            throw new IOException("Invalid partial download");
        return part.Length;
    }

    public static async Task Fetch(HttpClient http, string url, string file, FileSpec asset,
        Action<long> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var part = Partial(file, asset);
        var start = Existing(file, asset);
        await using (var writer = new FileStream(part, FileMode.Append, FileAccess.Write, FileShare.Read, 262144, true))
        {
            if (writer.Length != start) throw new IOException("Download changed");
            for (long pos = start; pos < asset.Bytes;)
            {
                var ranges = new List<Task<byte[]>>();
                for (int i = 0; i < 8 && pos < asset.Bytes; i++)
                {
                    var count = (int)Math.Min(BlockSize, asset.Bytes - pos);
                    ranges.Add(ReadRange(http, url, pos, count, asset.Bytes, ct));
                    pos += count;
                }
                foreach (var data in await Task.WhenAll(ranges))
                {
                    await writer.WriteAsync(data, ct);
                    progress(writer.Position);
                }
            }
        }
        if (new FileInfo(part).Length != asset.Bytes || !asset.Sha256.Equals(await Net.Sha256Async(part, ct), StringComparison.OrdinalIgnoreCase))
        {
            var bad = part + "." + Guid.NewGuid().ToString("N") + ".invalid";
            File.Move(part, bad, false);
            throw new IOException("SHA-256 mismatch: " + Path.GetFileName(bad));
        }
        File.Move(part, file, false);
    }

    static async Task<byte[]> ReadRange(HttpClient http, string url, long start, int count, long size, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(90));
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Range = new RangeHeaderValue(start, start + count - 1);
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                response.EnsureSuccessStatusCode();
                var range = response.Content.Headers.ContentRange;
                if (response.StatusCode != HttpStatusCode.PartialContent || range?.From != start ||
                    range.To != start + count - 1 || range.Length != size)
                    throw new InvalidDataException("Invalid Content-Range");
                var data = new byte[count];
                await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
                await stream.ReadExactlyAsync(data, timeout.Token);
                return data;
            }
            catch (Exception ex) when (attempt < 6 && !ct.IsCancellationRequested &&
                ex is HttpRequestException or IOException or OperationCanceledException)
            {
                await Task.Delay(attempt * 1000, ct);
            }
        }
    }
}
