using System.Text;
using System.Text.Json;

namespace CompanyLedger.Core;

public sealed record SyncResult(bool Success, string Message);

public sealed class SyncClient
{
    private readonly HttpClient _httpClient;

    public SyncClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<SyncResult> PostDiscordWebhookAsync(
        string webhookUrl,
        string jsonPayload,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(webhookUrl))
            return new SyncResult(false, "Discord Webhook URL is not configured.");

        if (!Uri.TryCreate(webhookUrl.Trim(), UriKind.Absolute, out var uri))
            return new SyncResult(false, "Discord Webhook URL is invalid.");

        try
        {
            using var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
            using var response = await _httpClient.PostAsync(uri, content, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                return new SyncResult(false, $"Discord HTTP {(int)response.StatusCode}: {Truncate(body, 160)}");
            }
            return new SyncResult(true, "Sent embed to Discord Webhook.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new SyncResult(false, $"Discord request failed: {ex.Message}");
        }
    }

    public async Task<SyncResult> PostAppsScriptAsync<TPayload>(
        string webAppUrl,
        TPayload payload,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(webAppUrl))
            return new SyncResult(false, "Apps Script Web App URL is not configured.");

        if (!Uri.TryCreate(webAppUrl.Trim(), UriKind.Absolute, out var uri))
            return new SyncResult(false, "Apps Script Web App URL is invalid.");

        try
        {
            var json = JsonSerializer.Serialize(payload);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await _httpClient.PostAsync(uri, content, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
                return new SyncResult(false, $"Apps Script HTTP {(int)response.StatusCode}: {Truncate(body, 180)}");

            if (TryParseAppsScriptResponse(body, out var ok, out var msg))
                return new SyncResult(ok, msg);

            return new SyncResult(true, "Synced with Google Sheet.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new SyncResult(false, $"Apps Script request failed: {ex.Message}");
        }
    }

    private static bool TryParseAppsScriptResponse(string body, out bool ok, out string message)
    {
        ok = false;
        message = string.Empty;
        if (string.IsNullOrWhiteSpace(body))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return false;

            ok = doc.RootElement.TryGetProperty("ok", out var okProp) &&
                 okProp.ValueKind == JsonValueKind.True;

            if (doc.RootElement.TryGetProperty("message", out var msgProp) &&
                msgProp.ValueKind == JsonValueKind.String)
            {
                message = msgProp.GetString() ?? (ok ? "Synced." : "Apps Script rejected request.");
                return true;
            }

            if (doc.RootElement.TryGetProperty("error", out var errProp) &&
                errProp.ValueKind == JsonValueKind.String)
            {
                message = errProp.GetString() ?? "Apps Script returned an error.";
                return true;
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : $"{s[..max]}...";
}
