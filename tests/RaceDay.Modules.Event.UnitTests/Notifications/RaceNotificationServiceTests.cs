using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Notifications;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Iam.Contracts.Notifications;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.Event.UnitTests.Notifications;

public class RaceNotificationServiceTests
{
    private static readonly Guid OrganizerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid RunnerId1 = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid RunnerId2 = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static (RaceEvent Race, EventDistance Dist10K, EventDistance Dist21K) BuildRace(
        DateOnly eventDate,
        TimeOnly startTime,
        bool submitAndApprove = true)
    {
        var race = RaceEvent.CreateDraft(
            OrganizerId,
            "RaceDay Notification Cup",
            "TP. Hồ Chí Minh",
            eventDate,
            new GeoPoint(10.77, 106.7),
            OrganizerInfo.Create("BTC RaceDay", "btc@raceday.vn", "0909000111"),
            totalRunnersCap: 1000,
            startTime: startTime);

        var d10 = EventDistance.Create(
            race.Id, "City 10K", 10, 500, 500_000m,
            type: "10K", startAt: new TimeOnly(6, 0), endAt: new TimeOnly(8, 30));
        d10.SetBibConfig("10", 1, 500);

        var d21 = EventDistance.Create(
            race.Id, "Half 21K", 21.1, 500, 900_000m,
            type: "HM", startAt: new TimeOnly(5, 0), endAt: new TimeOnly(9, 0));
        d21.SetBibConfig("21", 1, 500);

        race.ReplaceDistances([d10, d21]);
        race.ReplaceDocuments([
            EventDocument.Create(race.Id, "official-letter", "Công văn xin phép", "official-letter.pdf", "/official-letter.pdf", true),
            EventDocument.Create(race.Id, "security", "Phương án an ninh y tế", "security.pdf", "/security.pdf", true),
            EventDocument.Create(race.Id, "plan", "Kế hoạch", "p.pdf", "/p.pdf", true)
        ]);

        if (submitAndApprove)
        {
            race.SubmitForApproval();
            race.Approve();
            race.OpenRegistration();
        }

        return (race, d10, d21);
    }

