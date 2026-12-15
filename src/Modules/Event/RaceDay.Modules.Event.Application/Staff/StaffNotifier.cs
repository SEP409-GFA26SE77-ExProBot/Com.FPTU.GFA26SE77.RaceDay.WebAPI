using System.Globalization;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Iam.Application.Users.GetUser;
using RaceDay.Modules.Iam.Application.Users.ProvisionStaff;
using RaceDay.Modules.Iam.Application.Users.Queries;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Event.Application.Staff;

/// <summary>
/// Email gửi nhân sự. Chỉ gọi sau khi SaveChangesAsync thành công; lỗi gửi được ghi log và không làm hỏng thao tác.
/// Hồ sơ còn email tạm (@staff.raceday.local) thì không gửi.
/// </summary>
public sealed class StaffNotifier(
    IEmailSender emailSender,
    IConfiguration configuration,
    IMediator mediator,
    ILogger<StaffNotifier> logger)
{
    private string LoginUrl =>
        configuration["Frontend:AdminAppUrl"]?.TrimEnd('/')
        ?? configuration["Frontend:UserAppUrl"]?.TrimEnd('/')
        ?? "http://localhost:3001";

    public static string IamRoleName(EventStaffRole role)
        => role == EventStaffRole.Photographer ? "Photographer" : "Race-staff";

    public static string FormatDates(DateOnly eventDate, DateOnly? endDate)
    {
        var start = eventDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var last = StaffSchedule.LastDay(eventDate, endDate);
        return last == eventDate ? start : $"{start} – {last.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";
    }

    public static string StationText(string? stationLabel, string? stationId)
        => !string.IsNullOrWhiteSpace(stationLabel) ? stationLabel.Trim()
            : !string.IsNullOrWhiteSpace(stationId) ? stationId.Trim()
            : "Chưa phân vị trí";

    /// <summary>Email tài khoản mới (username + mật khẩu). Trả true khi đã gửi.</summary>
    public async Task<bool> SendAccountCreatedAsync(
        OrganizerStaff profile,
        ProvisionStaffAccountResult account,
        CancellationToken ct)
    {
        if (profile.HasPlaceholderEmail)
        {
            return false;
        }

        return await TrySendAsync(
            StaffCredentialEmailTemplates.AccountProvisioned(
                notifyEmail: profile.Email,
                fullName: profile.FullName,
                roleName: IamRoleName(profile.Role),
                username: account.Username,
                plainPassword: account.PlainPassword,
                accountEmail: account.AccountEmail,
                loginUrl: LoginUrl,
                eventName: null,
                stationLabel: null),
            "account_created",
            profile.Id,
            ct);
    }

    public async Task SendAddedToOrganizerAsync(OrganizerStaff profile, CancellationToken ct)
    {
        if (profile.HasPlaceholderEmail || profile.UserId is not { } userId)
        {
            return;
        }

        var username = await UsernameAsync(userId, ct);
        string? organizerName = null;
        try
        {
            organizerName = (await mediator.Send(new GetUserByIdQuery(profile.OrganizerUserId), ct))?.FullName;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read organizer name for staff email {StaffId}", profile.Id);
        }

        await TrySendAsync(
            StaffCredentialEmailTemplates.AddedToOrganizer(
                profile.Email,
                profile.FullName,
                IamRoleName(profile.Role),
                username ?? "(xem email tài khoản trước đây)",
                organizerName,
                LoginUrl),
            "added_to_organizer",
            profile.Id,
            ct);
    }

    public async Task SendAssignedAsync(
        OrganizerStaff profile,
        RaceEvent race,
        EventStaffMember member,
        CancellationToken ct)
    {
        if (profile.HasPlaceholderEmail)
        {
            return;
        }

        var username = profile.UserId is { } userId ? await UsernameAsync(userId, ct) : null;
        await TrySendAsync(
            StaffCredentialEmailTemplates.EventAssigned(
                profile.Email,
                profile.FullName,
                race.Name,
                FormatDates(race.EventDate, race.EndDate),
                race.StartTime?.ToString("HH:mm", CultureInfo.InvariantCulture),
                StationText(member.StationLabel, member.StationId),
                username,
                LoginUrl),
            "event_assigned",
            member.Id,
            ct);
    }

    public async Task SendStationChangedAsync(
        OrganizerStaff profile,
        RaceEvent race,
        string oldStation,
        string newStation,
        CancellationToken ct)
    {
        if (profile.HasPlaceholderEmail)
        {
            return;
        }

        var username = profile.UserId is { } userId ? await UsernameAsync(userId, ct) : null;
        await TrySendAsync(
            StaffCredentialEmailTemplates.EventStationChanged(
                profile.Email,
                profile.FullName,
                race.Name,
                FormatDates(race.EventDate, race.EndDate),
                oldStation,
                newStation,
                username),
            "station_changed",
            profile.Id,
            ct);
    }

    public async Task SendRemovedFromEventAsync(
        OrganizerStaff profile,
        string eventName,
        DateOnly eventDate,
        DateOnly? endDate,
        string reason,
        CancellationToken ct)
    {
        if (profile.HasPlaceholderEmail)
        {
            return;
        }

        await TrySendAsync(
            StaffCredentialEmailTemplates.RemovedFromEvent(
                profile.Email,
                profile.FullName,
                eventName,
                FormatDates(eventDate, endDate),
                reason),
            "removed_from_event",
            profile.Id,
            ct);
    }

    private async Task<string?> UsernameAsync(Guid userId, CancellationToken ct)
    {
        try
        {
            var summaries = await mediator.Send(new GetUsersAccessSummaryQuery([userId]), ct);
            return summaries is not null && summaries.TryGetValue(userId, out var summary) ? summary.Username : null;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read username for staff user {UserId}", userId);
            return null;
        }
    }

    private async Task<bool> TrySendAsync(EmailMessage message, string kind, Guid referenceId, CancellationToken ct)
    {
        try
        {
            await emailSender.SendAsync(message, ct);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to send staff email {Kind} for {ReferenceId}", kind, referenceId);
            return false;
        }
    }
}
