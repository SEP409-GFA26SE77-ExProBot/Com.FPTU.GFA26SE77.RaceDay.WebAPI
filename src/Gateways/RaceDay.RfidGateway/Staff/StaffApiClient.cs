using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.Staff;

public enum StaffCallKind
{
    Ok,
    Unauthorized,
    Forbidden,
    Unavailable,
    Busy,
    UnassignedTag,
    BadRequest,
    Retryable,
    Offline,
    Cancelled
}

public sealed record StaffCall<T>(StaffCallKind Kind, T? Value, string Message, string? Code = null)
{
    public bool Succeeded => Kind == StaffCallKind.Ok;
}

public sealed record StaffAssignmentItem(
    Guid MemberId,
    Guid EventId,
    Guid DistanceId,
    Guid CheckpointId,
    string? ExternalId,
    string? StationId,
    string? EventName,
    string? CheckpointName);

public sealed record StaffReaderItem(
    string? ReaderId,
    Guid EventId,
    Guid DistanceId,
    Guid CheckpointId,
    string? StationId,
    string? EventName,
    string? CheckpointName);

public sealed record StaffSessionItem(
    Guid SessionId,
    string? Secret,
    DateTime ExpiresAtUtc,
    DateTime ServerNowUtc,
    string? State,
    string? BoardMode,
    Guid EventId = default,
    Guid DistanceId = default,
    Guid CheckpointId = default,
    string? ReaderId = null);

public sealed record StaffTimelineRow(
    Guid Id,
    long Sequence,
    DateTime OccurredAtUtc,
    string? BibNumber,
    Guid? CheckpointId,
    string? SourceType,
    bool Simulated);

public sealed class StaffApiClient : IDisposable
{
    public const string StaffForbiddenCode = "staff-forbidden";
    public const string SessionHeader = "X-Staff-Session";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;

    public StaffApiClient(string baseUrl, HttpMessageHandler? handler = null)
    {
        if (!GatewayConfigRules.IsValidBaseUrl(baseUrl))
        {
            throw new ArgumentException("API BaseUrl không hợp lệ.", nameof(baseUrl));
        }

        BaseUrl = baseUrl.Trim().TrimEnd('/');
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(20);
    }

    public string BaseUrl { get; }

    public Task<StaffCall<List<StaffAssignmentItem>>> ListAssignmentsAsync(string accessToken, CancellationToken cancellationToken)
        => SendAsync<List<StaffAssignmentItem>>(HttpMethod.Get, "/api/v1/race-monitoring/rfid/staff/assignments", accessToken, null, null, cancellationToken);

    public Task<StaffCall<List<StaffReaderItem>>> ListReadersAsync(string accessToken, Guid eventId, CancellationToken cancellationToken)
        => SendAsync<List<StaffReaderItem>>(
            HttpMethod.Get,
            $"/api/v1/race-monitoring/rfid/staff/readers?eventId={eventId:D}",
            accessToken,
            null,
            null,
            cancellationToken);

    public Task<StaffCall<StaffReaderItem>> GetReaderAsync(string accessToken, string readerId, CancellationToken cancellationToken)
        => SendAsync<StaffReaderItem>(
            HttpMethod.Get,
            $"/api/v1/race-monitoring/rfid/staff/readers/{Uri.EscapeDataString(readerId)}",
            accessToken,
            null,
            null,
            cancellationToken);

    public Task<StaffCall<StaffSessionItem>> OpenAsync(
        string accessToken,
        Guid eventId,
        string readerId,
        CancellationToken cancellationToken)
        => SendAsync<StaffSessionItem>(
            HttpMethod.Post,
            "/api/v1/race-monitoring/rfid/staff/sessions",
            accessToken,
            null,
            new { eventId, readerId },
            cancellationToken);

    public Task<StaffCall<StaffSessionItem>> StatusAsync(
        string accessToken,
        Guid sessionId,
        string sessionSecret,
        CancellationToken cancellationToken)
        => SendAsync<StaffSessionItem>(
            HttpMethod.Get,
            $"/api/v1/race-monitoring/rfid/staff/sessions/{sessionId:D}",
            accessToken,
            sessionSecret,
            null,
            cancellationToken);

    public Task<StaffCall<StaffSessionItem>> RenewAsync(
        string accessToken,
        Guid sessionId,
        string sessionSecret,
        CancellationToken cancellationToken)
        => SendAsync<StaffSessionItem>(
            HttpMethod.Post,
            $"/api/v1/race-monitoring/rfid/staff/sessions/{sessionId:D}/renew",
            accessToken,
            sessionSecret,
            new { },
            cancellationToken);

