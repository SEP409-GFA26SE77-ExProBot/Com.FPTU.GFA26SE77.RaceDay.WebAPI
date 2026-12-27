using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Map.Contracts.Courses;
using RaceDay.Modules.Positioning.Application;
using RaceDay.Modules.Positioning.Contracts;
using RaceDay.Modules.Positioning.Domain;
using RaceDay.Modules.Positioning.Infrastructure;
using RaceDay.Modules.RaceMonitoring.Contracts.StaffIncidents;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Positioning.UnitTests;

public sealed class PhotographerCheckoutGpsTests
{
    private static readonly Guid EventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherEventId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid PhotographerId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid OtherPhotographerId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid BroomId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid OrganizerId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid DistanceId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-14T08:00:00Z");

    [Fact]
    public async Task Case01_Gps_without_check_in_is_rejected()
    {
        var env = await Env.CreateAsync();
        var receipt = await env.ReportAsync(PhotographerId, inside: true);
        Assert.Equal(PositionReceipt.NotCheckedIn, receipt);
        Assert.Null(await env.Tracker.GetLatestAsync(EventId, PhotographerId, CancellationToken.None));
    }

    [Fact]
    public async Task Case02_03_Checked_in_photographer_inside_checkpoint_is_live()
    {
        var env = await Env.CreateAsync();
        await env.CheckInAsync(PhotographerId);
        Assert.Equal("inside", (await env.ReportAsync(PhotographerId, inside: true))?.ZoneStatus);
        var live = await env.PositionAsync(PhotographerId);
        Assert.Equal("live", live.GpsStatus);
        Assert.Equal("inside", live.ZoneStatus);
        Assert.NotNull(live.Latitude);
        Assert.NotNull(live.CapturedAtUtc);
    }

    [Fact]
    public async Task Case04_Checked_in_photographer_outside_checkpoint_is_live()
    {
        var env = await Env.CreateAsync();
        await env.CheckInAsync(PhotographerId);
        Assert.Equal("outside", (await env.ReportAsync(PhotographerId, inside: false))?.ZoneStatus);
        var live = await env.PositionAsync(PhotographerId);
        Assert.Equal("live", live.GpsStatus);
        Assert.Equal("outside", live.ZoneStatus);
    }

    [Fact]
    public async Task Case05_Stale_gps_while_still_checked_in()
    {
        var env = await Env.CreateAsync(now: Now.AddSeconds(21));
        await env.CheckIns.SetAsync(EventId, PhotographerId, Now, CancellationToken.None);
        await env.Tracker.RecordAsync(EventId, PhotographerId,
            new PositionSample(new GeoPoint(0, 0), 5, Now), false, CancellationToken.None);
        var stale = await env.PositionAsync(PhotographerId);
        Assert.Equal("stale", stale.GpsStatus);
        Assert.Equal("unavailable", stale.ZoneStatus);
        Assert.Equal(0, stale.Latitude);
    }

    [Fact]
    public async Task Case06_09_10_Checkout_while_gps_live_hides_coordinates_and_publishes_sse()
    {
        var env = await Env.CreateAsync();
        await env.CheckInAsync(PhotographerId);
        await env.ReportAsync(PhotographerId, inside: true);
        await using var live = env.Stream.ListenAsync(EventId, OrganizerId, includePositions: true, CancellationToken.None)
            .GetAsyncEnumerator();
        Assert.True(await live.MoveNextAsync());

        await env.CheckOutAsync(PhotographerId);

        Assert.True(await live.MoveNextAsync());
        var pushed = live.Current?.Position;
        Assert.NotNull(pushed);
        Assert.Equal(PhotographerId, pushed.UserId);
        Assert.Null(pushed.Latitude);
        Assert.Null(pushed.Longitude);
        Assert.Null(pushed.CapturedAtUtc);
        Assert.Equal("unavailable", pushed.ZoneStatus);
        Assert.Equal("missing", pushed.GpsStatus);

        var listed = await env.PositionAsync(PhotographerId);
        Assert.Equal(PhotographerId, listed.UserId);
        Assert.Null(listed.Latitude);
        Assert.Null(listed.Longitude);
        Assert.Null(listed.CapturedAtUtc);
        Assert.Equal("unavailable", listed.ZoneStatus);
        Assert.Equal("missing", listed.GpsStatus);
        Assert.Null(await env.Tracker.GetLatestAsync(EventId, PhotographerId, CancellationToken.None));
        Assert.Null(await env.CheckIns.GetAsync(EventId, PhotographerId, CancellationToken.None));
    }

