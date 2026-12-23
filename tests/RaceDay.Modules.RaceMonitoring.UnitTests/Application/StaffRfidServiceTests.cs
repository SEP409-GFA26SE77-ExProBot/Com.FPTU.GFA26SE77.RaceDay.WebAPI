using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.RateLimiting;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using NSubstitute;
using RaceDay.Modules.Event.Application.Staff;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Map.Contracts.Courses;
using RaceDay.Modules.RaceMonitoring.Api;
using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Application.Rfid;
using RaceDay.Modules.RaceMonitoring.Application.TimingReads;
using RaceDay.Modules.RaceMonitoring.Domain;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;
using RaceDay.Shared.Web.Auth;

namespace RaceDay.Modules.RaceMonitoring.UnitTests.Application;

public sealed class StaffRfidServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 1, 0, 0, DateTimeKind.Utc);
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid EventId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid DistanceId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid CheckpointId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid OtherCheckpointId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");

    [Fact]
    public async Task Paired_reader_on_the_granted_checkpoint_can_open_scan_and_time()
    {
        var harness = await HarnessAsync();
        var readers = await harness.Service.ListReadersAsync(EventId, CancellationToken.None);
        var reader = Assert.Single(readers);
        Assert.Equal(harness.ReaderId, reader.ReaderId);
        Assert.DoesNotContain("secret", reader.ToString(), StringComparison.OrdinalIgnoreCase);

        var opened = await harness.Service.OpenAsync(EventId, harness.ReaderId, Now.AddHours(2), CancellationToken.None);
        Assert.Equal("idle", opened.State);
        Assert.False(string.IsNullOrWhiteSpace(opened.Secret));

        var organizer = Guid.NewGuid();
        var blocking = harness.Board.Create(EventId, Guid.NewGuid(), harness.ReaderId, organizer);
        await Assert.ThrowsAsync<RfidConflictException>(() =>
            harness.Service.SetScanningAsync(opened.SessionId, opened.Secret, true, CancellationToken.None));
        Assert.Equal(RfidReaderModes.Assign, harness.Board.ModeOf(harness.ReaderId));
        harness.Board.Cancel(blocking.RequestId, organizer);

        var request = harness.Board.Create(EventId, Guid.NewGuid(), harness.ReaderId, organizer);
        harness.Board.ClaimNext(harness.ReaderId, null);
        harness.Board.Observe(request.RequestId, harness.ReaderId, ["EPC1"]);
        harness.Board.ClaimConfirm(request.RequestId, "EPC1");
        Assert.Equal(RfidReaderModes.AwaitCheckpoint, harness.Board.ModeOf(harness.ReaderId));

        var status = await harness.Service.SetScanningAsync(opened.SessionId, opened.Secret, true, CancellationToken.None);
        Assert.Equal("scanning", status.State);
        Assert.Equal(RfidReaderModes.AwaitCheckpoint, harness.Board.ModeOf(harness.ReaderId));
        Assert.Equal(RfidReaderCommands.Hold, harness.Board.ClaimNext(harness.ReaderId, null).Command);

        var readId = Guid.NewGuid();
        var timing = await harness.Service.SubmitTimingAsync(
            opened.SessionId,
            opened.Secret,
            new TimingReadRequest(readId, harness.ReaderId, "EPC", "ABC", Now, "GatewayClock"),
            CancellationToken.None);
        Assert.Equal("Accepted", timing.Outcome);
        Assert.Equal(readId, Assert.Single(harness.Ingest.Bodies).ReadId);

        var timeline = await harness.Service.TimelineAsync(opened.SessionId, opened.Secret, null, CancellationToken.None);
        Assert.Equal(CheckpointId, Assert.Single(timeline).CheckpointId);
        await harness.Logs.DidNotReceive().ListAsync(Arg.Any<RaceEventLogFilter>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Matcher_grant_is_what_the_session_uses()
    {
        var memberId = Guid.NewGuid();
        var courseId = "cp1";
        var query = new MatcherCheckpointQuery(UserId, memberId, courseId);
        var harness = await HarnessAsync(query);
        var opened = await harness.Service.OpenAsync(EventId, harness.ReaderId, Now.AddMinutes(10), CancellationToken.None);

        Assert.Equal(CheckpointId, query.MatchedCheckpointId);
        Assert.Equal(Now.AddMinutes(10), opened.ExpiresAtUtc);
    }

    [Fact]
    public async Task Direct_reader_outside_the_station_is_forbidden_and_opens_nothing()
    {
        var harness = await HarnessAsync();
        await harness.PairAsync(EventId, DistanceId, OtherCheckpointId, "other-secret");
        await Assert.ThrowsAsync<StaffRfidForbiddenException>(() => harness.Service.GetReaderAsync(harness.OtherReaderId, CancellationToken.None));
        Assert.Empty(harness.SessionsUnderTest());
    }

    [Fact]
    public async Task Wrong_role_demo_pending_and_revoked_readers_are_excluded()
    {
        var harness = await HarnessAsync();
        await harness.PairAsync(EventId, DistanceId, CheckpointId, "pending-secret", redeem: false);
        var revoked = await harness.PairAsync(EventId, DistanceId, CheckpointId, "revoked-secret");
        (await harness.Readers.FindByReaderIdAsync(revoked))!.Revoke();

        var listed = await harness.Service.ListReadersAsync(EventId, CancellationToken.None);
        Assert.Equal(harness.ReaderId, Assert.Single(listed).ReaderId);
        await Assert.ThrowsAsync<StaffRfidForbiddenException>(() => harness.Service.GetReaderAsync("ypd-202-192.168.1.1", CancellationToken.None));

        harness.User.Roles.Clear();
        harness.User.Roles.Add("Photographer");
        await Assert.ThrowsAsync<StaffRfidForbiddenException>(() => harness.Service.ListAssignmentsAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Duplicate_read_on_another_checkpoint_does_not_ingest()
    {
        var harness = await HarnessAsync();
        var opened = await harness.Service.OpenAsync(EventId, harness.ReaderId, Now.AddHours(1), CancellationToken.None);
        var readId = Guid.NewGuid();
        harness.Scans.GetByIdAsync(readId, Arg.Any<CancellationToken>())
            .Returns(CheckpointScan.Create(Guid.NewGuid(), OtherCheckpointId, ScanMethod.RFID, Now, readId));

        await Assert.ThrowsAsync<StaffRfidForbiddenException>(() => harness.Service.SubmitTimingAsync(
            opened.SessionId,
            opened.Secret,
            new TimingReadRequest(readId, harness.ReaderId, "EPC", "ABC", Now, "GatewayClock"),
            CancellationToken.None));
        Assert.Empty(harness.Ingest.Bodies);
    }

    [Fact]
    public async Task Lost_grant_releases_the_reader()
    {
        var harness = await HarnessAsync();
        var opened = await harness.Service.OpenAsync(EventId, harness.ReaderId, Now.AddHours(1), CancellationToken.None);
        harness.Query.Grants.Clear();

        await Assert.ThrowsAsync<StaffRfidForbiddenException>(() =>
            harness.Service.CloseAsync(opened.SessionId, opened.Secret, CancellationToken.None));
        harness.Query.Grants.Add(harness.Grant);
        var again = await harness.Service.OpenAsync(EventId, harness.ReaderId, Now.AddHours(1), CancellationToken.None);
        Assert.NotEqual(opened.SessionId, again.SessionId);
    }

    [Fact]
    public async Task Close_releases_the_reader_when_the_assignment_query_fails()
    {
        var harness = await HarnessAsync();
        var opened = await harness.Service.OpenAsync(EventId, harness.ReaderId, Now.AddHours(1), CancellationToken.None);
        harness.Query.Exception = new TimeoutException("db");
        await Assert.ThrowsAsync<StaffCheckpointUnavailableException>(() =>
            harness.Service.CloseAsync(opened.SessionId, opened.Secret, CancellationToken.None));
        harness.Query.Exception = null;
        var again = await harness.Service.OpenAsync(EventId, harness.ReaderId, Now.AddHours(1), CancellationToken.None);
        Assert.NotEqual(opened.SessionId, again.SessionId);
    }

    [Fact]
    public async Task A_session_closed_during_the_assignment_query_does_not_arm_the_board()
    {
        var harness = await HarnessAsync();
        var opened = await harness.Service.OpenAsync(EventId, harness.ReaderId, Now.AddHours(1), CancellationToken.None);
        var organizer = Guid.NewGuid();
        var request = harness.Board.Create(EventId, Guid.NewGuid(), harness.ReaderId, organizer);
        harness.Board.ClaimNext(harness.ReaderId, null);
        harness.Board.Observe(request.RequestId, harness.ReaderId, ["EPC1"]);
        harness.Board.ClaimConfirm(request.RequestId, "EPC1");
        Assert.Equal(RfidReaderModes.AwaitCheckpoint, harness.Board.ModeOf(harness.ReaderId));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Query.Gate = gate;
        harness.Query.Started = started;
        var scanning = harness.Service.SetScanningAsync(opened.SessionId, opened.Secret, true, CancellationToken.None);
        await started.Task;
        harness.Sessions.Close(opened.SessionId, UserId, opened.Secret, Now);
        gate.TrySetResult();
        await Assert.ThrowsAsync<StaffSessionUnauthorizedException>(() => scanning);
        Assert.Equal(RfidReaderModes.AwaitCheckpoint, harness.Board.ModeOf(harness.ReaderId));
    }

    [Fact]
    public async Task Infrastructure_failure_is_not_a_permission_denial()
    {
        var harness = await HarnessAsync();
        harness.Query.Exception = new TimeoutException("db");
        var error = await Assert.ThrowsAsync<StaffCheckpointUnavailableException>(() =>
            harness.Service.OpenAsync(EventId, harness.ReaderId, Now.AddHours(1), CancellationToken.None));
        Assert.IsType<TimeoutException>(error.InnerException);
    }

    [Fact]
    public void Missing_checkpoint_query_is_not_registered_as_a_forbidden_result()
    {
        var services = new ServiceCollection();
        services.AddScoped<StaffRfidService>();
        using var provider = services.BuildServiceProvider();
        var error = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<StaffRfidService>());
        Assert.DoesNotContain("staff-forbidden", error.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Staff_routes_use_human_user_and_leave_the_shared_timing_route_anonymous()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = [],
            ContentRootPath = Path.GetTempPath()
        });
        builder.Services.AddAuthorization();
        builder.Services.AddRateLimiter(_ => { });
        builder.Services.AddSingleton(Substitute.For<IMediator>());
        builder.Services.AddSingleton(new RfidGatewayOptions());
        builder.Services.AddSingleton<IRfidReaderRepository>(new MemoryRfidReaders());
        builder.Services.AddSingleton(sp => new RfidGatewayAccess(
            sp.GetRequiredService<RfidGatewayOptions>(),
            sp.GetRequiredService<IRfidReaderRepository>()));
        builder.Services.AddSingleton(new StaffRfidService(
            new StaffUser(Guid.NewGuid(), "Race-staff"),
            new GrantSource([], null),
            new MemoryRfidReaders(),
            new StaffGatewaySessionStore(),
            new RfidReadRequestBoard(),
            Substitute.For<IEventCheckpointQuery>(),
            Substitute.For<IEventOrganizerAccessQuery>(),
            Substitute.For<ICheckpointScanRepository>(),
            Substitute.For<ITimingReadResolver>(),
            new RecordingIngest(EventId, CheckpointId),
            Substitute.For<IRaceEventLogRepository>(),
            new ManualTime { Utc = Now }));
        var app = builder.Build();
        var group = app.MapGroup("/api/v1/race-monitoring");
        group.MapTimingReadEndpoint();
        group.MapRfidEndpoints();

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .ToList();
        var staff = endpoints.Single(endpoint =>
            (endpoint.RoutePattern.RawText ?? "").Contains("rfid/staff/assignments", StringComparison.Ordinal));
        var timing = endpoints.Single(endpoint =>
            (endpoint.RoutePattern.RawText ?? "").Contains("timing-reads", StringComparison.Ordinal)
            && !(endpoint.RoutePattern.RawText ?? "").Contains("/sessions/", StringComparison.Ordinal));
        Assert.Contains(staff.Metadata.GetOrderedMetadata<IAuthorizeData>(), item => item.Policy == AuthPolicies.HumanUser);
        Assert.DoesNotContain(staff.Metadata.GetOrderedMetadata<IAuthorizeData>(), item => item.Policy == AuthPolicies.PublicUser);
        Assert.Contains(timing.Metadata, metadata => metadata is IAllowAnonymous);
    }

    [Fact]
    public async Task Session_lifetime_renewal_contention_and_late_close()
    {
        var store = new StaffGatewaySessionStore();
        var first = store.TryOpen(UserId, Guid.NewGuid(), "reader-a", EventId, DistanceId, CheckpointId, "map", Now, Now.AddMinutes(5));
        Assert.Equal(Now.AddMinutes(5), first.Lease!.ExpiresAtUtc);

        var competing = store.TryOpen(Guid.NewGuid(), Guid.NewGuid(), "reader-a", EventId, DistanceId, CheckpointId, "map", Now, Now.AddHours(1));
        Assert.Equal(StaffSessionFailure.Busy, competing.Failure);
        Assert.DoesNotContain(UserId.ToString(), StaffGatewaySessionStore.BusyMessage, StringComparison.OrdinalIgnoreCase);

        var otherReader = store.TryOpen(Guid.NewGuid(), Guid.NewGuid(), "reader-b", EventId, DistanceId, CheckpointId, "map", Now, Now.AddHours(1));
        Assert.True(otherReader.Succeeded);

        var renewed = store.Renew(first.Lease.SessionId, UserId, first.Secret, Now.AddMinutes(1), Now.AddHours(2));
        Assert.Equal(Now.AddMinutes(16), renewed.Lease!.ExpiresAtUtc);
        Assert.Equal(first.Lease.SessionId, renewed.Lease.SessionId);

        store.Close(first.Lease.SessionId, UserId, first.Secret, Now.AddMinutes(1));
        var replacement = store.TryOpen(UserId, Guid.NewGuid(), "reader-a", EventId, DistanceId, CheckpointId, "map", Now.AddMinutes(1), Now.AddHours(1));
        var late = store.Close(first.Lease.SessionId, UserId, first.Secret, Now.AddMinutes(2));
        Assert.Equal(StaffSessionFailure.NotFound, late.Failure);
        Assert.True(store.Authenticate(replacement.Lease!.SessionId, UserId, replacement.Secret, Now.AddMinutes(2)).Succeeded);

        var restarted = new StaffGatewaySessionStore();
        Assert.Equal(
            StaffSessionFailure.NotFound,
            restarted.Authenticate(replacement.Lease.SessionId, UserId, replacement.Secret, Now.AddMinutes(2)).Failure);
    }

    [Fact]
    public async Task Two_open_attempts_for_one_reader_have_a_single_winner()
    {
        var store = new StaffGatewaySessionStore();
        var gate = new Barrier(2);
        StaffSessionResult[] results = new StaffSessionResult[2];
        var tasks = Enumerable.Range(0, 2).Select(index => Task.Run(() =>
        {
            gate.SignalAndWait();
            results[index] = store.TryOpen(Guid.NewGuid(), Guid.NewGuid(), "reader-a", EventId, DistanceId, CheckpointId, "map", Now, Now.AddHours(1));
        })).ToArray();
        await Task.WhenAll(tasks);
        Assert.Equal(1, results.Count(result => result.Succeeded));
        Assert.Equal(1, results.Count(result => result.Failure == StaffSessionFailure.Busy));
    }

    [Fact]
    public async Task Staff_api_rejects_a_service_key_mixed_with_a_jwt()
    {
        var harness = await HarnessAsync();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = ["--urls", "http://127.0.0.1:0"],
            ContentRootPath = Path.GetTempPath()
        });
        builder.Services.AddAuthentication(TestAuthHandler.Scheme)
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.Scheme, _ => { });
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(AuthPolicies.HumanUser, policy => policy.RequireAuthenticatedUser().RequireAssertion(ctx =>
                !ctx.User.HasClaim("token_use", "wear") && ctx.User.FindFirst("device_id") is null));
        builder.Services.AddRateLimiter(options =>
            options.AddPolicy("authenticated", _ => RateLimitPartition.GetNoLimiter("staff-test")));
        builder.Services.AddSingleton(harness.Service);
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        app.MapGroup("/api/v1/race-monitoring").MapStaffRfidEndpoints();
        Assert.IsType<StaffRfidService>(app.Services.GetRequiredService<StaffRfidService>());
        await app.StartAsync();
        try
        {
            using var client = new HttpClient();
            var request = new HttpRequestMessage(HttpMethod.Get, app.Urls.Single() + "/api/v1/race-monitoring/rfid/staff/assignments");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "staff-jwt");
            request.Headers.TryAddWithoutValidation(RfidGatewayAuthenticator.HeaderName, "reader-key");
            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(0, harness.Query.Calls);
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private static async Task<Harness> HarnessAsync(IActiveRaceStaffCheckpointQuery? query = null)
    {
        var readers = new MemoryRfidReaders();
        var readerId = await PairAsync(readers, EventId, DistanceId, CheckpointId, "secret");
        var grant = new ActiveRaceStaffCheckpoint(Guid.NewGuid(), EventId, DistanceId, CheckpointId, "cp1", $"map:{DistanceId}:cp1");
        var grants = new GrantSource(query is null ? [grant] : null, query);
        var names = Substitute.For<IEventCheckpointQuery>();
        names.GetAsync(CheckpointId, Arg.Any<CancellationToken>())
            .Returns(new EventCheckpointInfo(CheckpointId, EventId, DistanceId, "CP1", "cp1", "Aid", 5));
        var races = Substitute.For<IEventOrganizerAccessQuery>();
        races.GetAsync(EventId, Arg.Any<CancellationToken>())
            .Returns(new EventOrganizerAccessInfo(EventId, Guid.NewGuid(), "Approved", "Race", null));
        var scans = Substitute.For<ICheckpointScanRepository>();
        var timing = Substitute.For<ITimingReadResolver>();
        timing.ResolveAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new TimingAssignment(EventId, CheckpointId, Guid.NewGuid()));
        var logs = Substitute.For<IRaceEventLogRepository>();
        logs.ListForCheckpointAsync(EventId, CheckpointId, null, 50, Arg.Any<CancellationToken>())
            .Returns(new List<RaceEventLog>
            {
                RaceEventLog.RecordCheckpointPassed(EventId, DistanceId, Now, Now, "12", CheckpointId, Guid.NewGuid(), Guid.NewGuid(), null)
            });
        var clock = new ManualTime { Utc = Now };
        var user = new StaffUser(UserId, "Race-staff");
        var board = new RfidReadRequestBoard();
        var sessions = new StaffGatewaySessionStore();
        var ingest = new RecordingIngest(EventId, CheckpointId);
        var service = new StaffRfidService(
            user,
            grants,
            readers,
            sessions,
            board,
            names,
            races,
            scans,
            timing,
            ingest,
            logs,
            clock);
        return new Harness(service, readers, grants, board, ingest, logs, scans, user, readerId, grant, sessions);
    }

    private static async Task<string> PairAsync(
        MemoryRfidReaders readers,
        Guid eventId,
        Guid distanceId,
        Guid checkpointId,
        string secret,
        bool redeem = true)
    {
        var code = "code-" + Guid.NewGuid().ToString("N");
        readers.Add(RfidReader.Issue(
            RfidReaderSecrets.NewReaderId(),
            eventId,
            distanceId,
            checkpointId,
            RfidReaderSecrets.HashToken(code),
            Now,
            Now.AddMinutes(10)));
        await readers.SaveChangesAsync();
        if (!redeem)
        {
            return readers.Rows[^1].ReaderId;
        }

        var redeemed = await readers.RedeemAsync(RfidReaderSecrets.HashToken(code), RfidReaderSecrets.HashToken(secret), Now);
        return redeemed!.ReaderId;
    }

    private sealed class Harness(
        StaffRfidService service,
        MemoryRfidReaders readers,
        GrantSource query,
        RfidReadRequestBoard board,
        RecordingIngest ingest,
        IRaceEventLogRepository logs,
        ICheckpointScanRepository scans,
        StaffUser user,
        string readerId,
        ActiveRaceStaffCheckpoint grant,
        StaffGatewaySessionStore sessions)
    {
        public StaffRfidService Service { get; } = service;
        public MemoryRfidReaders Readers { get; } = readers;
        public GrantSource Query { get; } = query;
        public RfidReadRequestBoard Board { get; } = board;
        public RecordingIngest Ingest { get; } = ingest;
        public IRaceEventLogRepository Logs { get; } = logs;
        public ICheckpointScanRepository Scans { get; } = scans;
        public StaffUser User { get; } = user;
        public StaffGatewaySessionStore Sessions { get; } = sessions;
        public string ReaderId { get; } = readerId;
        public string OtherReaderId { get; private set; } = "";
        public ActiveRaceStaffCheckpoint Grant { get; } = grant;

        public Task<string> PairAsync(Guid eventId, Guid distanceId, Guid checkpointId, string secret, bool redeem = true)
            => StaffRfidServiceTests.PairAsync(Readers, eventId, distanceId, checkpointId, secret, redeem)
                .ContinueWith(task =>
                {
                    OtherReaderId = task.Result;
                    return task.Result;
                });

        public IReadOnlyList<StaffSessionLease> SessionsUnderTest()
        {
            _ = sessions;
            return [];
        }
    }

    private sealed class GrantSource(IReadOnlyList<ActiveRaceStaffCheckpoint>? grants, IActiveRaceStaffCheckpointQuery? inner)
        : IActiveRaceStaffCheckpointQuery
    {
        public List<ActiveRaceStaffCheckpoint> Grants { get; } = grants?.ToList() ?? [];
        public Exception? Exception { get; set; }
        public TaskCompletionSource? Gate { get; set; }
        public TaskCompletionSource? Started { get; set; }

        public int Calls { get; private set; }

        public async Task<IReadOnlyList<ActiveRaceStaffCheckpoint>> ListForUserAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            Calls++;
            Started?.TrySetResult();
            if (Gate is not null)
            {
                await Gate.Task;
            }

            if (Exception is not null)
            {
                throw Exception;
            }

            if (inner is null)
            {
                return Grants;
            }

            return await inner.ListForUserAsync(userId, cancellationToken);
        }
    }

    private sealed class MatcherCheckpointQuery(Guid userId, Guid memberId, string courseId) : IActiveRaceStaffCheckpointQuery
    {
        public Guid MatchedCheckpointId { get; private set; }

        public Task<IReadOnlyList<ActiveRaceStaffCheckpoint>> ListForUserAsync(Guid requestedUserId, CancellationToken cancellationToken = default)
        {
            var course = new RaceCourseSnapshot(EventId, DistanceId, "10K", 10, [], [new(courseId, "CP1", 1, 21, 105, "cp")]);
            var grants = ActiveRaceStaffCheckpointMatcher.Match(
                requestedUserId,
                [new StaffCheckpointCandidate(memberId, EventId, userId, EventStaffRole.RaceStaff, EventStaffStatus.Active, [new StaffStationAssignment($"map:{DistanceId}:{courseId}", null)])],
                new Dictionary<StaffCourseKey, RaceCourseSnapshot> { [new StaffCourseKey(EventId, DistanceId)] = course },
                [new StaffCheckpointRow(CheckpointId, EventId, DistanceId, courseId)]);
            MatchedCheckpointId = grants.Single().CheckpointId;
            return Task.FromResult(grants);
        }
    }

    private sealed class RecordingIngest(Guid eventId, Guid checkpointId) : IStaffTimingIngest
    {
        public List<TimingReadRequest> Bodies { get; } = [];

        public Task<IngestTimingReadResult> IngestAsync(TimingReadRequest body, CancellationToken cancellationToken)
        {
            Bodies.Add(body);
            return Task.FromResult(new IngestTimingReadResult(
                "Accepted", body.ReadId, body.ReadId, Guid.NewGuid(), 1, eventId, checkpointId, Guid.NewGuid()));
        }
    }

    private sealed class StaffUser(Guid userId, params string[] roles) : ICurrentUserAccessor
    {
        public List<string> Roles { get; } = [.. roles];
        public Guid? UserId { get; } = userId;
        public bool IsInRole(string role) => Roles.Contains(role);
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public new const string Scheme = "Test";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.ContainsKey("Authorization"))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, UserId.ToString())], Scheme);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme)));
        }
    }

    private sealed class ManualTime : TimeProvider
    {
        public DateTime Utc { get; set; }
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Utc, DateTimeKind.Utc));
    }
}
