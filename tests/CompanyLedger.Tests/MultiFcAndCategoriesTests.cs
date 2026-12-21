using System.Net;
using System.Text;
using CompanyLedger.Core;

namespace CompanyLedger.Tests;

public sealed class MultiFcAndCategoriesTests : IDisposable
{
    private readonly string _tempDir;

    public MultiFcAndCategoriesTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"cl-multifc-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(_responder(request));
        }
    }

    [Theory]
    [InlineData(0UL, "default")]
    [InlineData(9234567890123456789UL, "fc:9234567890123456789")]
    public void FromFcId_FormatsDefaultAndGameId(ulong fcId, string expected)
    {
        Assert.Equal(expected, FcProfileKey.FromFcId(fcId));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("default", "")]
    [InlineData("DEFAULT", "")]
    [InlineData("fc:12345", "fc12345")]
    [InlineData("fc:99/../../evil_name-1", "fc99evil_name-1")]
    public void FileSafeSuffix_SanitizesUnsafeCharacters(string fcKey, string expected)
    {
        Assert.Equal(expected, FcProfileKey.FileSafeSuffix(fcKey));
    }

    [Fact]
    public void MultiFcLedgerManager_IsolatesStoresAndMigratesLegacyOnce()
    {
        var manager = new MultiFcLedgerManager(_tempDir);
        var legacyStore = new LocalLedgerStore(manager.LegacyHistoryPath);
        legacyStore.AddTransaction(new FinanceTransactionDraft(
            TransactionKind.Deposit, "Member A", "", "2026-12-01", 500_000, "Seed"));

        var fc1Key = FcProfileKey.FromFcId(111);
        var fc2Key = FcProfileKey.FromFcId(222);

        var fc1Store = manager.GetStore(fc1Key);
        Assert.Equal(Path.Combine(_tempDir, "history-fc111.json"), manager.GetStorePath(fc1Key));
        Assert.Single(fc1Store.GetTransactions());
        Assert.Equal(500_000, fc1Store.ComputeOverview().ChestBalanceGil);

        // Once a per-FC file exists, a second FC must start empty instead of copying legacy history.json.
        var fc2Store = manager.GetStore(fc2Key);
        Assert.Equal(Path.Combine(_tempDir, "history-fc222.json"), manager.GetStorePath(fc2Key));
        Assert.Empty(fc2Store.GetTransactions());
        Assert.Equal(0, fc2Store.ComputeOverview().ChestBalanceGil);

        fc2Store.AddTransaction(new FinanceTransactionDraft(
            TransactionKind.Income, "Member B", "Submarine / Workshop", "2026-12-02", 250_000, "Salvage"));

        Assert.Equal(500_000, fc1Store.ComputeOverview().ChestBalanceGil);
        Assert.Equal(250_000, fc2Store.ComputeOverview().ChestBalanceGil);
    }

    [Fact]
    public void ComputeOverview_CountsBothSingularAndPluralWorkshopCategories()
    {
        var store = new LocalLedgerStore(Path.Combine(_tempDir, "workshop-cats.json"));
        store.AddTransaction(new FinanceTransactionDraft(
            TransactionKind.Income, "Member A", "Submarine / Workshop", "2026-12-01", 400_000, "Singular"));
        store.AddTransaction(new FinanceTransactionDraft(
            TransactionKind.Expense, "Member A", "Submarines / Workshop", "2026-12-02", 150_000, "Plural"));
        store.AddTransaction(new FinanceTransactionDraft(
            TransactionKind.Income, "Member A", "Market Board / Crafting", "2026-12-03", 100_000, "Other"));

        var overview = store.ComputeOverview();
        Assert.Equal(400_000, overview.SubRevenueGil);
        Assert.Equal(150_000, overview.SubCapexGil);
        Assert.Equal(250_000, overview.SubNetGil);
        Assert.Equal(500_000, overview.OperatingIncomeGil);
        Assert.Equal(150_000, overview.OperatingExpenseGil);
    }

    [Fact]
    public async Task ServerSyncClient_SendsFcHeadersWhenProvidedAndOmitsWhenEmpty()
    {
        var handler = new StubHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            var json = path switch
            {
                "/api/v1/overview" => "{\"fc_name\":\"Test FC\",\"world\":\"Mateus\",\"total_records\":1,\"total_assets_gil\":1000,\"chest_balance_gil\":1000,\"member_deposits_gil\":0,\"net_operating_gil\":1000,\"reconciliation_ok\":true}",
                "/api/v1/audits" => "{\"id\":1,\"audited_at\":\"2026-12-11T10:00:00Z\",\"audit_date\":\"2026-12-11\",\"audited_by\":\"Tester\",\"actual_gil\":1000,\"expected_gil\":1000,\"variance_gil\":0,\"status\":\"Matched\",\"notes\":\"OK\"}",
                "/api/v1/submarines/sync" => "{\"ok\":true,\"fleet_slots_synced\":1,\"new_voyages\":0,\"stock_snapshot\":false}",
                _ => "{\"ok\":true}",
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
        });
        var client = new ServerSyncClient(new HttpClient(handler));

        await client.FetchOverviewAsync("http://127.0.0.1:8080", "cl_key", fcId: "2", fcGameId: "998877");
        Assert.Equal("2", handler.LastRequest!.Headers.GetValues("X-FC-ID").Single());
        Assert.Equal("998877", handler.LastRequest!.Headers.GetValues("X-FC-Game-ID").Single());

        await client.PostAuditAsync(
            "http://127.0.0.1:8080", "cl_key",
            new ServerAuditRequest(1000, "Tester", "2026-12-11", "OK"),
            fcId: "  alt-fc  ", fcGameId: "555");
        Assert.Equal("alt-fc", handler.LastRequest!.Headers.GetValues("X-FC-ID").Single());
        Assert.Equal("555", handler.LastRequest!.Headers.GetValues("X-FC-Game-ID").Single());

        await client.PostGilDeltaAsync(
            "http://127.0.0.1:8080", "cl_key",
            new ServerDeltaRequest("2026-12-11T10:00:00Z", 500, 1000, 500, "Tester", "Delta"),
            fcId: "3");
        Assert.Equal("3", handler.LastRequest!.Headers.GetValues("X-FC-ID").Single());
        Assert.False(handler.LastRequest!.Headers.Contains("X-FC-Game-ID"));

        await client.SyncSubmarinesAsync(
            "http://127.0.0.1:8080", "cl_key",
            new ServerSubmarineSyncRequest("2026-12-11T10:00:00Z", "Tester", [], null),
            fcId: "", fcGameId: "  ");
        Assert.False(handler.LastRequest!.Headers.Contains("X-FC-ID"));
        Assert.False(handler.LastRequest!.Headers.Contains("X-FC-Game-ID"));

        await client.PostTransactionAsync(
            "http://127.0.0.1:8080", "cl_key",
            new ServerTransactionRequest("income", "operating", "Others", "Tester", 100, "2026-12-11", "Note"),
            fcId: "4", fcGameId: "1234");
        Assert.Equal("4", handler.LastRequest!.Headers.GetValues("X-FC-ID").Single());
        Assert.Equal("1234", handler.LastRequest!.Headers.GetValues("X-FC-Game-ID").Single());
    }

    [Fact]
    public async Task FetchCategoriesAndWorkspaces_ParsesServerItemsAndForwardsHeaders()
    {
        var handler = new StubHandler(req =>
        {
            var body = req.RequestUri!.AbsolutePath == "/api/v1/categories"
                ? "{\"items\":[{\"id\":1,\"kind\":\"income\",\"name\":\"Submarines / Workshop\",\"is_workshop_metric\":true},{\"id\":2,\"kind\":\"expense\",\"name\":\"Events\",\"is_workshop_metric\":false}]}"
                : "{\"items\":[{\"id\":1,\"slug\":\"main\",\"fc_game_id\":\"1001\",\"fc_name\":\"Main FC\",\"world\":\"Gilgamesh\",\"preset\":\"simple_treasury\"},{\"id\":2,\"slug\":\"alt\",\"fc_game_id\":null,\"fc_name\":\"Alt FC\",\"world\":\"Sargatanas\",\"preset\":\"workshop_focus\"}]}";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        });
        var client = new ServerSyncClient(new HttpClient(handler));

        var (catRes, cats) = await client.FetchCategoriesAsync(
            "http://127.0.0.1:8080", "cl_key", fcId: "alt", fcGameId: "2002");
        Assert.True(catRes.Success);
        Assert.Equal(2, cats.Count);
        Assert.Equal("Submarines / Workshop", cats[0].Name);
        Assert.True(cats[0].IsWorkshopMetric);
        Assert.Equal("expense", cats[1].Kind);
        Assert.Equal("Events", cats[1].Name);
        Assert.Equal("alt", handler.LastRequest!.Headers.GetValues("X-FC-ID").Single());
        Assert.Equal("2002", handler.LastRequest!.Headers.GetValues("X-FC-Game-ID").Single());

        var (wsRes, workspaces) = await client.FetchWorkspacesAsync("http://127.0.0.1:8080", "cl_key");
        Assert.True(wsRes.Success);
        Assert.Equal(2, workspaces.Count);
        Assert.Equal("main", workspaces[0].Slug);
        Assert.Equal("1001", workspaces[0].FcGameId);
        Assert.Equal("simple_treasury", workspaces[0].Preset);
        Assert.Equal("Alt FC", workspaces[1].FcName);
        Assert.Null(workspaces[1].FcGameId);
        Assert.Equal("workshop_focus", workspaces[1].Preset);
    }
}
