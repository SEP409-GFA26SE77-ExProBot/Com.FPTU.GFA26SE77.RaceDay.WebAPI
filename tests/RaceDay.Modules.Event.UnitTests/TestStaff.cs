using RaceDay.Modules.Event.Domain.Staff;

namespace RaceDay.Modules.Event.UnitTests;

/// <summary>Tạo hồ sơ nhân sự Organizer và phân công giải cho test.</summary>
internal static class TestStaff
{
    public static OrganizerStaff Profile(
        EventStaffRole role,
        string fullName = "Staff",
        string? email = null,
        Guid? organizerUserId = null,
        Guid? userId = null,
        bool active = true)
    {
        var profile = OrganizerStaff.Create(
            organizerUserId ?? Guid.NewGuid(),
            email ?? $"staff.{Guid.NewGuid():N}@test.vn",
            role,
            fullName,
            null);
        if (userId is { } uid)
        {
            profile.LinkUser(uid);
        }

        if (active)
        {
            profile.Activate(DateTime.UtcNow);
        }

        return profile;
    }

    /// <summary>Phân công Active (như AddDirect cũ) hoặc Invited khi <paramref name="active"/> = false.</summary>
    public static EventStaffMember Member(
        Guid eventId,
        EventStaffRole role,
        string fullName = "Staff",
        string? email = null,
        string? stationId = null,
        string? stationLabel = null,
        bool active = true)
        => Member(eventId, Profile(role, fullName, email, active: active), stationId, stationLabel);

    public static EventStaffMember Member(
        Guid eventId,
        OrganizerStaff profile,
        string? stationId = null,
        string? stationLabel = null)
    {
        var member = EventStaffMember.Assign(eventId, profile);
        if (!string.IsNullOrWhiteSpace(stationId))
        {
            member.AssignStation(stationId, stationLabel);
        }

        return member;
    }
}
