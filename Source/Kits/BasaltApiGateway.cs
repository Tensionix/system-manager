using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;

namespace AudionSystemManager.Kits;

internal static class BasaltApiGateway
{
    static readonly HttpClient Backend = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        { Timeout = Timeout.InfiniteTimeSpan };

    internal static WebApplication Create(IPAddress address, int port, int backendPort, IReadOnlySet<IPAddress> clients, string key)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 32 * 1024 * 1024;
            options.Listen(address, port);
        });
        var app = builder.Build();
        var secret = Encoding.ASCII.GetBytes(key);
        app.Use(async (context, next) =>
        {
            var client = context.Connection.RemoteIpAddress;
            if (client == null || !clients.Contains(client))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            if (!HasKey(context.Request, secret))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
            await next(context);
        });
        app.MapGet("/v1/models", (HttpContext context) => ForwardAsync(context, backendPort, "/v1/models"));
        app.MapPost("/v1/chat/completions", (HttpContext context) => ForwardAsync(context, backendPort, "/v1/chat/completions"));
        app.MapPost("/v1/messages", (HttpContext context) => ForwardAsync(context, backendPort, "/v1/messages"));
        app.MapPost("/v1/messages/count_tokens", (HttpContext context) => ForwardAsync(context, backendPort, "/v1/messages/count_tokens"));
        return app;
    }

    static bool HasKey(HttpRequest request, byte[] secret)
    {
        var bearer = request.Headers.Authorization.ToString();
        var key = bearer.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? bearer[7..] : request.Headers["x-api-key"].ToString();
        return CryptographicOperations.FixedTimeEquals(secret, Encoding.UTF8.GetBytes(key));
    }

    static async Task ForwardAsync(HttpContext context, int backendPort, string path)
    {
        var cancel = context.RequestAborted;
        using var request = new HttpRequestMessage(new HttpMethod(context.Request.Method),
            new UriBuilder("http", "127.0.0.1", backendPort, path).Uri);
        if (HttpMethods.IsPost(context.Request.Method))
        {
            if (context.Request.ContentLength is { } length)
            {
                request.Content = new StreamContent(context.Request.Body);
                request.Content.Headers.ContentLength = length;
            }
            else
            {
                using var body = new MemoryStream();
                await context.Request.Body.CopyToAsync(body, cancel);
                request.Content = new ByteArrayContent(body.GetBuffer(), 0, (int)body.Length);
            }
            if (context.Request.ContentType is { } contentType)
                request.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        }
        foreach (var header in new[] { "Authorization", "x-api-key", "anthropic-version", "anthropic-beta" })
            if (context.Request.Headers.TryGetValue(header, out var value)) request.Headers.TryAddWithoutValidation(header, value.ToArray());
        try
        {
            using var response = await Backend.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
            context.Response.StatusCode = (int)response.StatusCode;
            context.Response.ContentType = response.Content.Headers.ContentType?.ToString();
            context.Response.Headers.CacheControl = "no-store";
            context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
            await response.Content.CopyToAsync(context.Response.Body, cancel);
        }
        catch (HttpRequestException) when (!context.Response.HasStarted)
        {
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
        }
    }
}