    [Fact]
    public async Task Case07_Checkout_while_gps_stale_clears_last_sample()
    {
        var env = await Env.CreateAsync(now: Now.AddSeconds(21));
        await env.CheckIns.SetAsync(EventId, PhotographerId, Now, CancellationToken.None);
        await env.Tracker.RecordAsync(EventId, PhotographerId,
            new PositionSample(new GeoPoint(0, 0), 5, Now), false, CancellationToken.None);
        await env.CheckOutAsync(PhotographerId);
        var listed = await env.PositionAsync(PhotographerId);
        Assert.Null(listed.Latitude);
        Assert.Equal("missing", listed.GpsStatus);
        Assert.Equal("unavailable", listed.ZoneStatus);
    }

    [Fact]
    public async Task Case08_Checkout_without_gps_keeps_assignment_and_missing_status()
    {
        var env = await Env.CreateAsync();
        await env.CheckInAsync(PhotographerId);
        await env.CheckOutAsync(PhotographerId);
        var listed = await env.PositionAsync(PhotographerId);
        Assert.Equal("Lan", listed.Name);
        Assert.Contains("photographer", listed.Roles);
        Assert.Null(listed.Latitude);
        Assert.Equal("missing", listed.GpsStatus);
    }

    [Fact]
    public async Task Case11_Sse_reconnect_snapshot_after_checkout_has_no_live_gps()
    {
        var env = await Env.CreateAsync();
        await env.CheckInAsync(PhotographerId);
        await env.ReportAsync(PhotographerId, inside: true);
        await env.CheckOutAsync(PhotographerId);

        var snapshot = await env.ListAsync();
        var row = snapshot.Items.Single(item => item.UserId == PhotographerId);
        Assert.Null(row.Latitude);
        Assert.Equal("missing", row.GpsStatus);
        Assert.Equal("unavailable", row.ZoneStatus);
    }

    [Fact]
    public async Task Case12_Gps_after_checkout_is_rejected()
    {
        var env = await Env.CreateAsync();
        await env.CheckInAsync(PhotographerId);
        await env.ReportAsync(PhotographerId, inside: true);
        await env.CheckOutAsync(PhotographerId);
        Assert.Equal(PositionReceipt.NotCheckedIn, await env.ReportAsync(PhotographerId, inside: true));
    }

    [Fact]
    public async Task Case13_14_Recheck_in_does_not_reuse_previous_session_gps()
    {
        var env = await Env.CreateAsync();
        await env.CheckInAsync(PhotographerId);
        await env.ReportAsync(PhotographerId, inside: true);
        await env.CheckOutAsync(PhotographerId);
        await env.CheckInAsync(PhotographerId);

        var afterRecheck = await env.PositionAsync(PhotographerId);
        Assert.Null(afterRecheck.Latitude);
        Assert.Equal("missing", afterRecheck.GpsStatus);

        Assert.Equal("inside", (await env.ReportAsync(PhotographerId, inside: true))?.ZoneStatus);
        var live = await env.PositionAsync(PhotographerId);
        Assert.Equal("live", live.GpsStatus);
        Assert.NotNull(live.Latitude);
    }

    [Fact]
    public async Task Case15_Checkout_does_not_affect_another_photographer()
    {
        var env = await Env.CreateAsync();
        await env.CheckInAsync(PhotographerId);
        await env.CheckInAsync(OtherPhotographerId);
        await env.ReportAsync(PhotographerId, inside: true);
        await env.ReportAsync(OtherPhotographerId, inside: true);
        await env.CheckOutAsync(PhotographerId);

        var other = await env.PositionAsync(OtherPhotographerId);
        Assert.Equal("live", other.GpsStatus);
        Assert.NotNull(other.Latitude);
        Assert.Equal("missing", (await env.PositionAsync(PhotographerId)).GpsStatus);
    }

