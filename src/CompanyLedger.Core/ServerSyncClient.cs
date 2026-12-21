using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace CompanyLedger.Core;

public sealed class ServerSyncClient
{
    private readonly HttpClient _httpClient;

    public ServerSyncClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<SyncResult> CheckHealthAsync(
        string serverUrl,
        CancellationToken cancellationToken = default)
    {
        if (!TryBuildApiUri(serverUrl, "/api/v1/health", out var uri, out var err))
            return new SyncResult(false, err);

        try
        {
            using var response = await _httpClient.GetAsync(uri, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return new SyncResult(false, FormatHttpError(response.StatusCode, body));

            return new SyncResult(true, "Connected to CompanyLedger-Server.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new SyncResult(false, $"Server health check failed: {ex.Message}");
        }
    }

    public async Task<(SyncResult Result, ServerOverviewDto? Overview)> FetchOverviewAsync(
        string serverUrl,
        string apiKey,
        CancellationToken cancellationToken = default,
        string? fcId = null,
        string? fcGameId = null)
    {
        if (!TryBuildAuthInputs(serverUrl, apiKey, "/api/v1/overview", out var uri, out var token, out var err))
            return (new SyncResult(false, err), null);

        try
        {
            using var req = CreateAuthGet(uri, token, fcId, fcGameId);
            using var response = await _httpClient.SendAsync(req, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return (new SyncResult(false, FormatHttpError(response.StatusCode, body)), null);

            var overview = JsonSerializer.Deserialize<ServerOverviewDto>(body);
            if (overview is null)
                return (new SyncResult(false, "Server returned an empty overview response."), null);

            return (new SyncResult(true, $"Loaded {overview.FcName} overview ({overview.ChestBalanceGil:N0} Gil)."), overview);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return (new SyncResult(false, $"Failed to fetch overview: {ex.Message}"), null);
        }
    }

    public async Task<(SyncResult Result, IReadOnlyList<ServerCategoryDto> Categories)> FetchCategoriesAsync(
        string serverUrl,
        string apiKey,
        CancellationToken cancellationToken = default,
        string? fcId = null,
        string? fcGameId = null)
    {
        if (!TryBuildAuthInputs(serverUrl, apiKey, "/api/v1/categories", out var uri, out var token, out var err))
            return (new SyncResult(false, err), []);

        try
        {
            using var req = CreateAuthGet(uri, token, fcId, fcGameId);
            using var response = await _httpClient.SendAsync(req, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return (new SyncResult(false, FormatHttpError(response.StatusCode, body)), []);

            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("items", out var itemsEl) || itemsEl.ValueKind != JsonValueKind.Array)
                return (new SyncResult(true, "Loaded 0 categories."), []);

            var list = JsonSerializer.Deserialize<List<ServerCategoryDto>>(itemsEl.GetRawText()) ?? [];
            return (new SyncResult(true, $"Loaded {list.Count} categories from server."), list);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return (new SyncResult(false, $"Failed to fetch categories: {ex.Message}"), []);
        }
    }

    public async Task<(SyncResult Result, IReadOnlyList<ServerWorkspaceDto> Workspaces)> FetchWorkspacesAsync(
        string serverUrl,
        string apiKey,
        CancellationToken cancellationToken = default)
    {
        if (!TryBuildAuthInputs(serverUrl, apiKey, "/api/v1/fcs", out var uri, out var token, out var err))
            return (new SyncResult(false, err), []);

        try
        {
            using var req = CreateAuthGet(uri, token, null, null);
            using var response = await _httpClient.SendAsync(req, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return (new SyncResult(false, FormatHttpError(response.StatusCode, body)), []);

            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("items", out var itemsEl) || itemsEl.ValueKind != JsonValueKind.Array)
                return (new SyncResult(true, "Loaded 0 FC workspaces."), []);

            var list = JsonSerializer.Deserialize<List<ServerWorkspaceDto>>(itemsEl.GetRawText()) ?? [];
            return (new SyncResult(true, $"Loaded {list.Count} FC workspace(s)."), list);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return (new SyncResult(false, $"Failed to fetch FC workspaces: {ex.Message}"), []);
        }
    }

    public async Task<(SyncResult Result, ServerAuditRecordDto? Saved)> PostAuditAsync(
        string serverUrl,
        string apiKey,
        ServerAuditRequest payload,
        CancellationToken cancellationToken = default,
        string? fcId = null,
        string? fcGameId = null)
    {
        if (!TryBuildAuthInputs(serverUrl, apiKey, "/api/v1/audits", out var uri, out var token, out var err))
            return (new SyncResult(false, err), null);

        try
        {
            using var req = CreateJsonPost(HttpMethod.Post, uri, token, payload, fcId, fcGameId);
            using var response = await _httpClient.SendAsync(req, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return (new SyncResult(false, FormatHttpError(response.StatusCode, body)), null);

            var saved = JsonSerializer.Deserialize<ServerAuditRecordDto>(body);
            var msg = saved is not null
                ? $"Server audit saved ({saved.Status}). Variance: {saved.VarianceGil:+#,##0;-#,##0;0} Gil."
                : "Server audit saved.";
            return (new SyncResult(true, msg), saved);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return (new SyncResult(false, $"Server audit failed: {ex.Message}"), null);
        }
    }

    public async Task<SyncResult> PostGilDeltaAsync(
        string serverUrl,
        string apiKey,
        ServerDeltaRequest payload,
        CancellationToken cancellationToken = default,
        string? fcId = null,
        string? fcGameId = null)
    {
        if (!TryBuildAuthInputs(serverUrl, apiKey, "/api/v1/chest/deltas", out var uri, out var token, out var err))
            return new SyncResult(false, err);

        try
        {
            using var req = CreateJsonPost(HttpMethod.Post, uri, token, payload, fcId, fcGameId);
            using var response = await _httpClient.SendAsync(req, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return new SyncResult(false, FormatHttpError(response.StatusCode, body));

            return new SyncResult(true, "Synced Chest Gil delta to server.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new SyncResult(false, $"Server delta sync failed: {ex.Message}");
        }
    }

    public async Task<SyncResult> SyncSubmarinesAsync(
        string serverUrl,
        string apiKey,
        ServerSubmarineSyncRequest payload,
        CancellationToken cancellationToken = default,
        string? fcId = null,
        string? fcGameId = null)
    {
        if (!TryBuildAuthInputs(serverUrl, apiKey, "/api/v1/submarines/sync", out var uri, out var token, out var err))
            return new SyncResult(false, err);

        try
        {
            using var req = CreateJsonPost(HttpMethod.Put, uri, token, payload, fcId, fcGameId);
            using var response = await _httpClient.SendAsync(req, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return new SyncResult(false, FormatHttpError(response.StatusCode, body));

            var parsed = JsonSerializer.Deserialize<ServerSubmarineSyncResponse>(body);
            var msg = parsed is not null
                ? $"Synced {parsed.FleetSlotsSynced} sub(s) to server ({parsed.NewVoyages} new voyage(s))."
                : "Synced submarines to server.";
            return new SyncResult(true, msg);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new SyncResult(false, $"Server submarine sync failed: {ex.Message}");
        }
    }

    public async Task<SyncResult> PostTransactionAsync(
        string serverUrl,
        string apiKey,
        ServerTransactionRequest payload,
        CancellationToken cancellationToken = default,
        string? fcId = null,
        string? fcGameId = null)
    {
        if (!TryBuildAuthInputs(serverUrl, apiKey, "/api/v1/transactions", out var uri, out var token, out var err))
            return new SyncResult(false, err);

        try
        {
            using var req = CreateJsonPost(HttpMethod.Post, uri, token, payload, fcId, fcGameId);
            using var response = await _httpClient.SendAsync(req, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return new SyncResult(false, FormatHttpError(response.StatusCode, body));

            return new SyncResult(true, $"Logged {payload.Kind} ({payload.AmountGil:N0} Gil) to server.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new SyncResult(false, $"Server transaction failed: {ex.Message}");
        }
    }

    private static void AttachFcHeaders(HttpRequestMessage req, string? fcId, string? fcGameId)
    {
        if (!string.IsNullOrWhiteSpace(fcId))
            req.Headers.TryAddWithoutValidation("X-FC-ID", fcId.Trim());
        if (!string.IsNullOrWhiteSpace(fcGameId))
            req.Headers.TryAddWithoutValidation("X-FC-Game-ID", fcGameId.Trim());
    }

    private static HttpRequestMessage CreateAuthGet(Uri uri, string token, string? fcId, string? fcGameId)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, uri);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        AttachFcHeaders(req, fcId, fcGameId);
        return req;
    }

    private static HttpRequestMessage CreateJsonPost<T>(HttpMethod method, Uri uri, string token, T payload, string? fcId = null, string? fcGameId = null)
    {
        var req = new HttpRequestMessage(method, uri);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        AttachFcHeaders(req, fcId, fcGameId);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        return req;
    }

    private static bool TryBuildAuthInputs(
        string serverUrl,
        string apiKey,
        string path,
        out Uri uri,
        out string token,
        out string error)
    {
        token = string.Empty;
        if (!TryBuildApiUri(serverUrl, path, out uri, out error))
            return false;

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            error = "CompanyLedger-Server API Key is not configured.";
            return false;
        }
        token = apiKey.Trim();
        return true;
    }

    private static bool TryBuildApiUri(string serverUrl, string path, out Uri uri, out string error)
    {
        uri = null!;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(serverUrl))
        {
            error = "CompanyLedger-Server URL is not configured.";
            return false;
        }

        var trimmed = serverUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
        {
            error = "CompanyLedger-Server URL must start with http:// or https://.";
            return false;
        }

        uri = new Uri(baseUri.ToString().TrimEnd('/') + path);
        return true;
    }

    private static string FormatHttpError(System.Net.HttpStatusCode statusCode, string body)
    {
        var code = (int)statusCode;
        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                    doc.RootElement.TryGetProperty("error", out var errProp) &&
                    errProp.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(errProp.GetString()))
                {
                    return $"Server HTTP {code}: {errProp.GetString()}";
                }
            }
            catch (JsonException)
            {
            }
        }
        var snippet = body.Length <= 140 ? body : $"{body[..140]}...";
        return string.IsNullOrWhiteSpace(snippet)
            ? $"Server HTTP {code}."
            : $"Server HTTP {code}: {snippet}";
    }
}
