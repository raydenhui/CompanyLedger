using System.Net;
using System.Text;
using CompanyLedger.Core;

namespace CompanyLedger.Tests;

public sealed class SyncClientTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        public Uri? LastUri { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastUri = request.RequestUri;
            if (request.Content is not null)
                LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
            return _responder(request);
        }
    }

    [Fact]
    public async Task PostDiscordWebhookAsync_ValidatesUrlAndReportsStatus()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NoContent));
        var client = new SyncClient(new HttpClient(handler));

        var missing = await client.PostDiscordWebhookAsync("", "{}");
        Assert.False(missing.Success);

        var ok = await client.PostDiscordWebhookAsync("https://discord.com/api/webhooks/1/abc", "{\"embeds\":[]}");
        Assert.True(ok.Success);
        Assert.Equal("https://discord.com/api/webhooks/1/abc", handler.LastUri?.ToString());

        var failHandler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("invalid embed", Encoding.UTF8, "application/json"),
        });
        var fail = await new SyncClient(new HttpClient(failHandler))
            .PostDiscordWebhookAsync("https://discord.com/api/webhooks/1/abc", "{}");
        Assert.False(fail.Success);
        Assert.Contains("400", fail.Message);
    }

    [Fact]
    public async Task PostAppsScriptAsync_ParsesStructuredResponse()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"ok\":true,\"message\":\"Audit matched! Variance: 0 Gil\"}", Encoding.UTF8, "application/json"),
        });
        var client = new SyncClient(new HttpClient(handler));

        var res = await client.PostAppsScriptAsync(
            "https://script.google.com/macros/s/abc/exec",
            new AppsScriptAuditPayload("audit", "secret", "2026-12-10", "nedyaR Sol", 24_814_682, "Clean"));

        Assert.True(res.Success);
        Assert.Equal("Audit matched! Variance: 0 Gil", res.Message);
        Assert.Contains("\"actualGil\":24814682", handler.LastBody);

        var rejectedHandler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"ok\":false,\"message\":\"Invalid sync token.\"}", Encoding.UTF8, "application/json"),
        });
        var rejected = await new SyncClient(new HttpClient(rejectedHandler))
            .PostAppsScriptAsync("https://script.google.com/macros/s/abc/exec", new { action = "ping" });

        Assert.False(rejected.Success);
        Assert.Equal("Invalid sync token.", rejected.Message);
    }
}
