using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;

namespace AudionSystemManager.Kits;

// The browser can only send a dialogue to the model that this session owns.
internal sealed class LocalChat : IAsyncDisposable
{
    readonly WebApplication app;
    readonly HttpClient client = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromMinutes(60) };
    public string Url { get; private set; } = "";

    sealed record Submission(Turn[] turns, ChatGeneration settings);
    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
        { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // Use the active template and tokenizer. Image cost is only known to the vision engine.
    async Task<int?> CountInput(LocalServer.Launch server, Dictionary<string,object> body, CancellationToken token)
    {
        if (server.Model.Engine == "Strata") return null;
        try
        {
            using var rendered = await client.PostAsJsonAsync(server.Root+"apply-template",body,Web,token);
            if (!rendered.IsSuccessStatusCode) return null;
            using var template = await rendered.Content.ReadFromJsonAsync<JsonDocument>(token);
            if (template == null || !template.RootElement.TryGetProperty("prompt",out var text) ||
                text.ValueKind != JsonValueKind.String) return null;
            using var response = await client.PostAsJsonAsync(server.Root+"tokenize",
                new { content=text.GetString(), add_special=false, parse_special=true },Web,token);
            if (!response.IsSuccessStatusCode) return null;
            using var data = await response.Content.ReadFromJsonAsync<JsonDocument>(token);
            if (data != null && data.RootElement.TryGetProperty("tokens",out var ids) &&
                ids.ValueKind == JsonValueKind.Array) return ids.GetArrayLength();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException) { }
        return null;
    }

    internal sealed record Turn(string text, string? image = null);
    internal static bool Valid(Turn?[]? turns, bool vision)
    {
        if (turns == null || turns.Length % 2 == 0 || turns.Length > 501) return false;
        int total = 0;
        for (int i=0; i<turns.Length; ++i)
        {
            if (turns[i] is not { } turn || string.IsNullOrWhiteSpace(turn.text)) return false;
            if (turn.image is not { } url) continue;
            if (!vision || i%2!=0 || url.Length > 8*1024*1024+32 || (total+=url.Length)>16*1024*1024+128) return false;
            var png=url.StartsWith("data:image/png;base64,",StringComparison.Ordinal);
            if (!png && !url.StartsWith("data:image/jpeg;base64,",StringComparison.Ordinal)) return false;
            var data=url.AsSpan(url.IndexOf(',')+1);
            if (!System.Buffers.Text.Base64.IsValid(data) ||
                !(png ? data.StartsWith("iVBORw0KGgo") : data.StartsWith("/9j/"))) return false;
        }
        return true;
    }
    static object Parts(Turn turn) => turn.image == null ? turn.text : new object[] {
        new {type="text",text=turn.text}, new {type="image_url",image_url=new {url=turn.image}} };

    LocalChat(bool vision)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { Args = [] });
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, 0);
            options.Limits.MaxRequestBodySize = (vision ? 18 : 1) * 1024 * 1024;
            options.AddServerHeader = false;
        });
        builder.Services.AddRoutingCore();
        builder.Logging.ClearProviders();
        app = builder.Build();
    }

    public static async Task<LocalChat> StartAsync(LocalServer.Launch config, Func<bool> alive, CancellationToken ct)
    {
        var chat = new LocalChat(config.WithImages);
        try
        {
            var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
            var route = "/" + id + "/";
            var template = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "LocalAI", "chat.html"), ct);
            var caps = ChatGeneration.For(config);
            var defaults = config.ChatOptions ?? new ChatGeneration(caps.DefaultLimit);
            var english = Core.Lang.Code == "en";
            chat.app.Run(async http =>
            {
                var req = http.Request;
                var res = http.Response;
                res.Headers.CacheControl = "no-store";
                res.Headers["Referrer-Policy"] = "no-referrer";
                res.Headers["X-Content-Type-Options"] = "nosniff";
                if (req.Host.Value != "127.0.0.1:" + http.Connection.LocalPort || !alive())
                { res.StatusCode = 404; return; }
                if (req.Path == route && HttpMethods.IsGet(req.Method))
                {
                    var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(18));
                    res.Headers.ContentSecurityPolicy = $"default-src 'none'; script-src 'nonce-{nonce}'; style-src 'nonce-{nonce}'; img-src data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
                    res.ContentType = "text/html; charset=utf-8";
                    await res.WriteAsync(template.Replace("@NONCE@",nonce).Replace("@LANG@",english ? "en" : "ru")
                        .Replace("@MODEL@",WebUtility.HtmlEncode(config.Model.Title)).Replace("@ENGINE@",config.Model.Engine)
                        .Replace("@CAPS@",JsonSerializer.Serialize(caps,Web)).Replace("@DEFAULTS@",JsonSerializer.Serialize(defaults,Web))
                        .Replace("@VISION@",config.WithImages ? "true" : "false").Replace("@CONTEXT@",config.Context.ToString()));
                    return;
                }
                if (req.Path != route + "reply" || !HttpMethods.IsPost(req.Method) || !req.HasJsonContentType() ||
                    req.Headers.Origin != "http://" + req.Host.Value)
                { res.StatusCode = 403; return; }
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted, chat.app.Lifetime.ApplicationStopping);
                timeout.CancelAfter(TimeSpan.FromMinutes(60));
                try
                {
                    var payload = await JsonSerializer.DeserializeAsync<Submission>(req.Body, Web, timeout.Token);
                    if (payload?.turns is not { } turns || !Valid(turns,config.WithImages) ||
                        payload.settings is not { } settings || !caps.Accepts(settings))
                    { res.StatusCode = 400; return; }
                    var body = settings.Request(config,turns.Select((turn,i) => new {
                        role = i % 2 == 0 ? "user" : "assistant", content=Parts(turn) }).ToArray());
                    if (turns.All(x=>x.image==null) && await chat.CountInput(config,body,timeout.Token) is int count)
                    {
                        if (count + settings.Limit > config.Context)
                        {
                            res.StatusCode = 422;
                            await res.WriteAsJsonAsync(new { input=count, context=config.Context }, timeout.Token);
                            return;
                        }
                    }
                    using var request = new HttpRequestMessage(HttpMethod.Post, config.Api + "/chat/completions")
                        { Content = JsonContent.Create(body,options:Web) };
                    using var response = await chat.client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                    if (!response.IsSuccessStatusCode)
                    {
                        res.StatusCode = response.StatusCode == HttpStatusCode.BadRequest ? 400 : 502;
                        return;
                    }
                    res.ContentType = "text/event-stream; charset=utf-8";
                    await response.Content.CopyToAsync(res.Body,timeout.Token);
                }
                catch (JsonException) { res.StatusCode = 400; }
                catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
                {
                    if (res.HasStarted) http.Abort();
                    else res.StatusCode = 502;
                }
            });
            await chat.app.StartAsync(ct);
            chat.Url = chat.app.Urls.Single() + route;
            return chat;
        }
        catch { await chat.DisposeAsync(); throw; }
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await app.StopAsync(TimeSpan.FromSeconds(4));
        await app.DisposeAsync();
    }
}
