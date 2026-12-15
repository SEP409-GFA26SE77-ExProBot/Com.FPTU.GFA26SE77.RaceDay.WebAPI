using MediatR;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Iam.Contracts.Events;
using RaceDay.Shared.Application.Messaging;

namespace RaceDay.Modules.Event.Application.Staff;

/// <summary>
/// Sau đăng nhập thành công: hồ sơ nhân sự Invited → Active, và các phân công Invited của hồ sơ đó → Active
/// (kích hoạt ≠ đăng ký). Chỉ xét hồ sơ chưa bị xoá khỏi Organizer đang giữ tài khoản.
/// </summary>
public sealed class StaffActivationOnLoginHandler(
    IOrganizerStaffRepository profiles,
    IEventStaffMemberRepository staff,
    IEventUnitOfWork unitOfWork,
    ILogger<StaffActivationOnLoginHandler> logger) : INotificationHandler<IntegrationEventOccurred>
{
    public async Task Handle(IntegrationEventOccurred notification, CancellationToken cancellationToken)
    {
        if (notification.Event is not UserLoggedInIntegrationEvent loggedIn)
        {
            return;
        }

        var profile = await profiles.GetHolderByUserIdAsync(loggedIn.UserId, cancellationToken);
        if (profile is null)
        {
            return;
        }

        var changed = profile.Activate(DateTime.UtcNow);
        if (changed)
        {
            profiles.Update(profile);
        }

        var pending = (await staff.ListInvitedByUserAsync(loggedIn.UserId, cancellationToken))
            .Where(member => member.OrganizerStaffId == profile.Id)
            .ToList();
        foreach (var member in pending)
        {
            member.Activate(loggedIn.UserId);
            staff.Update(member);
        }

        if (!changed && pending.Count == 0)
        {
            return;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Activated staff profile {StaffId} and {Count} assignment(s) for user {UserId}",
            profile.Id,
            pending.Count,
            loggedIn.UserId);
    }
}
