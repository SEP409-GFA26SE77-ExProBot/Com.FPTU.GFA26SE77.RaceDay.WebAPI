using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.Organizer;

public sealed class OrganizerApiClient : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;

    public OrganizerApiClient(HttpMessageHandler? handler = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(20);
    }

    public async Task<ApiCall<string>> ProbeRaceDayAsync(string baseUrl, CancellationToken cancellationToken)
    {
        var result = await SendAsync<HealthBody>(
            baseUrl, HttpMethod.Get, RaceDayApiRoutes.Health, bearer: null, body: null, cancellationToken);
        return result.Succeeded
            ? ApiCall<string>.Ok("Đã kết nối RaceDay.")
            : ApiCall<string>.Fail(result.Failure);
    }

    public async Task<ApiCall<LoginSession>> LoginAsync(
        string baseUrl,
        string username,
        string password,
        CancellationToken cancellationToken)
    {
        var result = await SendAsync<LoginSession>(
            baseUrl,
            HttpMethod.Post,
            RaceDayApiRoutes.Login,
            bearer: null,
            new LoginBody(username.Trim(), password),
            cancellationToken);
        if (!result.Succeeded)
        {
            return result;
        }

        if (string.IsNullOrWhiteSpace(result.Value?.AccessToken))
        {
            return ApiCall<LoginSession>.Fail(new OrganizerFailure(OrganizerFailureKind.Other, "RaceDay không trả access token."));
        }

        return result;
    }

    public Task<ApiCall<List<OrganizerEventItem>>> ListEventsAsync(
        string baseUrl, string accessToken, CancellationToken cancellationToken) =>
        SendAsync<List<OrganizerEventItem>>(baseUrl, HttpMethod.Get, RaceDayApiRoutes.MyEvents, accessToken, null, cancellationToken);

    public Task<ApiCall<OrganizerDistancePage>> ListDistancesAsync(
        string baseUrl, string accessToken, Guid eventId, CancellationToken cancellationToken) =>
        SendAsync<OrganizerDistancePage>(baseUrl, HttpMethod.Get, RaceDayApiRoutes.Distances(eventId), accessToken, null, cancellationToken);

    public Task<ApiCall<List<RfidCheckpointItem>>> ListCheckpointsAsync(
        string baseUrl, string accessToken, Guid eventId, Guid distanceId, CancellationToken cancellationToken) =>
        SendAsync<List<RfidCheckpointItem>>(
            baseUrl, HttpMethod.Get, RaceDayApiRoutes.Checkpoints(eventId, distanceId), accessToken, null, cancellationToken);

    public Task<ApiCall<List<RfidReaderItem>>> ListReadersAsync(
        string baseUrl, string accessToken, Guid eventId, CancellationToken cancellationToken) =>
        SendAsync<List<RfidReaderItem>>(baseUrl, HttpMethod.Get, RaceDayApiRoutes.Readers(eventId), accessToken, null, cancellationToken);

    public async Task<ApiCall<ServerAssignmentItem?>> LookupAssignmentAsync(
        string baseUrl,
        string accessToken,
        Guid eventId,
        Guid registrationId,
        CancellationToken cancellationToken)
    {
        if (!GatewayConfigRules.IsValidBaseUrl(baseUrl))
        {
            return ApiCall<ServerAssignmentItem?>.Fail(new OrganizerFailure(OrganizerFailureKind.Other, "API BaseUrl không hợp lệ."));
        }

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                Root(baseUrl) + RaceDayApiRoutes.AssignmentsQuery(eventId, registrationId));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken.Trim());
            using var response = await _http.SendAsync(request, cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return ApiCall<ServerAssignmentItem?>.Ok(null);
            }

            if (!response.IsSuccessStatusCode)
            {
                var error = await ReadErrorAsync(response, cancellationToken);
                return ApiCall<ServerAssignmentItem?>.Fail(OrganizerFailures.FromHttp((int)response.StatusCode, error));
            }

            var value = await response.Content.ReadFromJsonAsync<ServerAssignmentItem>(Json, cancellationToken);
            return ApiCall<ServerAssignmentItem?>.Ok(value);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            if (ex is JsonException)
            {
                return ApiCall<ServerAssignmentItem?>.Fail(new OrganizerFailure(OrganizerFailureKind.Other, "RaceDay trả dữ liệu không đọc được."));
            }

            return ApiCall<ServerAssignmentItem?>.Fail(OrganizerFailures.FromTransport(ex, cancellationToken));
        }
    }

    public Task<ApiCall<List<RegistrationItem>>> ListRegistrationsAsync(
        string baseUrl, string accessToken, Guid eventId, CancellationToken cancellationToken) =>
        SendAsync<List<RegistrationItem>>(baseUrl, HttpMethod.Get, RaceDayApiRoutes.Registrations(eventId), accessToken, null, cancellationToken);

    public Task<ApiCall<IssuedPairingCode>> IssuePairingCodeAsync(
        string baseUrl, string accessToken, Guid eventId, Guid distanceId, Guid checkpointId, CancellationToken cancellationToken) =>
        SendAsync<IssuedPairingCode>(
            baseUrl,
            HttpMethod.Post,
            RaceDayApiRoutes.PairingCodes,
            accessToken,
            new IssueBody(eventId, distanceId, checkpointId),
            cancellationToken);

    public Task<ApiCall<IssuedPairingCode>> ReissuePairingCodeAsync(
        string baseUrl, string accessToken, string readerId, CancellationToken cancellationToken) =>
        SendAsync<IssuedPairingCode>(
            baseUrl, HttpMethod.Post, RaceDayApiRoutes.Reissue(readerId), accessToken, new { }, cancellationToken);

    public Task<ApiCall<ReaderRevocationItem>> RevokeAsync(
        string baseUrl, string accessToken, string readerId, CancellationToken cancellationToken) =>
        SendAsync<ReaderRevocationItem>(
            baseUrl, HttpMethod.Post, RaceDayApiRoutes.Revoke(readerId), accessToken, new { }, cancellationToken);

    public Task<ApiCall<ReadRequestItem>> CreateReadRequestAsync(
        string baseUrl, string accessToken, Guid eventId, Guid registrationId, string readerId, CancellationToken cancellationToken) =>
        SendAsync<ReadRequestItem>(
            baseUrl,
            HttpMethod.Post,
            RaceDayApiRoutes.ReadRequests,
            accessToken,
            new ReadBody(eventId, registrationId, readerId),
            cancellationToken);

    public Task<ApiCall<ReadRequestItem>> GetReadRequestAsync(
        string baseUrl, string accessToken, Guid requestId, CancellationToken cancellationToken) =>
        SendAsync<ReadRequestItem>(baseUrl, HttpMethod.Get, RaceDayApiRoutes.ReadRequest(requestId), accessToken, null, cancellationToken);

    public Task<ApiCall<ReadRequestItem>> CancelAsync(
        string baseUrl, string accessToken, Guid requestId, CancellationToken cancellationToken) =>
        SendAsync<ReadRequestItem>(baseUrl, HttpMethod.Post, RaceDayApiRoutes.CancelRead(requestId), accessToken, new { }, cancellationToken);

    public Task<ApiCall<SyncedAssignmentItem>> SyncAssignmentAsync(
        string baseUrl,
        string accessToken,
        Guid eventId,
        Guid registrationId,
        string tagId,
        CancellationToken cancellationToken) =>
        SendAsync<SyncedAssignmentItem>(
            baseUrl,
            HttpMethod.Put,
            RaceDayApiRoutes.Assignments,
            accessToken,
            new SyncAssignmentBody(eventId, registrationId, tagId),
            cancellationToken);

    public Task<ApiCall<AssignmentItem>> ConfirmAssignmentAsync(
        string baseUrl, string accessToken, Guid requestId, string tagId, CancellationToken cancellationToken) =>
        SendAsync<AssignmentItem>(
            baseUrl,
            HttpMethod.Post,
            RaceDayApiRoutes.Assignments,
            accessToken,
            new AssignBody(requestId, tagId),
            cancellationToken);

    public Task<ApiCall<ReaderModeItem>> StartCheckpointScanAsync(
        string baseUrl, string accessToken, string readerId, CancellationToken cancellationToken) =>
        SendAsync<ReaderModeItem>(
            baseUrl, HttpMethod.Post, RaceDayApiRoutes.CheckpointScan(readerId), accessToken, new { }, cancellationToken);

    public Task<ApiCall<TimelinePage>> ListTimelineAsync(
        string baseUrl, string accessToken, Guid eventId, string bibNumber, Guid? distanceId, CancellationToken cancellationToken) =>
        SendAsync<TimelinePage>(
            baseUrl, HttpMethod.Get, RaceDayApiRoutes.Timeline(eventId, bibNumber, distanceId), accessToken, null, cancellationToken);

    public void Dispose() => _http.Dispose();

    private async Task<ApiCall<T>> SendAsync<T>(
        string baseUrl,
        HttpMethod method,
        string path,
        string? bearer,
        object? body,
        CancellationToken cancellationToken)
    {
        if (!GatewayConfigRules.IsValidBaseUrl(baseUrl))
        {
            return ApiCall<T>.Fail(new OrganizerFailure(OrganizerFailureKind.Other, "API BaseUrl không hợp lệ."));
        }

        try
        {
            using var request = new HttpRequestMessage(method, Root(baseUrl) + path);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (!string.IsNullOrWhiteSpace(bearer))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer.Trim());
            }

            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: Json);
            }

            using var response = await _http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var error = await ReadErrorAsync(response, cancellationToken);
                return ApiCall<T>.Fail(OrganizerFailures.FromHttp((int)response.StatusCode, error));
            }

            if (response.Content.Headers.ContentLength == 0)
            {
                return ApiCall<T>.Ok(default);
            }

            var value = await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken);
            return ApiCall<T>.Ok(value);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            if (ex is JsonException)
            {
                return ApiCall<T>.Fail(new OrganizerFailure(OrganizerFailureKind.Other, "RaceDay trả dữ liệu không đọc được."));
            }

            return ApiCall<T>.Fail(OrganizerFailures.FromTransport(ex, cancellationToken));
        }
    }

    private static async Task<string?> ReadErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
            {
                return error.GetString();
            }
        }
        catch (JsonException)
        {
        }

        var compact = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return compact.Length > 240 ? compact[..240] : compact;
    }

    private static string Root(string baseUrl) => baseUrl.Trim().TrimEnd('/');

    private sealed record HealthBody(string? Module, string? Status);

    private sealed record LoginBody(string Username, string Password);

    private sealed record IssueBody(Guid EventId, Guid DistanceId, Guid CheckpointId);

    private sealed record ReadBody(Guid EventId, Guid RegistrationId, string ReaderId);

    private sealed record AssignBody(Guid RequestId, string TagId);

    private sealed record SyncAssignmentBody(Guid EventId, Guid RegistrationId, string TagId);
}