    [Fact]
    public async Task Case16_Checkout_does_not_affect_another_event()
    {
        var env = await Env.CreateAsync();
        await env.CheckInAsync(PhotographerId);
        await env.CheckIns.SetAsync(OtherEventId, PhotographerId, Now, CancellationToken.None);
        await env.Tracker.RecordAsync(OtherEventId, PhotographerId,
            new PositionSample(new GeoPoint(0, 0), 5, Now), false, CancellationToken.None);
        await env.ReportAsync(PhotographerId, inside: true);
        await env.CheckOutAsync(PhotographerId);

        Assert.NotNull(await env.Tracker.GetLatestAsync(OtherEventId, PhotographerId, CancellationToken.None));
        Assert.NotNull(await env.CheckIns.GetAsync(OtherEventId, PhotographerId, CancellationToken.None));
        Assert.Null(await env.Tracker.GetLatestAsync(EventId, PhotographerId, CancellationToken.None));
    }

    [Fact]
    public async Task Case17_RaceStaff_broom_checkout_hides_gps_the_same_way()
    {
        var env = await Env.CreateAsync();
        await env.CheckInAsync(BroomId);
        Assert.Equal(PositionReceipt.NotZoneChecked, (await env.ReportAsync(BroomId, inside: true))?.ZoneStatus);
        Assert.Equal("live", (await env.PositionAsync(BroomId)).GpsStatus);
        await env.CheckOutAsync(BroomId);
        var listed = await env.PositionAsync(BroomId);
        Assert.Null(listed.Latitude);
        Assert.Equal("missing", listed.GpsStatus);
        Assert.Equal("unavailable", listed.ZoneStatus);
    }

    [Fact]
    public async Task Case18_Organizer_gps_does_not_require_check_in()
    {
        var env = await Env.CreateAsync();
        var receipt = await env.ReportAsync(OrganizerId, inside: true);
        Assert.NotNull(receipt);
        Assert.NotEqual(PositionReceipt.NotCheckedIn.ZoneStatus, receipt.ZoneStatus);
        Assert.NotNull(await env.Tracker.GetLatestAsync(EventId, OrganizerId, CancellationToken.None));
    }

    [Fact]
    public async Task Case19_Gps_in_flight_during_checkout_does_not_stay_live()
    {
        var env = await Env.CreateAsync();
        await env.CheckInAsync(PhotographerId);
        var report = env.ReportAsync(PhotographerId, inside: true);
        var checkout = env.CheckOutAsync(PhotographerId);
        await Task.WhenAll(report, checkout);

        var listed = await env.PositionAsync(PhotographerId);
        Assert.Null(listed.Latitude);
        Assert.Equal("missing", listed.GpsStatus);
        Assert.Null(await env.CheckIns.GetAsync(EventId, PhotographerId, CancellationToken.None));
        Assert.Null(await env.Tracker.GetLatestAsync(EventId, PhotographerId, CancellationToken.None));
    }

    [Fact]
    public async Task List_hides_leftover_sample_when_check_in_row_is_already_gone()
    {
        var env = await Env.CreateAsync();
        await env.Tracker.RecordAsync(EventId, PhotographerId,
            new PositionSample(new GeoPoint(0, 0), 5, Now), false, CancellationToken.None);
        var listed = await env.PositionAsync(PhotographerId);
        Assert.Null(listed.Latitude);
        Assert.Equal("missing", listed.GpsStatus);
        Assert.Equal("unavailable", listed.ZoneStatus);
    }

    private sealed class Env
    {
        public MemoryCache Cache { get; } = new();
        public CachedStaffCheckInStore CheckIns { get; }
        public CachedPositionTracker Tracker { get; }
        public PositionEventStream Stream { get; } = new();
        public PositioningAccess Access { get; }
        public IEventPositioningAccessQuery Staff { get; }
        private readonly ReportPositionCommandHandler _report;
        private readonly StaffCheckInCommandHandler _checkIn;
        private readonly StaffCheckOutCommandHandler _checkOut;
        private readonly ListLiveStaffPositionsQueryHandler _list;
        private readonly StaffCheckInCodes _codes = new(new byte[32]);
        private readonly AdjustableClock _clock;

