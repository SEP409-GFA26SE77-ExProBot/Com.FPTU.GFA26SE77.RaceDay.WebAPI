using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Events;
using RaceDay.Modules.Event.Application.KitPickup;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Notifications;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Iam.Contracts.Notifications;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.Event.Application.Notifications;

public sealed class RaceNotificationService(
    IEmailSender emailSender,
    IUserPushNotifier pushNotifier,
    IUserContactQuery userContacts,
    INotificationDispatchStore dispatchStore,
    ILogger<RaceNotificationService> logger,
    IUserNotificationRepository? inbox = null)
{
    public async Task NotifyEventApprovedAsync(RaceEvent race, bool openedNow, CancellationToken ct)
    {
        var email = await ResolveOrganizerEmailAsync(race, ct);
        if (!string.IsNullOrWhiteSpace(email))
        {
            await TrySendEmailAsync(
                EventNotificationTemplates.EventApprovedEmail(race, email, openedNow),
                "event_approved",
                race.Id,
                ct);
        }

        await TrySendPushAsync(
            race.OrganizerUserId,
            EventNotificationTemplates.EventApprovedPush(race, openedNow),
            ct);
    }

    public async Task NotifyEventRejectedAsync(RaceEvent race, string reason, CancellationToken ct)
    {
        var email = await ResolveOrganizerEmailAsync(race, ct);
        if (!string.IsNullOrWhiteSpace(email))
        {
            await TrySendEmailAsync(
                EventNotificationTemplates.EventRejectedEmail(race, email, reason),
                "event_rejected",
                race.Id,
                ct);
        }

        await TrySendPushAsync(
            race.OrganizerUserId,
            EventNotificationTemplates.EventRejectedPush(race, reason),
            ct);
    }

    public async Task NotifyRegistrationWindowOpenedAsync(RaceEvent race, DateTime utcNow, CancellationToken ct)
    {
        var stamp = (race.RegistrationOpensAtUtc ?? utcNow).ToString("yyyyMMddHHmm");
        var key = $"reg-auto-open:{race.Id}:{stamp}:{race.OrganizerUserId}";
        if (await dispatchStore.HasBeenSentAsync(key, ct))
        {
            return;
        }

        var email = await ResolveOrganizerEmailAsync(race, ct);
        if (!string.IsNullOrWhiteSpace(email))
        {
            await TrySendEmailAsync(
                EventNotificationTemplates.RegistrationWindowOpenedEmail(race, email),
                "registration_opened",
                race.Id,
                ct);
        }

        await TrySendPushAsync(
            race.OrganizerUserId,
            EventNotificationTemplates.RegistrationWindowOpenedPush(race),
            ct);

        await dispatchStore.RecordSentAsync(
            key, race.Id, race.OrganizerUserId, "registration_opened", "email+fcm", utcNow, ct);
    }

    public async Task NotifyRegistrationWindowClosedAsync(RaceEvent race, DateTime utcNow, CancellationToken ct)
    {
        var stamp = (race.RegistrationClosesAtUtc ?? utcNow).ToString("yyyyMMddHHmm");
        var key = $"reg-auto-close:{race.Id}:{stamp}:{race.OrganizerUserId}";
        if (await dispatchStore.HasBeenSentAsync(key, ct))
        {
            return;
        }

        var email = await ResolveOrganizerEmailAsync(race, ct);
        if (!string.IsNullOrWhiteSpace(email))
        {
            await TrySendEmailAsync(
                EventNotificationTemplates.RegistrationWindowClosedEmail(race, email),
                "registration_closed",
                race.Id,
                ct);
        }

        await TrySendPushAsync(
            race.OrganizerUserId,
            EventNotificationTemplates.RegistrationWindowClosedPush(race),
            ct);

        await dispatchStore.RecordSentAsync(
            key, race.Id, race.OrganizerUserId, "registration_closed", "email+fcm", utcNow, ct);
    }

    public async Task NotifyRaceStartedAsync(
        RaceEvent race,
        EventDistance distance,
        IReadOnlyList<EventRegistration> startedRunners,
        DateTime gunUtc,
        TimeOnly startTime,
        DateTime utcNow,
        CancellationToken ct)
    {
        if (startedRunners.Count == 0)
        {
            return;
        }

        var stamp = gunUtc.ToString("yyyyMMddHHmm");
        var candidateKeys = startedRunners
            .Where(r => !r.IsProxy) // chỉ push → người đăng ký hộ không có thiết bị nhận
            .Select(r => (Reg: r, Key: $"race-started:{distance.Id}:{stamp}:{Recipient(r)}"))
            .ToList();

        var alreadySent = await dispatchStore.ListSentKeysAsync(
            candidateKeys.Select(x => x.Key).ToList(), ct);

        foreach (var (reg, key) in candidateKeys)
        {
            if (!alreadySent.Add(key))
            {
                continue;
            }

            await TrySendPushAsync(
                reg.UserId,
                EventNotificationTemplates.RaceStartedPush(race, reg, distance, startTime),
                ct);
            await dispatchStore.RecordSentAsync(
                key, race.Id, reg.UserId, "race_started", "fcm", utcNow, ct);
        }
    }

    public async Task NotifyResultsPublishedAsync(
        RaceEvent race,
        EventDistance distance,
        IReadOnlyList<EventRegistration> eventRegistrations,
        DateTime utcNow,
        CancellationToken ct)
    {
        var targets = eventRegistrations
            .Where(r => r.DistanceId == distance.Id
                        && r.Status is RegistrationStatus.Confirmed or RegistrationStatus.Finished)
            .ToList();
        if (targets.Count == 0)
        {
            return;
        }

        var stamp = (distance.ResultsPublishedAtUtc ?? utcNow).ToString("yyyyMMddHHmm");
        var candidateKeys = targets
            .Select(r => (Reg: r, Key: $"results-pub:{distance.Id}:{stamp}:{Recipient(r)}"))
            .ToList();

        var alreadySent = await dispatchStore.ListSentKeysAsync(
            candidateKeys.Select(x => x.Key).ToList(), ct);

        foreach (var (reg, key) in candidateKeys)
        {
            if (!alreadySent.Add(key))
            {
                continue;
            }

            if (IsDeliverableEmail(reg.Email))
            {
                await TrySendEmailAsync(
                    EventNotificationTemplates.ResultsPublishedEmail(race, reg, distance),
                    "results_published",
                    race.Id,
                    ct);
            }

            if (!reg.IsProxy)
            {
                await TrySendPushAsync(
                    reg.UserId,
                    EventNotificationTemplates.ResultsPublishedPush(race, reg, distance),
                    ct);
            }

            await dispatchStore.RecordSentAsync(
                key, race.Id, reg.UserId, "results_published", "email+fcm", utcNow, ct);
        }
    }

    /// <summary>
    /// Quét toàn bộ giải đang hợp lệ (Approved / RegistrationOpen / Closed) để gửi:
    /// 1) Mở nhận Race Kit (Gmail + FCM) trong [OpensAtUtc - 2h .. ClosesAtUtc]
    /// 2) Nhắc T-1 ngày (Gmail + FCM) trong khung 08:00–22:00 giờ VN
    /// 3) Nhắc T-60 phút trước gun time từng cự ly (chỉ FCM) trong [Start - 60m .. Start - 5m]
    /// </summary>
    public async Task<int> SweepScheduledRemindersAsync(
        IReadOnlyList<RaceEvent> activeRaces,
        Func<Guid, CancellationToken, Task<IReadOnlyList<EventRegistration>>> loadConfirmedRegistrations,
        DateTime utcNow,
        CancellationToken ct)
    {
        var totalSent = 0;
        var todayVn = RaceLocalTime.Today(utcNow);
        var tomorrowVn = todayVn.AddDays(1);
        var nowVn = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), RaceLocalTime.Zone);

        foreach (var race in activeRaces)
        {
            if (race.Status is not (RaceEventStatus.Approved or RaceEventStatus.RegistrationOpen or RaceEventStatus.Closed
                or RaceEventStatus.InProgress))
            {
                continue;
            }

            var confirmed = await loadConfirmedRegistrations(race.Id, ct);
            if (confirmed.Count == 0 && race.EventDate != tomorrowVn)
            {
                continue;
            }

            // 1. Nhắc T-1 ngày (08:00 - 22:00 VN): VĐV theo ngày của cự ly, BTC theo ngày giải
            if (nowVn.Hour is >= 8 and < 22)
            {
                totalSent += await SendDayBeforeRemindersAsync(race, confirmed, tomorrowVn, utcNow, ct);
            }

            if (confirmed.Count == 0)
            {
                continue;
            }

            foreach (var distance in race.Distances)
            {
                var distanceRunners = confirmed.Where(r => r.DistanceId == distance.Id).ToList();
                if (distanceRunners.Count == 0)
                {
                    continue;
                }

                // 2. Nhắc nhận Race Kit (OpensAt - 2h .. ClosesAt)
                var kit = KitPickupPolicy.Resolve(race, distance);
                if (kit.OpensAtUtc is { } opens && kit.ClosesAtUtc is { } closes
                    && utcNow >= opens.AddHours(-2) && utcNow <= closes)
                {
                    totalSent += await SendKitPickupRemindersAsync(race, distance, distanceRunners, kit, opens, utcNow, ct);
                }

                // 3. Nhắc T-60 phút trước xuất phát (chỉ FCM)
                if ((distance.StartAt ?? race.StartTime) is not { } start
                    || DistanceSchedule.StartUtc(race, distance) is not { } gunUtc
                    || utcNow < gunUtc.AddMinutes(-60) || utcNow >= gunUtc.AddMinutes(-5))
                {
                    continue;
                }

                totalSent += await SendPreStartRemindersAsync(race, distance, distanceRunners, gunUtc, start, utcNow, ct);
            }
        }

        return totalSent;
    }

    private async Task<int> SendKitPickupRemindersAsync(
        RaceEvent race,
        EventDistance distance,
        IReadOnlyList<EventRegistration> runners,
        KitPickupWindow kit,
        DateTime opensUtc,
        DateTime utcNow,
        CancellationToken ct)
    {
        var stamp = opensUtc.ToString("yyyyMMddHHmm");
        var items = runners
            .Select(r => (Reg: r, Key: $"kit-pickup:{race.Id}:{stamp}:{Recipient(r)}"))
            .ToList();

        var sentKeys = await dispatchStore.ListSentKeysAsync(items.Select(x => x.Key).ToList(), ct);
        var count = 0;

        foreach (var (reg, key) in items)
        {
            if (!sentKeys.Add(key))
            {
                continue;
            }

            if (IsDeliverableEmail(reg.Email))
            {
                await TrySendEmailAsync(
                    EventNotificationTemplates.KitPickupReminderEmail(race, reg, distance, kit),
                    "kit_pickup",
                    race.Id,
                    ct);
            }

            if (!reg.IsProxy)
            {
                await TrySendPushAsync(
                    reg.UserId,
                    EventNotificationTemplates.KitPickupReminderPush(race, reg, kit),
                    ct);
            }

            await dispatchStore.RecordSentAsync(
                key, race.Id, reg.UserId, "kit_pickup", "email+fcm", utcNow, ct);
            count++;
        }

        return count;
    }

    private async Task<int> SendDayBeforeRemindersAsync(
        RaceEvent race,
        IReadOnlyList<EventRegistration> confirmed,
        DateOnly tomorrow,
        DateTime utcNow,
        CancellationToken ct)
    {
        var dateStamp = tomorrow.ToString("yyyyMMdd");
        var orgKey = $"remind-t1-org:{race.Id}:{dateStamp}:{race.OrganizerUserId}";
        var distanceMap = race.Distances.Where(d => d.StartsOn(race.EventDate) == tomorrow).ToDictionary(d => d.Id);
        if (distanceMap.Count == 0 && race.EventDate != tomorrow)
        {
            return 0;
        }

        var runnerItems = confirmed
            .Where(r => distanceMap.ContainsKey(r.DistanceId))
            .Select(r => (Reg: r, Dist: distanceMap[r.DistanceId], Key: $"remind-t1:{race.Id}:{dateStamp}:{Recipient(r)}"))
            .ToList();

        var allKeys = runnerItems.Select(x => x.Key).Append(orgKey).ToList();
        var sentKeys = await dispatchStore.ListSentKeysAsync(allKeys, ct);
        var count = 0;

        if (race.EventDate == tomorrow && !sentKeys.Contains(orgKey))
        {
            var orgEmail = await ResolveOrganizerEmailAsync(race, ct);
            if (!string.IsNullOrWhiteSpace(orgEmail))
            {
                await TrySendEmailAsync(
                    EventNotificationTemplates.DayBeforeOrganizerEmail(race, orgEmail, confirmed.Count),
                    "organizer_race_minus_1",
                    race.Id,
                    ct);
            }

            await TrySendPushAsync(
                race.OrganizerUserId,
                EventNotificationTemplates.DayBeforeOrganizerPush(race, confirmed.Count),
                ct);

            await dispatchStore.RecordSentAsync(
                orgKey, race.Id, race.OrganizerUserId, "organizer_race_minus_1", "email+fcm", utcNow, ct);
            count++;
        }

        foreach (var (reg, distance, key) in runnerItems)
        {
            if (!sentKeys.Add(key))
            {
                continue;
            }

            var startTime = distance.StartAt ?? race.StartTime ?? new TimeOnly(5, 30);
            if (IsDeliverableEmail(reg.Email))
            {
                await TrySendEmailAsync(
                    EventNotificationTemplates.DayBeforeRunnerEmail(race, reg, distance, startTime),
                    "race_day_minus_1",
                    race.Id,
                    ct);
            }

            if (!reg.IsProxy)
            {
                await TrySendPushAsync(
                    reg.UserId,
                    EventNotificationTemplates.DayBeforeRunnerPush(race, reg, startTime),
                    ct);
            }

            await dispatchStore.RecordSentAsync(
                key, race.Id, reg.UserId, "race_day_minus_1", "email+fcm", utcNow, ct);
            count++;
        }

        return count;
    }

    private async Task<int> SendPreStartRemindersAsync(
        RaceEvent race,
        EventDistance distance,
        IReadOnlyList<EventRegistration> runners,
        DateTime gunUtc,
        TimeOnly startTime,
        DateTime utcNow,
        CancellationToken ct)
    {
        var stamp = gunUtc.ToString("yyyyMMddHHmm");
        var items = runners
            .Where(r => !r.IsProxy) // chỉ push → người đăng ký hộ không có thiết bị nhận
            .Select(r => (Reg: r, Key: $"remind-t60m:{distance.Id}:{stamp}:{Recipient(r)}"))
            .ToList();

        var sentKeys = await dispatchStore.ListSentKeysAsync(items.Select(x => x.Key).ToList(), ct);
        var count = 0;

        foreach (var (reg, key) in items)
        {
            if (!sentKeys.Add(key))
            {
                continue;
            }

            await TrySendPushAsync(
                reg.UserId,
                EventNotificationTemplates.PreStartReminderPush(race, reg, distance, startTime),
                ct);

            await dispatchStore.RecordSentAsync(
                key, race.Id, reg.UserId, "race_start_60m", "fcm", utcNow, ct);
            count++;
        }

        return count;
    }

    /// <summary>
    /// BTC huỷ giải: email từng VĐV đã đăng ký thành công (chờ duyệt / đã xác nhận) kèm link tới vé,
    /// push + hộp thư cho chủ tài khoản. Chống gửi trùng theo (giải, đơn đăng ký).
    /// </summary>
    public async Task NotifyEventCancelledAsync(
        RaceEvent race,
        IReadOnlyList<EventRegistration> targets,
        string userWebBase,
        DateTime utcNow,
        CancellationToken ct)
    {
        if (targets.Count == 0)
        {
            return;
        }

        var candidateKeys = targets
            .Select(r => (Reg: r, Key: $"event-cancelled:{race.Id}:reg-{r.Id:N}"))
            .ToList();
        var alreadySent = await dispatchStore.ListSentKeysAsync(candidateKeys.Select(x => x.Key).ToList(), ct);
        var pushedUsers = new HashSet<Guid>();

        foreach (var (reg, key) in candidateKeys)
        {
            if (!alreadySent.Add(key))
            {
                continue;
            }

            var ticketUrl = $"{userWebBase.TrimEnd('/')}/my-registrations/{reg.Id}";
            if (IsDeliverableEmail(reg.Email))
            {
                await TrySendEmailAsync(
                    EventNotificationTemplates.EventCancelledEmail(race, reg, reg.QuotedAmount ?? race.Distances.FirstOrDefault(d => d.Id == reg.DistanceId)?.Price, ticketUrl),
                    "event_cancelled",
                    race.Id,
                    ct);
            }

            // Đơn đăng ký hộ dùng chung UserId của chủ nhóm: chỉ push một lần cho mỗi tài khoản.
            if (pushedUsers.Add(reg.UserId))
            {
                await TrySendPushAsync(reg.UserId, EventNotificationTemplates.EventCancelledPush(race, reg), ct);
            }

            await dispatchStore.RecordSentAsync(key, race.Id, reg.UserId, "event_cancelled", "email+fcm", utcNow, ct);
        }
    }

    /// <summary>
    /// Người nhận trong khóa chống gửi trùng: đơn chính chủ giữ khóa theo UserId (như cũ);
    /// đơn đăng ký hộ dùng chung UserId của chủ nhóm nên phải khóa theo từng đơn.
    /// </summary>
    public static string Recipient(EventRegistration r) => r.IsProxy ? $"reg-{r.Id:N}" : r.UserId.ToString();

    private async Task<string?> ResolveOrganizerEmailAsync(RaceEvent race, CancellationToken ct)
    {
        if (IsDeliverableEmail(race.Organizer.Email))
        {
            return race.Organizer.Email.Trim();
        }

        try
        {
            var emails = await userContacts.GetEmailsByUserIdsAsync([race.OrganizerUserId], ct);
            if (emails.TryGetValue(race.OrganizerUserId, out var fallback) && IsDeliverableEmail(fallback))
            {
                return fallback;
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed resolving organizer email for user {UserId}", race.OrganizerUserId);
        }

        return null;
    }

    private static bool IsDeliverableEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email)
        && email.Contains('@')
        && !email.Contains("pending-", StringComparison.OrdinalIgnoreCase)
        && !email.EndsWith("@update.raceday.vn", StringComparison.OrdinalIgnoreCase);

    private async Task TrySendEmailAsync(EmailMessage message, string type, Guid eventId, CancellationToken ct)
    {
        try
        {
            await emailSender.SendAsync(message, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed sending {Type} email to {To} for event {EventId}", type, message.To, eventId);
        }
    }

    private async Task TrySendPushAsync(Guid userId, PushMessage message, CancellationToken ct)
    {
        Guid? eventId = message.Data is not null
            && message.Data.TryGetValue("eventId", out var eidStr)
            && Guid.TryParse(eidStr, out var parsedEid)
                ? parsedEid
                : null;

        await SaveInboxFromPushAsync(inbox, userId, eventId, message, logger, ct);

        try
        {
            await pushNotifier.SendToUserAsync(userId, message, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed sending FCM push '{Title}' to user {UserId}", message.Title, userId);
        }
    }

    internal static async Task SaveInboxFromPushAsync(
        IUserNotificationRepository? inbox,
        Guid userId,
        Guid? eventId,
        PushMessage message,
        ILogger logger,
        CancellationToken ct)
    {
        if (inbox is null || userId == Guid.Empty)
        {
            return;
        }

        var category = message.Data is not null && message.Data.TryGetValue("type", out var typeVal)
            ? typeVal
            : "general";

        try
        {
            await inbox.AddAsync(
                UserNotification.Create(userId, eventId, category, message.Title, message.Body, message.ClickUrl, DateTime.UtcNow),
                ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed recording inbox notification '{Title}' for user {UserId}", message.Title, userId);
        }
    }
}