    public Task<StaffCall<StaffSessionItem>> SetScanAsync(
        string accessToken,
        Guid sessionId,
        string sessionSecret,
        bool scanning,
        CancellationToken cancellationToken)
        => SendAsync<StaffSessionItem>(
            scanning ? HttpMethod.Post : HttpMethod.Post,
            scanning
                ? $"/api/v1/race-monitoring/rfid/staff/sessions/{sessionId:D}/scan"
                : $"/api/v1/race-monitoring/rfid/staff/sessions/{sessionId:D}/scan/stop",
            accessToken,
            sessionSecret,
            new { },
            cancellationToken);

    public Task<StaffCall<JsonElement>> CloseAsync(
        string accessToken,
        Guid sessionId,
        string sessionSecret,
        CancellationToken cancellationToken)
        => SendAsync<JsonElement>(
            HttpMethod.Delete,
            $"/api/v1/race-monitoring/rfid/staff/sessions/{sessionId:D}",
            accessToken,
            sessionSecret,
            null,
            cancellationToken);

    public Task<StaffCall<JsonElement>> SubmitTimingAsync(
        string accessToken,
        Guid sessionId,
        string sessionSecret,
        Guid readId,
        string readerId,
        string tagId,
        DateTime observedAtUtc,
        CancellationToken cancellationToken)
        => SendAsync<JsonElement>(
            HttpMethod.Post,
            $"/api/v1/race-monitoring/rfid/staff/sessions/{sessionId:D}/timing-reads",
            accessToken,
            sessionSecret,
            new
            {
                readId,
                readerId,
                tagScheme = "EPC",
                tagId,
                observedAtUtc,
                timestampSource = Timing.TimestampSources.GatewayClock
            },
            cancellationToken);

    public Task<StaffCall<List<StaffTimelineRow>>> TimelineAsync(
        string accessToken,
        Guid sessionId,
        string sessionSecret,
        long? afterSequence,
        CancellationToken cancellationToken)
    {
        var path = $"/api/v1/race-monitoring/rfid/staff/sessions/{sessionId:D}/timeline";
        if (afterSequence is long after)
        {
            path += $"?afterSequence={after.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        }

        return SendAsync<List<StaffTimelineRow>>(HttpMethod.Get, path, accessToken, sessionSecret, null, cancellationToken);
    }

    public void Dispose() => _http.Dispose();

    private async Task<StaffCall<T>> SendAsync<T>(
        HttpMethod method,
        string path,
        string? accessToken,
        string? sessionSecret,
        object? body,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(method, BaseUrl + path);
            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            }

            if (!string.IsNullOrWhiteSpace(sessionSecret))
            {
                request.Headers.TryAddWithoutValidation(SessionHeader, sessionSecret);
            }

            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: Json);
            }

            using var response = await _http.SendAsync(request, cancellationToken);
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var message = ReadError(text) ?? response.StatusCode.ToString();
                return new StaffCall<T>(Classify((int)response.StatusCode, message), default, message, ReadCode(text));
            }

            if (typeof(T) == typeof(JsonElement))
            {
                using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
                return new StaffCall<T>(StaffCallKind.Ok, (T)(object)document.RootElement.Clone(), "");
            }

            var value = JsonSerializer.Deserialize<T>(text, Json);
            return new StaffCall<T>(StaffCallKind.Ok, value, "");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return new StaffCall<T>(StaffCallKind.Cancelled, default, "Đã hủy thao tác.");
            }

            return new StaffCall<T>(StaffCallKind.Offline, default, "Mất kết nối tới RaceDay.");
        }
    }

    public static StaffCallKind Classify(int status, string? error)
    {
        if (status == 401)
        {
            return StaffCallKind.Unauthorized;
        }

        if (status == 403)
        {
            return StaffCallKind.Forbidden;
        }

        if (status == 503)
        {
            return StaffCallKind.Unavailable;
        }

        if (status == 409)
        {
            return StaffCallKind.Busy;
        }

        if (status == 400 && error?.Contains("Thẻ chưa được gán", StringComparison.OrdinalIgnoreCase) == true)
        {
            return StaffCallKind.UnassignedTag;
        }

        if (status == 400)
        {
            return StaffCallKind.BadRequest;
        }

        if (status is 408 or 429 || status >= 500)
        {
            return StaffCallKind.Retryable;
        }

        return StaffCallKind.BadRequest;
    }

    private static string? ReadError(string text)
    {
        return ReadString(text, "error");
    }

    private static string? ReadCode(string text)
    {
        return ReadString(text, "code");
    }

    private static string? ReadString(string text, string name)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.TryGetProperty(name, out var value) ? value.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