        private Env(DateTimeOffset now)
        {
            _clock = new AdjustableClock(now);
            CheckIns = new CachedStaffCheckInStore(Cache);
            Tracker = new CachedPositionTracker(Cache);
            Staff = Substitute.For<IEventPositioningAccessQuery>();
            Staff.ListActiveAsync(EventId, Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(call =>
            {
                var userId = call.ArgAt<Guid?>(1);
                return Assignments().Where(row => userId is null || row.UserId == userId).ToArray();
            });
            Staff.ListActiveAsync(OtherEventId, Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
                .Returns(Array.Empty<PositioningStaffAssignment>());

            var organizers = Substitute.For<IEventOrganizerAccessQuery>();
            organizers.GetAsync(EventId, Arg.Any<CancellationToken>()).Returns(
                new EventOrganizerAccessInfo(EventId, OrganizerId, "Approved", "Race", Now.AddMinutes(60)));
            organizers.GetAsync(OtherEventId, Arg.Any<CancellationToken>()).Returns(
                new EventOrganizerAccessInfo(OtherEventId, OrganizerId, "Approved", "Other", Now.AddMinutes(60)));
            Access = new PositioningAccess(organizers, Staff);

            var courses = Substitute.For<IEventCoursesReadQuery>();
            courses.ListAsync(EventId, Arg.Any<CancellationToken>()).Returns(
            [
                new RaceCourseSnapshot(EventId, DistanceId, "Course", 5,
                    [new RaceCoursePoint(0, 0), new RaceCoursePoint(0, 0.01)],
                    [new RaceCourseCheckpoint("checkpoint", "Checkpoint", 1, 0, 0, "cp")])
            ]);

            var incidents = Substitute.For<IStaffIncidentSink>();
            var brooms = Substitute.For<IBroomWagonArrivalSink>();
            _report = new ReportPositionCommandHandler(
                Access, courses, Tracker, Stream, CheckIns, incidents, brooms,
                NullLogger<ReportPositionCommandHandler>.Instance, _clock);
            _checkIn = new StaffCheckInCommandHandler(Access, _codes, CheckIns, _clock);
            _checkOut = new StaffCheckOutCommandHandler(CheckIns, Tracker, Stream, Staff);
            _list = new ListLiveStaffPositionsQueryHandler(Access, Staff, Tracker, courses, CheckIns, _clock);
        }

        public static Task<Env> CreateAsync(DateTimeOffset? now = null) => Task.FromResult(new Env(now ?? Now));

        public Task CheckInAsync(Guid userId)
            => _checkIn.Handle(new StaffCheckInCommand(EventId, userId, _codes.Issue(EventId, _clock.GetUtcNow()).Payload),
                CancellationToken.None);

        public Task CheckOutAsync(Guid userId)
            => _checkOut.Handle(new StaffCheckOutCommand(EventId, userId), CancellationToken.None);

        public Task<PositionReceipt?> ReportAsync(Guid userId, bool inside)
            => _report.Handle(new ReportPositionCommand(EventId, userId,
                new ReportPositionBody(inside ? 0 : 0.01, 0, 5, _clock.GetUtcNow())), CancellationToken.None);

        public async Task<LiveStaffPositionPage> ListAsync()
        {
            var page = await _list.Handle(new ListLiveStaffPositionsQuery(EventId, OrganizerId, null), CancellationToken.None);
            Assert.NotNull(page);
            return page;
        }

        public async Task<LiveStaffPosition> PositionAsync(Guid userId)
            => (await ListAsync()).Items.Single(item => item.UserId == userId);

        private static PositioningStaffAssignment[] Assignments() =>
        [
            new(Guid.NewGuid(), PhotographerId, "Lan", "photographer", [new($"map:{DistanceId}:checkpoint", "CP")]),
            new(Guid.NewGuid(), OtherPhotographerId, "Mai", "photographer", [new($"map:{DistanceId}:checkpoint", "CP")]),
            new(Guid.NewGuid(), BroomId, "Xe", "race-staff", [new("duty:broom", "Xe chốt đoàn")])
        ];
    }

    private sealed class AdjustableClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class MemoryCache : ICacheService
    {
        private readonly object _gate = new();
        private readonly Dictionary<string, object?> _values = new();

        public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
        {
            lock (_gate)
            {
                return Task.FromResult(_values.TryGetValue(key, out var value) ? (T?)value : default);
            }
        }

        public Task SetAsync<T>(string key, T value, TimeSpan? expiry = null, CancellationToken cancellationToken = default)
        {
            lock (_gate)
            {
                _values[key] = value;
            }

            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            lock (_gate)
            {
                _values.Remove(key);
            }

            return Task.CompletedTask;
        }
    }
}
