using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Domain;

public class GroupTicketClaimTests
{
    [Fact]
    public void Claim_allows_pending_approval_and_only_participant_read_can_get_qr()
    {
        var reg = NewProxy();
        var person = Guid.NewGuid();
        var purchaser = reg.UserId;
        var now = DateTime.UtcNow;
        reg.QueueTicketClaim(now, now.AddHours(48));
        reg.ClaimTicket(person, now);
        Assert.Null(RegistrationDtoMapper.ToDto(reg, viewerIsParticipant: true).QrPayload);
        Assert.Equal(purchaser, reg.UserId);
        Assert.Equal(person, reg.RunnerUserId);

        reg.Confirm("1001");
        Assert.Null(RegistrationDtoMapper.ToDto(reg, viewerIsParticipant: true).QrPayload);
        reg.ActivateTicket(person, now);
        Assert.NotNull(RegistrationDtoMapper.ToDto(reg, viewerIsParticipant: true).QrPayload);
        var summary = RegistrationDtoMapper.ToDto(reg, groupSummary: true);
        Assert.Null(summary.QrPayload);
        Assert.Null(summary.IdNumber);
        Assert.Equal("", summary.Phone);
    }

    [Fact]
    public void Group_members_must_check_in_before_collecting_their_kits()
    {
        var now = DateTime.UtcNow;
        var staff = Guid.NewGuid();
        var members = Enumerable.Range(1, 5).Select(index =>
        {
            var reg = NewProxy();
            reg.Confirm($"100{index}");
            reg.ClaimTicket(Guid.NewGuid(), now);
            return reg;
        }).ToList();

        foreach (var reg in members.Take(3))
        {
            Assert.True(reg.ConfirmPresence(staff, now));
            Assert.False(reg.ConfirmPresence(staff, now.AddMinutes(1)));
            Assert.Equal(now, reg.CheckedInAtUtc);
            Assert.Equal(staff, reg.CheckedInByUserId);
            Assert.True(reg.ConfirmKitCollected(staff, now.AddMinutes(2)));
        }

        Assert.Equal(3, members.Count(m => m.KitCollectedAtUtc.HasValue));
        Assert.Equal(3, members.Count(m => m.AttendanceAtUtc.HasValue));
        foreach (var reg in members.Skip(3))
            Assert.Throws<DomainException>(() => reg.ConfirmKitCollected(staff, now));
        Assert.All(members, m => Assert.False(m.MarkGunStart(now)));
    }

    [Fact]
    public void Disputed_ticket_cannot_check_in_and_reissue_rotates_revision()
    {
        var reg = NewProxy();
        var now = DateTime.UtcNow;
        var actor = Guid.NewGuid();
        reg.ClaimTicket(Guid.NewGuid(), now);
        reg.Confirm("1001");
        var revision = reg.TicketRevision;
        reg.SuspendTicket(actor, "Đối chiếu sai địa chỉ email", now);

        Assert.Throws<DomainException>(() => reg.ConfirmPresence(actor, now));
        Assert.Null(RegistrationDtoMapper.ToDto(reg, viewerIsParticipant: true).QrPayload);
        reg.ReissueTicket(actor, "runner@example.com", "Đã đối chiếu hồ sơ", now, now.AddHours(48));
        Assert.NotEqual(revision, reg.TicketRevision);
        Assert.Null(reg.RunnerUserId);
        Assert.Throws<DomainException>(() => reg.ConfirmPresence(actor, now));
    }

    [Fact]
    public void Reissue_clears_shared_check_in_and_requires_the_new_recipient_to_claim()
    {
        var reg = NewProxy();
        var actor = Guid.NewGuid();
        var now = DateTime.UtcNow;
        reg.ClaimTicket(Guid.NewGuid(), now);
        reg.Confirm("1001");
        reg.CheckIn(actor, now);
        reg.SuspendTicket(actor, "Đổi người nhận", now);
        reg.ReissueTicket(actor, "new@example.com", "Đã đối chiếu", now, now.AddHours(24));

        Assert.Null(reg.CheckedInAtUtc);
        Assert.Null(reg.CheckedInByUserId);
        Assert.Throws<DomainException>(() => reg.CheckIn(actor, now));
        reg.ClaimTicket(Guid.NewGuid(), now);
        Assert.True(reg.CheckIn(actor, now.AddMinutes(1)));
    }

    [Fact]
    public void Unclaimed_or_suspended_email_tickets_cannot_use_the_shared_check_in()
    {
        var reg = NewProxy();
        var actor = Guid.NewGuid();
        var now = DateTime.UtcNow;
        reg.Confirm("1001");
        Assert.Throws<DomainException>(() => reg.CheckIn(actor, now));
        reg.ClaimTicket(Guid.NewGuid(), now);
        reg.SuspendTicket(actor, "Đối chiếu", now);
        Assert.Throws<DomainException>(() => reg.CheckIn(actor, now));
        Assert.Null(reg.CheckedInAtUtc);
    }

    private static EventRegistration NewProxy()
    {
        var reg = EventRegistration.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Runner",
            "original@example.com", "0901111222", null, null, "001234567890", null, null, null,
            null, null, null, null, null, "[]", null, null, true, Guid.NewGuid(), true);
        reg.RequireTicketClaim(reg.Email);
        reg.MarkPaidPendingApproval();
        return reg;
    }
}