    private static EventRegistration ConfirmedRunner(RaceEvent race, EventDistance dist, Guid userId, string bib, string email)
    {
        var reg = EventRegistration.Create(
            race.Id, dist.Id, userId, $"Runner {bib}", email, "0901234567",
            null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        reg.MarkPaidPendingApproval();
        reg.Confirm(bib);
        return reg;
    }

    private static (
        RaceNotificationService Service,
        IEmailSender EmailSender,
        IUserPushNotifier PushNotifier,
        InMemoryDispatchStore Store,
        InMemoryUserNotificationRepository Inbox) CreateSut()
    {
        var emailSender = Substitute.For<IEmailSender>();
        var pushNotifier = Substitute.For<IUserPushNotifier>();
        var userContacts = Substitute.For<IUserContactQuery>();
        pushNotifier.SendToUserAsync(Arg.Any<Guid>(), Arg.Any<PushMessage>(), Arg.Any<CancellationToken>())
            .Returns(new PushDispatchResult(1, 0, []));
        var store = new InMemoryDispatchStore();
        var inbox = new InMemoryUserNotificationRepository();
        var service = new RaceNotificationService(
            emailSender, pushNotifier, userContacts, store, NullLogger<RaceNotificationService>.Instance, inbox);
        return (service, emailSender, pushNotifier, store, inbox);
    }

    [Fact]
    public async Task NotifyEventApproved_Sends_Both_Email_And_Fcm_To_Organizer()
    {
        var (service, emailSender, pushNotifier, _, inbox) = CreateSut();
        var (race, _, _) = BuildRace(new DateOnly(2026, 12, 20), new TimeOnly(5, 30));

        await service.NotifyEventApprovedAsync(race, openedNow: true, CancellationToken.None);

        await emailSender.Received(1).SendAsync(
            Arg.Is<EmailMessage>(m => m.To == "btc@raceday.vn" && m.Subject.Contains(race.Name)),
            Arg.Any<CancellationToken>());
        await pushNotifier.Received(1).SendToUserAsync(
            OrganizerId,
            Arg.Is<PushMessage>(p => p.ClickUrl == $"/organizer/events/{race.Id}"),
            Arg.Any<CancellationToken>());
        Assert.Single(inbox.Items);
        Assert.False(inbox.Items[0].IsRead);
        Assert.Equal("event_approved", inbox.Items[0].Category);
    }

    [Fact]
    public async Task SweepScheduledReminders_Ignores_Draft_And_Suspended_Events()
    {
        var (service, emailSender, pushNotifier, _, _) = CreateSut();
        var raceDate = new DateOnly(2026, 12, 20);
        var (draftRace, d10, _) = BuildRace(raceDate, new TimeOnly(5, 30), submitAndApprove: false);
        var (suspendedRace, d10Susp, _) = BuildRace(raceDate, new TimeOnly(5, 30), submitAndApprove: true);
        suspendedRace.SuspendByManager("Tạm đình chỉ kiểm thử");

        var runner1 = ConfirmedRunner(draftRace, d10, RunnerId1, "10-001", "r1@test.vn");
        var runner2 = ConfirmedRunner(suspendedRace, d10Susp, RunnerId2, "10-002", "r2@test.vn");

        // 10:00 VN on T-1 day (2026-12-19 03:00 UTC)
        var utcNow = RaceLocalTime.ToUtc(new DateOnly(2026, 12, 19), new TimeOnly(10, 0));

        var count = await service.SweepScheduledRemindersAsync(
            [draftRace, suspendedRace],
            (id, _) => Task.FromResult<IReadOnlyList<EventRegistration>>(
                id == draftRace.Id ? [runner1] : [runner2]),
            utcNow,
            CancellationToken.None);

        Assert.Equal(0, count);
        await emailSender.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
        await pushNotifier.DidNotReceiveWithAnyArgs().SendToUserAsync(default, default!, default);
    }

    [Fact]
    public async Task SweepScheduledReminders_TMinus1_Respects_Daytime_Window_And_Is_Idempotent()
    {
        var (service, emailSender, pushNotifier, _, _) = CreateSut();
        var raceDate = new DateOnly(2026, 12, 20);
        var (race, d10, _) = BuildRace(raceDate, new TimeOnly(5, 30), submitAndApprove: true);
        var runner = ConfirmedRunner(race, d10, RunnerId1, "10-001", "runner1@test.vn");

        // 06:00 VN (too early -> must NOT send yet)
        var earlyUtc = RaceLocalTime.ToUtc(new DateOnly(2026, 12, 19), new TimeOnly(6, 0));
        var earlyCount = await service.SweepScheduledRemindersAsync(
            [race], (_, _) => Task.FromResult<IReadOnlyList<EventRegistration>>([runner]), earlyUtc, CancellationToken.None);
        Assert.Equal(0, earlyCount);

        // 09:00 VN on T-1 (within 08:00..22:00 -> Organizer + 1 Confirmed runner = 2 dispatches)
        var morningUtc = RaceLocalTime.ToUtc(new DateOnly(2026, 12, 19), new TimeOnly(9, 0));
        var firstCount = await service.SweepScheduledRemindersAsync(
            [race], (_, _) => Task.FromResult<IReadOnlyList<EventRegistration>>([runner]), morningUtc, CancellationToken.None);
        Assert.Equal(2, firstCount);
        await emailSender.Received(2).SendAsync(Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>());
        await pushNotifier.Received(2).SendToUserAsync(Arg.Any<Guid>(), Arg.Any<PushMessage>(), Arg.Any<CancellationToken>());

        // Sweep again 1 minute later -> 0 duplicate sends!
        var repeatCount = await service.SweepScheduledRemindersAsync(
            [race], (_, _) => Task.FromResult<IReadOnlyList<EventRegistration>>([runner]), morningUtc.AddMinutes(1), CancellationToken.None);
        Assert.Equal(0, repeatCount);
        await emailSender.Received(2).SendAsync(Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SweepScheduledReminders_TMinus60Min_Uses_Distance_StartTime_And_Fcm_Only()
    {
        var (service, emailSender, pushNotifier, _, _) = CreateSut();
        var raceDate = new DateOnly(2026, 12, 20);
        // Dist 21K starts at 05:00, Dist 10K starts at 06:00
        var (race, d10, d21) = BuildRace(raceDate, new TimeOnly(5, 0), submitAndApprove: true);
        // Set explicit kit pickup in previous day so kit reminder doesn't mix with T-60m count
        race.SetKitPickup(
            new DateTime(2026, 12, 19, 8, 0, 0),
            new DateTime(2026, 12, 19, 20, 0, 0),
            "Nhà văn hóa Thanh Niên");

        var runner21 = ConfirmedRunner(race, d21, RunnerId1, "21-001", "r21@test.vn");
        var runner10 = ConfirmedRunner(race, d10, RunnerId2, "10-001", "r10@test.vn");

        // At 04:15 VN (45 min before 21K start 05:00, 105 min before 10K start 06:00):
        // ONLY 21K runner should get T-60m FCM push (0 emails!)
        var at0415 = RaceLocalTime.ToUtc(raceDate, new TimeOnly(4, 15));
        var count = await service.SweepScheduledRemindersAsync(
            [race], (_, _) => Task.FromResult<IReadOnlyList<EventRegistration>>([runner21, runner10]), at0415, CancellationToken.None);

        Assert.Equal(1, count);
        await emailSender.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
        await pushNotifier.Received(1).SendToUserAsync(
            RunnerId1,
            Arg.Is<PushMessage>(p => p.Data != null && p.Data["type"] == "race_start_60m"),
            Arg.Any<CancellationToken>());
        await pushNotifier.DidNotReceive().SendToUserAsync(RunnerId2, Arg.Any<PushMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SweepScheduledReminders_DistanceOnTheNextDay_FollowsItsOwnDayAndCheckInWindow()
    {
        var (service, emailSender, pushNotifier, _, _) = CreateSut();
        var raceDate = new DateOnly(2026, 12, 20);
        var (race, d10, d21) = BuildRace(raceDate, new TimeOnly(5, 0));
        d10.KeepStartDate(raceDate.AddDays(1));
        var runner21 = ConfirmedRunner(race, d21, RunnerId1, "21-001", "r21@test.vn");
        var runner10 = ConfirmedRunner(race, d10, RunnerId2, "10-001", "r10@test.vn");
        Task<int> SweepAsync(DateOnly day, int hour) => service.SweepScheduledRemindersAsync(
            [race], (_, _) => Task.FromResult<IReadOnlyList<EventRegistration>>([runner21, runner10]),
            RaceLocalTime.ToUtc(day, new TimeOnly(hour, 30)), CancellationToken.None);

        // Ngày trước ngày giải: BTC và VĐV 21K.
        Assert.Equal(2, await SweepAsync(raceDate.AddDays(-1), 9));
        await emailSender.DidNotReceive().SendAsync(Arg.Is<EmailMessage>(m => m.To == "r10@test.vn"), Arg.Any<CancellationToken>());

        // 01:30 ngày giải: chỉ khung nhận kit của 21K (02:00 đến 05:00) sắp mở.
        Assert.Equal(1, await SweepAsync(raceDate, 1));
        await pushNotifier.DidNotReceive().SendToUserAsync(RunnerId2, Arg.Any<PushMessage>(), Arg.Any<CancellationToken>());

        // Ngày trước ngày của 10K: chỉ VĐV 10K, email ghi ngày của cự ly.
        Assert.Equal(1, await SweepAsync(raceDate, 9));
        await emailSender.Received(1).SendAsync(
            Arg.Is<EmailMessage>(m => m.To == "r10@test.vn" && m.PlainTextBody.Contains("21/12/2026")), Arg.Any<CancellationToken>());
        Assert.Equal(1, await SweepAsync(raceDate.AddDays(1), 1));
    }

    [Fact]
    public async Task NotifyResultsPublished_Sends_Email_And_Fcm_Once_Per_Runner()
    {
        var (service, emailSender, pushNotifier, _, _) = CreateSut();
        var raceDate = new DateOnly(2026, 12, 20);
        var (race, d10, _) = BuildRace(raceDate, new TimeOnly(6, 0), submitAndApprove: true);
        var finished = ConfirmedRunner(race, d10, RunnerId1, "10-001", "finisher@test.vn");
        finished.Start(DateTime.UtcNow.AddHours(-2));
        finished.Finish(DateTime.UtcNow.AddHours(-1), 3600);

        var now = DateTime.UtcNow;
        d10.PublishResults(now);

        await service.NotifyResultsPublishedAsync(race, d10, [finished], now, CancellationToken.None);
        await service.NotifyResultsPublishedAsync(race, d10, [finished], now.AddSeconds(30), CancellationToken.None);

        await emailSender.Received(1).SendAsync(
            Arg.Is<EmailMessage>(m => m.To == "finisher@test.vn"),
            Arg.Any<CancellationToken>());
        await pushNotifier.Received(1).SendToUserAsync(
            RunnerId1,
            Arg.Is<PushMessage>(p => p.ClickUrl == "/results"),
            Arg.Any<CancellationToken>());
    }

    private sealed class InMemoryDispatchStore : INotificationDispatchStore
    {
        private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

        public Task<bool> HasBeenSentAsync(string dispatchKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(_keys.Contains(dispatchKey));

        public Task<HashSet<string>> ListSentKeysAsync(
            IReadOnlyCollection<string> dispatchKeys,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(dispatchKeys.Where(_keys.Contains).ToHashSet(StringComparer.Ordinal));

        public Task RecordSentAsync(
            string dispatchKey,
            Guid? eventId,
            Guid userId,
            string notificationType,
            string channel,
            DateTime utcNow,
            CancellationToken cancellationToken = default)
        {
            _keys.Add(dispatchKey);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryUserNotificationRepository : IUserNotificationRepository
    {
        public List<UserNotification> Items { get; } = [];

        public Task AddAsync(UserNotification item, CancellationToken cancellationToken = default)
        {
            Items.Add(item);
            return Task.CompletedTask;
        }

        public Task<(IReadOnlyList<UserNotification> Items, int TotalCount, int UnreadCount)> ListByUserAsync(
            Guid userId, int page, int pageSize, bool onlyUnread, CancellationToken cancellationToken = default)
        {
            var baseItems = Items.Where(x => x.UserId == userId);
            var unread = baseItems.Count(x => !x.IsRead);
            var filtered = (onlyUnread ? baseItems.Where(x => !x.IsRead) : baseItems)
                .OrderByDescending(x => x.CreatedAtUtc)
                .ToList();
            var paged = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
            return Task.FromResult<(IReadOnlyList<UserNotification>, int, int)>((paged, filtered.Count, unread));
        }

        public Task<bool> MarkReadAsync(Guid userId, Guid notificationId, DateTime readAtUtc, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<int> MarkAllReadAsync(Guid userId, DateTime readAtUtc, CancellationToken cancellationToken = default) =>
            Task.FromResult(0);
    }
}
