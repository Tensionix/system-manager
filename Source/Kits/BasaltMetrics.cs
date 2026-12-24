using System.Text.Json;

namespace AudionSystemManager.Kits;

// Basalt's console uses the most recent substantial prompt read, excluding cached tokens.
internal sealed record BasaltMetrics(double? Decode, bool LiveDecode, double? Prefill, bool LivePrefill,
    double? VramGiB, double? Utilization, double? Temperature, bool LengthLimit)
{
    static readonly HttpClient Client = new(new HttpClientHandler
    {
        UseProxy = false, AllowAutoRedirect = false, UseCookies = false
    }) { Timeout = TimeSpan.FromSeconds(2), MaxResponseContentBufferSize = 2 * 1024 * 1024 };

    public static async Task<BasaltMetrics?> ReadAsync(LocalServer.Launch server, CancellationToken ct)
    {
        if (server.Model.Engine != "Basalt") return null;
        try
        {
            var bytes = await Client.GetByteArrayAsync(server.Root + "metrics", ct).ConfigureAwait(false);
            using var json = JsonDocument.Parse(bytes);
            return Parse(json.RootElement, server.Device.Index);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException)
        {
            // A missed sample must not interrupt inference or leave stale values on the panel.
            return null;
        }
    }

    static JsonElement Field(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var item) ? item : default;

    static double? Number(JsonElement obj, string key)
    {
        var item = Field(obj, key);
        return item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out var n) &&
            double.IsFinite(n) && n >= 0 ? n : null;
    }

    internal static BasaltMetrics Parse(JsonElement root, int device)
    {
        var live = Field(root, "live");
        var state = Field(live, "state").ToString();
        var decode = state == "generating" ? Number(live, "tok_s") : null;
        var prefill = state == "reading" ? Number(live, "prefill_tok_s_mean") : null;
        if (prefill == 0) prefill = null;
        bool liveDecode = decode.HasValue, livePrefill = prefill.HasValue, lengthLimit = false;
        var requests = Field(root, "requests");
        if (requests.ValueKind == JsonValueKind.Array && requests.GetArrayLength() > 0)
        {
            lengthLimit = state == "idle" && Field(requests[0], "finish").ToString() == "length";
            foreach (var request in requests.EnumerateArray())
            {
                decode ??= Number(request, "decode_tok_s");
                var fresh = Number(request, "prompt_tokens") - (Number(request, "reused") ?? 0);
                var ms = Number(request, "prompt_ms");
                if (prefill == null && fresh >= 512 && ms > 0 && 1000 * fresh / ms is double rate && double.IsFinite(rate))
                    prefill = rate;
                if (decode.HasValue && prefill.HasValue) break;
            }
        }

        JsonElement gpu = default;
        var cards = Field(Field(root, "hardware"), "gpus");
        if (cards.ValueKind == JsonValueKind.Array)
            foreach (var card in cards.EnumerateArray())
                if (Number(card, "index") == device) { gpu = card; break; }
        var util = Number(gpu, "util");
        return new(decode, liveDecode, prefill, livePrefill, Number(gpu, "mem_used") / (1L << 30),
            util <= 100 ? util : null, Number(gpu, "temp"), lengthLimit);
    }
}
