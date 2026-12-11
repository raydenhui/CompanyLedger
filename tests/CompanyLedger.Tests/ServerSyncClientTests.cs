using System.Net;
using System.Text;
using CompanyLedger.Core;

namespace CompanyLedger.Tests;

public sealed class ServerSyncClientTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            if (request.Content is not null)
                LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
            return _responder(request);
        }
    }

    [Fact]
    public async Task CheckHealthAndFetchOverview_ValidatesInputsAndParsesOverview()
    {
        var handler = new StubHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath == "/api/v1/health")
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"status\":\"ok\",\"version\":\"0.1.0\",\"db\":\"ok\"}", Encoding.UTF8, "application/json"),
                };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"fc_name\":\"Seventh Dawn\",\"world\":\"Balmung\",\"total_records\":69,\"total_assets_gil\":12500000,\"chest_balance_gil\":12500000,\"member_deposits_gil\":50000000,\"outstanding_loans_gil\":0,\"net_operating_gil\":-37500000,\"reconciliation_ok\":true}",
                    Encoding.UTF8,
                    "application/json"),
            };
        });
        var client = new ServerSyncClient(new HttpClient(handler));

        var bad = await client.CheckHealthAsync("not-a-url");
        Assert.False(bad.Success);

        var ok = await client.CheckHealthAsync("http://127.0.0.1:8080/");
        Assert.True(ok.Success);

        var (ovRes, ov) = await client.FetchOverviewAsync("http://127.0.0.1:8080", "cl_test_secret_key");
        Assert.True(ovRes.Success);
        Assert.NotNull(ov);
        Assert.Equal("Seventh Dawn", ov!.FcName);
        Assert.Equal(12_500_000, ov.ChestBalanceGil);
        Assert.Equal("Bearer", handler.LastRequest?.Headers.Authorization?.Scheme);
        Assert.Equal("cl_test_secret_key", handler.LastRequest?.Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task PostAuditAndSyncSubmarines_RedactsTokenOnErrorsAndParsesResponses()
    {
        var handler = new StubHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath == "/api/v1/audits")
            {
                return new HttpResponseMessage(HttpStatusCode.Created)
                {
                    Content = new StringContent(
                        "{\"id\":1,\"audited_at\":\"2026-12-11T10:00:00Z\",\"audit_date\":\"2026-12-11\",\"audited_by\":\"Tataru Taru\",\"actual_gil\":12500000,\"expected_gil\":12500000,\"variance_gil\":0,\"status\":\"Matched\",\"notes\":\"OK\"}",
                        Encoding.UTF8,
                        "application/json"),
                };
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"ok\":true,\"fleet_slots_synced\":4,\"new_voyages\":2,\"stock_snapshot\":true}",
                    Encoding.UTF8,
                    "application/json"),
            };
        });
        var client = new ServerSyncClient(new HttpClient(handler));

        var (auditRes, audit) = await client.PostAuditAsync(
            "http://127.0.0.1:8080",
            "cl_secret_123",
            new ServerAuditRequest(12_500_000, "Tataru Taru", "2026-12-11", "OK"));
        Assert.True(auditRes.Success);
        Assert.Equal(0, audit?.VarianceGil);
        Assert.Contains("Matched", auditRes.Message);

        var subRes = await client.SyncSubmarinesAsync(
            "http://127.0.0.1:8080",
            "cl_secret_123",
            new ServerSubmarineSyncRequest(
                "2026-12-11T10:00:00Z",
                "Tataru Taru",
                [new ServerSubmarineDto(1, "Nebula", 120, "W+S+C+C+", "JORZ", 1800000000, 0, 0, 450000, 452000, [])],
                new ServerStockDto(400, 80, 900, 99)));
        Assert.True(subRes.Success);
        Assert.Contains("2 new voyage(s)", subRes.Message);

        var errHandler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"invalid or revoked api key\"}", Encoding.UTF8, "application/json"),
        });
        var errClient = new ServerSyncClient(new HttpClient(errHandler));
        var txErr = await errClient.PostTransactionAsync(
            "http://127.0.0.1:8080",
            "cl_super_secret_token",
            new ServerTransactionRequest("deposit", "", "", "Tataru Taru", 1000, "2026-12-11", 0, "Test"));
        Assert.False(txErr.Success);
        Assert.Contains("401", txErr.Message);
        Assert.DoesNotContain("cl_super_secret_token", txErr.Message);
    }
}
