using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

internal static class BasaltScenarioTests
{
    const string TestKey = "fixture-secret-for-loopback-only";

    public static async Task RunAsync(Action<string, bool> check)
    {
        var plan = new BasaltServerKit.Plan(@"S:\AI\Models", BasaltKit.Models[0].File,
            Address: "192.168.10.18", Clients: new[] { "192.168.10.19" });
        var md = BasaltServerKit.ClientMarkdown(plan);
        check("basalt: default and explicit context exported", md.Contains("16384") &&
            BasaltServerKit.ClientMarkdown(plan with { Context = 65536 }).Contains("65536"));
        var legacy = BasaltKit.Models.Single(x => x.ExpertTiers && x.Context == 32768);
        check("basalt: old plans keep model context", BasaltServerKit.ClientMarkdown(plan with { ModelFile = legacy.File }).Contains("32768"));
        foreach (var size in new[] { 262144, 524288, 1048576 })
            check("basalt: export " + size, BasaltServerKit.ClientMarkdown(plan with { Context = size }).Contains(size.ToString()));
        foreach (var size in new[] { 1048577, int.MaxValue })
        {
            try { BasaltServerKit.ClientMarkdown(plan with { Context = size }); check("basalt: reject " + size, false); }
            catch (InvalidDataException) { check("basalt: reject " + size, true); }
        }
        check("basalt: exports API, OpenCode provider and a key reference", md.Contains("http://192.168.10.18:8080/v1") &&
            md.Contains("audion-basalt/local-model") && md.Contains("{env:AUDION_BASALT_API_KEY}") && !md.Contains(TestKey));
        using var settings = JsonDocument.Parse(LocalAiKit.OpenCodeConfig(plan.Api, BasaltServerKit.ModelId, true,
            BasaltServerKit.ModelId, BasaltServerKit.KeyVariable));
        check("basalt: OpenCode provider has the custom base URL", settings.RootElement.GetProperty("providers")
            .GetProperty(BasaltServerKit.ModelId).GetProperty("settings").GetProperty("baseURL").GetString() == plan.Api.AbsoluteUri);
        check("basalt: VPN and LAN addresses are accepted", BasaltServerKit.PrivateAddress("100.101.2.3").ToString() == "100.101.2.3" &&
            BasaltServerKit.PrivateAddress("10.2.3.4").ToString() == "10.2.3.4");
        check("basalt: wildcard and public addresses are refused", Refused("0.0.0.0") && Refused("8.8.8.8") && Refused("localhost"));
        check("basalt: OpenCode installation uses the portable entry point", Cli.Parse(new[] { "--run", "opencode", "install" }, out _) == null &&
            Cli.Parse(new[] { "--run", "opencode", "install", "--mode", "system" }, out _) != null);

        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await using var mock = builder.Build();
        mock.MapGet("/v1/models", (HttpContext ctx) => ctx.Request.Headers.Authorization == "Bearer " + TestKey
            ? Results.Json(new { data = new[] { new { id = BasaltServerKit.ModelId } } }) : Results.Unauthorized());
        mock.MapPost("/v1/chat/completions", async (HttpContext ctx) =>
        {
            if (ctx.Request.Headers.Authorization != "Bearer " + TestKey || ctx.Request.ContentLength is null)
                return Results.BadRequest();
            using var body = await JsonDocument.ParseAsync(ctx.Request.Body);
            return body.RootElement.GetProperty("model").GetString() == BasaltServerKit.ModelId
                ? (IResult)Results.Text("data: reply\n\n", "text/event-stream") : Results.BadRequest();
        });
        mock.MapPost("/v1/messages", (HttpContext ctx) => ctx.Request.Headers["x-api-key"] == TestKey &&
            ctx.Request.Headers["anthropic-version"] == "2023-06-01" ? Results.Ok() : Results.Unauthorized());
        mock.MapGet("/", () => "dashboard stub");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        await mock.StartAsync(token);
        var port = new Uri(mock.Urls.Single()).Port;
        await using var proxy = BasaltApiGateway.Create(IPAddress.Loopback, 0, port, new HashSet<IPAddress> { IPAddress.Loopback }, TestKey);
        await proxy.StartAsync(token);
        using var client = Client(proxy);
        using var unauthorized = await client.GetAsync("/v1/models", token);
        check("basalt: gateway demands a key", unauthorized.StatusCode == HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestKey);
        var modelIds = await LocalAiKit.ModelsAsync(new Uri(client.BaseAddress!, "v1"), token, TestKey);
        check("basalt: authorized client can list the model", modelIds.SequenceEqual(new[] { BasaltServerKit.ModelId }));
        using var hidden = await client.GetAsync("/", token);
        check("basalt: dashboard stays off the gateway", hidden.StatusCode == HttpStatusCode.NotFound);
        using var body = JsonContent.Create(new { model = BasaltServerKit.ModelId });
        using var response = await client.PostAsync("/v1/chat/completions", body, token);
        check("basalt: forwards a streamed OpenAI request and response", response.IsSuccessStatusCode &&
            response.Content.Headers.ContentType?.MediaType == "text/event-stream" &&
            (await response.Content.ReadAsStringAsync(token)).Contains("data: reply"));
        client.DefaultRequestHeaders.Authorization = null;
        client.DefaultRequestHeaders.Add("x-api-key", TestKey);
        client.DefaultRequestHeaders.Add("anthropic-version", "2023-06-01");
        using var anthropic = await client.PostAsJsonAsync("/v1/messages", new { model = BasaltServerKit.ModelId }, token);
        check("basalt: forwards Anthropic credentials and version", anthropic.IsSuccessStatusCode);
        await using var closed = BasaltApiGateway.Create(IPAddress.Loopback, 0, port, new HashSet<IPAddress>(), TestKey);
        await closed.StartAsync(token);
        using var other = Client(closed);
        other.DefaultRequestHeaders.Authorization = new("Bearer", TestKey);
        using var forbidden = await other.GetAsync("/v1/models", token);
        check("basalt: clients outside the address list are refused even with a key", forbidden.StatusCode == HttpStatusCode.Forbidden);
    }

    static HttpClient Client(WebApplication app) => new(new SocketsHttpHandler { UseProxy = false })
        { BaseAddress = new Uri(app.Urls.Single()) };

    static bool Refused(string address)
    {
        try { _ = BasaltServerKit.PrivateAddress(address); return false; }
        catch (InvalidOperationException) { return true; }
    }
}
