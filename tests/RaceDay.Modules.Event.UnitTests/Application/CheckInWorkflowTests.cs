using RaceDay.Modules.Event.Domain.Staff;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.KitPickup;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

[Trait("Workflow", "WF-02")]
public class CheckInWorkflowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Simulation_opens_check_in_for_the_chosen_distance_only_and_staff_can_check_in(bool configured)
    {
        var h = new Harness();
        var now = DateTime.UtcNow;
        var local = TimeZoneInfo.ConvertTimeFromUtc(now, RaceLocalTime.Zone);
        if (configured)
            h.Race.SetKitPickup(local.AddHours(-2), local.AddHours(-1), "Kit desk");
        else
            h.Race.RescheduleDistanceStart(h.Distance.Id, DateOnly.FromDateTime(local.AddDays(2)), new TimeOnly(8, 0));
        var date = h.Race.EventDate;
        var start = h.Distance.StartAt;
        var common = KitPickupPolicy.Resolve(h.Race);
        var gate = Substitute.For<ISimulationDemoGate>();
        gate.Enabled.Returns(true);
        var handler = new OpenSimulationRunnerCheckInCommandHandler(h.Events, h.UnitOfWork, h.Current, gate, new CheckInClock(now));
        var action = new OpenSimulationRunnerCheckInCommand(h.Race.Id, h.Distance.Id);

        var opened = await handler.Handle(action, default);
        var own = Assert.Single(opened.Distances);
        Assert.True(KitPickupPolicy.Resolve(h.Race, h.Distance).Contains(now));
        Assert.Equal(TimeSpan.FromHours(1), own.ClosesAtUtc - own.OpensAtUtc);
        Assert.Equal((common.OpensAtUtc, common.ClosesAtUtc), (opened.OpensAtUtc, opened.ClosesAtUtc));
        Assert.False(KitPickupPolicy.Resolve(h.Race).Contains(now));
        Assert.Equal(configured ? "Kit desk" : null, opened.Location);
        Assert.Equal(date, h.Race.EventDate);
        Assert.Equal(start, h.Distance.StartAt);
        Assert.Equal(own, Assert.Single((await handler.Handle(action, default)).Distances));
        h.Events.Received(2).Update(h.Race);

        var staffId = Guid.NewGuid();
        h.Current.UserId.Returns(staffId);
        h.Staff.ExistsActiveStaffUserAsync(h.Race.Id, staffId, default).Returns(true);
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(action, default));
        await h.CheckIn.Handle(new CheckInRegistrationCommand(h.Race.Id, Bib: "21K0001", QrPayload: null), default);
        Assert.NotNull(h.Registration.CheckedInAtUtc);

        h.Current.UserId.Returns(h.OrganizerId);
        gate.Enabled.Returns(false);
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(action, default));
        h.Events.Received(2).Update(h.Race);
    }

    [Fact]
    public async Task Started_distance_refuses_new_check_ins_but_still_serves_runners_already_checked_in()
    {
        var h = new Harness();
        var staffId = Guid.NewGuid();
        h.Race.SetKitPickup(VietnamNow(-2), VietnamNow(2), null);
        typeof(RaceEvent).GetProperty(nameof(RaceEvent.Status))!.SetValue(h.Race, RaceEventStatus.InProgress);
        var startedAt = DateTime.UtcNow.AddMinutes(-10);
        h.Race.MarkDistanceStarted(h.Distance.Id, startedAt);
        var command = new CheckInRegistrationCommand(h.Race.Id, "21K0001", null);
        var activate = new ActivateTicketCommandHandler(h.Events, h.Registrations, h.Current, h.UnitOfWork,
            Substitute.For<MediatR.ISender>());

        var refused = await Assert.ThrowsAsync<DomainException>(() => h.CheckIn.Handle(command, default));
        Assert.Equal(EventDistance.StartedCode, refused.Code);
        Assert.Contains("Half Marathon", refused.Message);
        Assert.Equal(EventDistance.StartedCode, (await Assert.ThrowsAsync<DomainException>(
            () => h.Preview.Handle(new(h.Race.Id, "21K0001", null), default))).Code);
        h.Current.UserId.Returns(h.Registration.UserId);
        Assert.Equal(EventDistance.StartedCode, (await Assert.ThrowsAsync<DomainException>(
            () => activate.Handle(new(h.Registration.Id), default))).Code);
        Assert.False(RegistrationDtoMapper.ToDto(h.Registration, h.Race, h.Distance).CanActivateTicket);
        h.Current.UserId.Returns(h.OrganizerId);

        // Lượt quét offline trước lúc xuất phát vẫn là check-in hợp lệ.
        await h.CheckIn.Handle(command with { CapturedAtUtc = startedAt.AddMinutes(-1) }, default);
        Assert.Equal(startedAt.AddMinutes(-1), h.Registration.CheckedInAtUtc);
        Assert.True((await h.CheckIn.Handle(command, default)).AlreadyCheckedIn);
        Assert.True((await h.Preview.Handle(new(h.Race.Id, "21K0001", null), default)).CheckedIn);
        Assert.True(h.Registration.ConfirmKitCollected(staffId, DateTime.UtcNow));
        Assert.True(RegistrationDtoMapper.ToDto(h.Registration, h.Race, h.Distance).CanActivateTicket);
    }

    private sealed class CheckInClock(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task Simulation_runner_window_crosses_midnight_without_changing_other_distance_times()
    {
        var h = new Harness();
        var date = new DateOnly(2026, 12, 14);
        var another = EventDistance.Create(h.Race.Id, "10 km", 10, 10, 500_000, type: "10K");
        h.Race.ReplaceDistances([h.Distance, another]);
        h.Race.RescheduleDistanceStart(h.Distance.Id, date, new TimeOnly(8, 0));
        h.Race.RescheduleDistanceStart(another.Id, date, new TimeOnly(9, 0));
        var gate = Substitute.For<ISimulationDemoGate>();
        gate.Enabled.Returns(true);
        var utcNow = RaceLocalTime.ToUtc(date, new TimeOnly(23, 40));
        var handler = new OpenSimulationRunnerCheckInCommandHandler(h.Events, h.UnitOfWork, h.Current, gate, new CheckInClock(utcNow));

        var opened = await handler.Handle(new OpenSimulationRunnerCheckInCommand(h.Race.Id, h.Distance.Id), default);

        var own = opened.Distances.Single(d => d.DistanceId == h.Distance.Id);
        Assert.Equal(("2026-12-14T23:40", "2026-12-15T00:40"), (own.OpensAtLocal, own.ClosesAtLocal));
        var other = opened.Distances.Single(d => d.DistanceId == another.Id);
        Assert.Equal(("2026-12-14T06:00", "2026-12-14T09:00", (string?)null),
            (other.OpensAtLocal, other.ClosesAtLocal, other.ConfiguredOpensAt));
        Assert.Equal(date, h.Race.EventDate);
        Assert.Equal(new TimeOnly(8, 0), h.Distance.StartAt);
        Assert.Equal(new TimeOnly(9, 0), another.StartAt);
    }

    [Fact]
    public async Task Email_check_in_uses_the_shared_window_timestamp_and_kit_sequence()
    {
        var h = new Harness();
        var now = DateTime.UtcNow;
        h.Registration.RequireTicketClaim(h.Registration.Email);
        h.Registration.ClaimTicket(Guid.NewGuid(), now);
        var staffId = Guid.NewGuid();
        h.Current.UserId.Returns(staffId);
        h.Staff.ExistsActiveStaffUserAsync(h.Race.Id, staffId, default).Returns(true);
        h.Race.SetKitPickup(VietnamNow(2), VietnamNow(5), null);

        var outside = await Assert.ThrowsAsync<DomainException>(() =>
            h.CheckIn.Handle(new(h.Race.Id, "21K0001", null), default));
        Assert.Equal("KIT_OUTSIDE_WINDOW", outside.Code);
        Assert.Null(h.Registration.CheckedInAtUtc);
        Assert.Throws<DomainException>(() => h.Registration.ConfirmKitCollected(staffId, now));

        await Assert.ThrowsAsync<DomainException>(() => h.CheckIn.Handle(
            new(h.Race.Id, "21K0001", null, OutsideWindowReason: "BTC cho phép"), default));
        h.Race.SetKitPickup(VietnamNow(-1), VietnamNow(1), null);
        var result = await h.CheckIn.Handle(new(h.Race.Id, "21K0001", null), default);
        Assert.True(result.RequiresTicketClaim);
        Assert.Equal(h.Registration.CheckedInAtUtc, result.CheckedInAtUtc);
        Assert.Equal(staffId, h.Registration.CheckedInByUserId);
        Assert.Null(h.Registration.KitCollectedAtUtc);
        var replay = await h.CheckIn.Handle(new(h.Race.Id, "21K0001", null), default);
        Assert.True(replay.AlreadyCheckedIn);
        Assert.Equal(result.CheckedInAtUtc, replay.CheckedInAtUtc);
        Assert.True(h.Registration.ConfirmKitCollected(staffId, now.AddMinutes(1)));
    }

    [Fact]
    public async Task Kit_photo_is_required_on_first_confirmation_and_private_to_the_runner()
    {
        var h = new Harness();
        h.Registration.CheckIn(h.OrganizerId);
        var storage = Substitute.For<IKitPhotoStorage>();
        var handler = new ConfirmKitCollectedCommandHandler(h.Events, h.Registrations, h.Staff,
            h.Current, h.UnitOfWork, photoPolicy: new KitPhotoPolicy(true), photoStorage: storage);
        var command = new ConfirmKitCollectedCommand(h.Race.Id, h.Registration.Id);
        var missing = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, default));
        Assert.Equal("KIT_PHOTO_REQUIRED", missing.Code);
        Assert.Null(h.Registration.KitCollectedAtUtc);

        var bytes = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAIAAAD91JpzAAAAEElEQVR4nGP8zwACTGCSAQANHQEDgslx/wAAAABJRU5ErkJggg==");
        var photo = new KitPhotoUpload(Guid.NewGuid(), bytes);
        var result = await handler.Handle(command with { Photo = photo }, default);
        Assert.False(result.AlreadyConfirmed);
        Assert.Equal(photo.Key, h.Registration.KitPhotoKey);
        Assert.Equal(result.KitCollectedAtUtc, (await handler.Handle(command, default)).KitCollectedAtUtc);
        await storage.Received(1).SaveAsync(photo.Key, bytes, Arg.Any<CancellationToken>());

        var reader = new GetKitPhotoQueryHandler(h.Registrations, h.Events, h.Staff, h.Current, storage);
        var query = new GetKitPhotoQuery(h.Registration.Id);
        h.Staff.ListActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        h.Current.UserId.Returns(Guid.NewGuid());
        Assert.Null(await reader.Handle(query, default));
        await storage.DidNotReceive().ReadAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());

        storage.ReadAsync(photo.Key, Arg.Any<CancellationToken>()).Returns(bytes);
        h.Current.UserId.Returns(h.Registration.RunnerUserId);
        var image = await reader.Handle(query, default);
        Assert.Equal("image/png", image?.ContentType);
        Assert.Equal(bytes, image?.Bytes);
    }

    [Fact]
    public async Task Group_roster_returns_each_member_and_pending_status_without_sensitive_fields()
    {
        var h = new Harness();
        var groupId = Guid.NewGuid();
        var first = h.CreateRegistration(groupId);
        var second = h.CreateRegistration(groupId, isProxy: true);
        first.MarkPaidPendingApproval();
        first.Confirm("21K0002");
        h.Registrations.ListByEventAsync(h.Race.Id, default).Returns(new[] { h.Registration, first, second });
        var handler = new ListEventCheckInsQueryHandler(h.Events, h.Registrations, h.Staff, h.Current);

        var members = await handler.Handle(new(h.Race.Id, groupId), default);

        Assert.Equal(2, members.Count);
        Assert.All(members, r => Assert.Equal(groupId, r.GroupId));
        Assert.Contains(members, r => r.RegistrationId == first.Id && !r.IsProxy && r.Status == "confirmed");
        Assert.Contains(members, r => r.RegistrationId == second.Id && r.IsProxy && r.Status == "pending_payment");
        Assert.All(members, r => Assert.False(r.CheckedIn));
        var payload = JsonSerializer.SerializeToElement(members);
        foreach (var row in payload.EnumerateArray())
            foreach (var key in new[] { "IdNumber", "QrPayload", "Email", "Phone", "HealthCertUrl" })
                Assert.False(row.TryGetProperty(key, out _));
        Assert.Empty(await handler.Handle(new(h.Race.Id, Guid.NewGuid()), default));
        Assert.Equal(2, (await handler.Handle(new(h.Race.Id), default)).Count);
    }

    [Theory]
    [InlineData(RaceStatus.DNS)]
    [InlineData(RaceStatus.DNF)]
    [InlineData(RaceStatus.DQ)]
    public async Task Event_roster_hides_stopped_runners_but_the_group_view_keeps_them(RaceStatus stopped)
    {
        var h = new Harness();
        var groupId = Guid.NewGuid();
        var runner = h.CreateRegistration(groupId);
        runner.MarkPaidPendingApproval();
        runner.Confirm("21K0002");
        var start = DateTime.UtcNow.AddMinutes(-10);
        if (stopped == RaceStatus.DNF) runner.RecordChipStart(start);
        runner.ChangeRaceStatus(stopped, "Lý do", Guid.NewGuid(), DateTime.UtcNow, start);
        h.Registrations.ListByEventAsync(h.Race.Id, default).Returns(new[] { h.Registration, runner });
        var handler = new ListEventCheckInsQueryHandler(h.Events, h.Registrations, h.Staff, h.Current);

        Assert.Equal(RegistrationStatus.Confirmed, runner.Status);
        Assert.Equal(h.Registration.Id, Assert.Single(await handler.Handle(new(h.Race.Id), default)).RegistrationId);
        Assert.Equal(runner.Id, Assert.Single(await handler.Handle(new(h.Race.Id, groupId), default)).RegistrationId);
    }

    [Theory]
    [InlineData(RaceStatus.DNS)]
    [InlineData(RaceStatus.DNF)]
    [InlineData(RaceStatus.DQ)]
    public async Task Stopped_runner_cannot_preview_check_in_or_activate_the_ticket(RaceStatus stopped)
    {
        var h = new Harness();
        var start = DateTime.UtcNow.AddMinutes(-10);
        if (stopped == RaceStatus.DNF) h.Registration.RecordChipStart(start);
        h.Registration.ChangeRaceStatus(stopped, "Lý do", Guid.NewGuid(), DateTime.UtcNow, start);
        h.Race.SetKitPickup(DateTime.UtcNow.AddHours(6), DateTime.UtcNow.AddHours(8), null);

        var preview = await Assert.ThrowsAsync<DomainException>(
            () => h.Preview.Handle(new(h.Race.Id, "21K0001", null), default));
        var checkIn = await Assert.ThrowsAsync<DomainException>(
            () => h.CheckIn.Handle(new(h.Race.Id, "21K0001", null), default));

        Assert.Equal(EventRegistration.RaceStoppedCode, preview.Code);
        Assert.Equal(EventRegistration.RaceStoppedCode, checkIn.Code);
        Assert.Contains(stopped.ToString(), checkIn.Message);
        Assert.Null(h.Registration.CheckedInAtUtc);
        Assert.False(h.Registration.CanActivateTicket);
        Assert.Throws<DomainException>(() => h.Registration.ActivateTicket(h.Registration.UserId, DateTime.UtcNow));
    }

    [Fact]
    public void Checked_in_runner_who_is_disqualified_cannot_collect_the_kit_but_a_repeated_scan_stays_idempotent()
    {
        var h = new Harness();
        var staff = Guid.NewGuid();
        Assert.True(h.Registration.CheckIn(staff, DateTime.UtcNow));
        h.Registration.ChangeRaceStatus(RaceStatus.DQ, "Lý do", staff, DateTime.UtcNow, null);

        Assert.False(h.Registration.CheckIn(staff, DateTime.UtcNow));
        Assert.Equal(EventRegistration.RaceStoppedCode, Assert.Throws<DomainException>(
            () => h.Registration.ConfirmKitCollected(staff, DateTime.UtcNow)).Code);
        Assert.Null(h.Registration.KitCollectedAtUtc);
    }

    [Fact]
    public async Task Group_roster_denies_unassigned_staff_before_loading_members()
    {
        var h = new Harness();
        h.Current.UserId.Returns(Guid.NewGuid());
        var handler = new ListEventCheckInsQueryHandler(h.Events, h.Registrations, h.Staff, h.Current);
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new(h.Race.Id, Guid.NewGuid()), default));
        await h.Registrations.DidNotReceive().ListByEventAsync(Arg.Any<Guid>(), default);
    }

    [Fact]
    public async Task Group_preview_and_check_in_identify_only_the_scanned_member()
    {
        var h = new Harness();
        var groupId = Guid.NewGuid();
        var first = h.CreateRegistration(groupId, isProxy: true);
        var second = h.CreateRegistration(groupId, isProxy: true);
        first.MarkPaidPendingApproval(); first.Confirm("21K0002");
        second.MarkPaidPendingApproval(); second.Confirm("21K0003");
        h.Registrations.GetByEventAndBibAsync(h.Race.Id, "21K0002", default).Returns(first);
        var preview = await h.Preview.Handle(new(h.Race.Id, "21K0002", null), default);
        Assert.Equal(groupId, preview.GroupId);
        Assert.True(preview.IsProxy);
        Assert.Null(first.CheckedInAtUtc);
        var result = await h.CheckIn.Handle(new(h.Race.Id, "21K0002", null), default);
        Assert.Equal(groupId, result.GroupId);
        Assert.True(result.IsProxy);
        Assert.NotNull(first.CheckedInAtUtc);
        Assert.Null(second.CheckedInAtUtc);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Staff_roster_limits_fields_and_includes_both_check_in_states(bool checkedIn)
    {
        var h = new Harness();
        var id = Guid.NewGuid();
        h.Current.UserId.Returns(id);
        var member = TestStaff.Member(h.Race.Id, EventStaffRole.RaceStaff, "Staff", "staff@test.vn");
        member.LinkUser(id);
        h.Staff.ListActiveByUserIdAsync(id, default).Returns(new[] { member });
        if (checkedIn) h.Registration.CheckIn(id);
        h.Registrations.ListByEventAsync(h.Race.Id, default).Returns(new[] { h.Registration });
        var handler = new ListEventRegistrationsQueryHandler(h.Events, h.Registrations, h.Staff, h.Current);
        var row = JsonSerializer.SerializeToElement(Assert.Single(await handler.Handle(new(h.Race.Id), default)));
        Assert.Equal(checkedIn, row.GetProperty("CheckedInAtUtc").ValueKind != JsonValueKind.Null);
        Assert.True(row.TryGetProperty("MedicalCodes", out _));
        Assert.True(row.TryGetProperty("ShirtSize", out _));
        foreach (var key in new[] { "QrPayload", "IdNumber", "HealthCertUrl", "TicketCode", "EmergencyPhone" })
            Assert.False(row.TryGetProperty(key, out _));
    }

    [Theory]
    [InlineData(EventStaffRole.Photographer, true)]
    [InlineData(EventStaffRole.RaceStaff, false)]
    public async Task Roster_denies_other_roles_and_events(EventStaffRole role, bool sameEvent)
    {
        var h = new Harness();
        var id = Guid.NewGuid();
        h.Current.UserId.Returns(id);
        var member = TestStaff.Member(sameEvent ? h.Race.Id : Guid.NewGuid(), role, "Staff", "staff@test.vn");
        member.LinkUser(id);
        h.Staff.ListActiveByUserIdAsync(id, default).Returns(new[] { member });
        var handler = new ListEventRegistrationsQueryHandler(h.Events, h.Registrations, h.Staff, h.Current);
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new(h.Race.Id), default));
        await h.Registrations.DidNotReceive().ListByEventAsync(h.Race.Id, default);
    }

    [Fact]
    public async Task Preview_signed_qr_returns_identity_without_recording_check_in()
    {
        var h = new Harness();
        h.Registration.ActivateTicket(h.Registration.UserId, DateTime.UtcNow);
        var qr = JsonSerializer.Serialize(TicketQr.Payload(h.Registration, h.Distance));

        var result = await h.Preview.Handle(new PreviewCheckInQuery(h.Race.Id, null, qr), CancellationToken.None);

        Assert.Equal(h.Registration.Id, result.RegistrationId);
        Assert.Equal(h.Registration.BibNumber, result.BibNumber);
        Assert.Equal("079123456789", result.IdNumber);
        Assert.Equal(h.Registration.FullName, result.FullName);
        Assert.False(result.CheckedIn);
        Assert.Null(result.CheckedInAtUtc);
        Assert.Null(h.Registration.CheckedInAtUtc);
        Assert.Null(h.Registration.CheckedInByUserId);
        h.Registrations.DidNotReceive().Update(Arg.Any<EventRegistration>());
        await h.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());

        await h.CheckIn.Handle(new CheckInRegistrationCommand(h.Race.Id, null, qr), CancellationToken.None);
        Assert.NotNull(h.Registration.CheckedInAtUtc);
        await h.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Preview_outside_window_is_read_only_and_preserves_existing_check_in()
    {
        var h = StaffOutsideWindow(out var staffId);
        var request = new PreviewCheckInQuery(h.Race.Id, "21K0001", null);
        Assert.False((await h.Preview.Handle(request, CancellationToken.None)).CheckedIn);
        h.Registration.CheckIn(staffId);
        var at = h.Registration.CheckedInAtUtc;

        var result = await h.Preview.Handle(request, CancellationToken.None);

        Assert.True(result.CheckedIn);
        Assert.Equal(at, result.CheckedInAtUtc);
        Assert.Equal(at, h.Registration.CheckedInAtUtc);
        await h.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Preview_rejects_unassigned_users_before_resolving_identity()
    {
        var h = new Harness();
        h.Current.UserId.Returns(Guid.NewGuid());
        await Assert.ThrowsAsync<DomainException>(() => h.Preview.Handle(
            new PreviewCheckInQuery(h.Race.Id, "21K0001", null), CancellationToken.None));
        await h.Registrations.DidNotReceive().GetByEventAndBibAsync(
            Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(RegistrationStatus.PendingPayment)]
    [InlineData(RegistrationStatus.Cancelled)]
    [InlineData(RegistrationStatus.Finished)]
    public async Task Preview_rejects_ineligible_registrations(RegistrationStatus status)
    {
        var h = new Harness(status);
        await Assert.ThrowsAsync<DomainException>(() => h.Preview.Handle(
            new PreviewCheckInQuery(h.Race.Id, "21K0001", null), CancellationToken.None));
    }

    [Theory]
    [InlineData("unsigned")]
    [InlineData("wrong-sig")]
    [InlineData("other-bib")]
    [InlineData("other-user")]
    public async Task Preview_rejects_tampered_qr(string variant)
    {
        var h = new Harness();
        var bib = h.Registration.BibNumber!;
        var payload = new Dictionary<string, object>
        {
            ["event_id"] = h.Race.Id,
            ["user_id"] = variant == "other-user" ? Guid.NewGuid() : h.Registration.UserId,
            ["bib"] = variant == "other-bib" ? bib + "9" : bib,
        };
        if (variant != "unsigned")
            payload["sig"] = variant == "wrong-sig" ? "invalid" : TicketQr.Sign(h.Race.Id, bib, h.Registration.UserId);
        await Assert.ThrowsAsync<DomainException>(() => h.Preview.Handle(
            new PreviewCheckInQuery(h.Race.Id, null, JsonSerializer.Serialize(payload)), CancellationToken.None));
        Assert.Null(h.Registration.CheckedInAtUtc);
    }

    [Fact]
    [Trait("Feature", "MF-05")]
    public async Task Approve_Assigns_Bib_And_Qr_Appears_Only_After_Activation()
    {
        var h = new Harness(RegistrationStatus.PendingApproval);
        h.Registrations.NextBibNumberAsync(h.Race.Id, h.Distance.Id, Arg.Any<CancellationToken>())
            .Returns("21K0001");

        var ticket = await h.Approve.Handle(new ApproveRegistrationCommand(h.Registration.Id, null), CancellationToken.None);

        Assert.Equal("confirmed", ticket.Status);
        Assert.Equal("21K0001", ticket.BibNumber);
        Assert.NotNull(ticket.TicketCode);
        Assert.Null(ticket.QrPayload);
        Assert.True(ticket.CanActivateTicket);
        await h.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());

        h.Registration.ActivateTicket(h.Registration.UserId, DateTime.UtcNow);
        var activated = RegistrationDtoMapper.ToDto(h.Registration, h.Race, h.Distance);
        Assert.NotNull(activated.QrPayload);
        Assert.False(activated.CanActivateTicket);
        var qr = JsonSerializer.Serialize(activated.QrPayload);
        using var document = JsonDocument.Parse(qr);
        Assert.Equal(h.Race.Id, document.RootElement.GetProperty("event_id").GetGuid());
        Assert.Equal("21K0001", document.RootElement.GetProperty("bib").GetString());

        var result = await h.CheckIn.Handle(new CheckInRegistrationCommand(h.Race.Id, null, qr), CancellationToken.None);

        Assert.Equal(h.Registration.Id, result.RegistrationId);
        Assert.False(result.AlreadyCheckedIn);
        Assert.Equal(h.OrganizerId, h.Registration.CheckedInByUserId);
        await h.UnitOfWork.Received(2).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    [Trait("Feature", "MF-05")]
    public async Task Approve_Rejects_Bib_Already_Assigned_To_Another_Runner()
    {
        var h = new Harness(RegistrationStatus.PendingApproval);
        var other = h.CreateRegistration();
        other.Confirm("21K0001");
        h.Registrations.GetByEventAndBibAsync(h.Race.Id, "21K0001", Arg.Any<CancellationToken>()).Returns(other);

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            h.Approve.Handle(new ApproveRegistrationCommand(h.Registration.Id, "21K0001"), CancellationToken.None));

        Assert.Contains("đã được cấp", error.Message);
        Assert.Equal(RegistrationStatus.PendingApproval, h.Registration.Status);
        Assert.Null(h.Registration.BibNumber);
        h.Registrations.DidNotReceive().Update(Arg.Any<EventRegistration>());
        await h.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    [Trait("Feature", "MF-05")]
    public async Task Approve_Rejects_Bib_Outside_Configured_Range()
    {
        var h = new Harness(RegistrationStatus.PendingApproval);

        await Assert.ThrowsAsync<DomainException>(() =>
            h.Approve.Handle(new ApproveRegistrationCommand(h.Registration.Id, "21K9999"), CancellationToken.None));

        Assert.Equal(RegistrationStatus.PendingApproval, h.Registration.Status);
        await h.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(RegistrationStatus.Rejected)]
    [InlineData(RegistrationStatus.Cancelled)]
    [InlineData(RegistrationStatus.Finished)]
    [Trait("Feature", "MF-05")]
    public async Task Approve_Rejects_Ineligible_Registration(RegistrationStatus status)
    {
        var h = new Harness(status);
        h.Registrations.GetByEventAndBibAsync(h.Race.Id, "21K0002", Arg.Any<CancellationToken>())
            .Returns((EventRegistration?)null);

        await Assert.ThrowsAsync<DomainException>(() =>
            h.Approve.Handle(new ApproveRegistrationCommand(h.Registration.Id, "21K0002"), CancellationToken.None));

        Assert.Equal(status, h.Registration.Status);
        await h.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("organizer")]
    [InlineData("staff")]
    [InlineData("admin")]
    [Trait("Feature", "MF-06")]
    public async Task Authorized_Actor_Checks_In_By_Bib(string actor)
    {
        var h = new Harness();
        var actorId = actor == "organizer" ? h.OrganizerId : Guid.NewGuid();
        h.Current.UserId.Returns(actorId);
        h.Current.IsAdmin.Returns(actor == "admin");
        h.Staff.ExistsActiveStaffUserAsync(h.Race.Id, actorId, Arg.Any<CancellationToken>())
            .Returns(actor == "staff");

        var result = await h.CheckIn.Handle(new CheckInRegistrationCommand(h.Race.Id, " 21K0001 ", null), CancellationToken.None);

        Assert.Equal(h.Registration.Id, result.RegistrationId);
        Assert.Equal("confirmed", result.Status);
        Assert.False(result.AlreadyCheckedIn);
        Assert.NotEqual(default, result.CheckedInAtUtc);
        Assert.Equal(actorId, h.Registration.CheckedInByUserId);
        Assert.Equal(21, result.DistanceKm);
        h.Registrations.Received(1).Update(h.Registration);
        await h.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    [Trait("Feature", "MF-06")]
    public async Task Qr_From_Another_Event_Is_Rejected_Before_Registration_Lookup()
    {
        var h = new Harness();
        var qr = JsonSerializer.Serialize(new { event_id = Guid.NewGuid(), bib = "21K0001" });

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            h.CheckIn.Handle(new CheckInRegistrationCommand(h.Race.Id, null, qr), CancellationToken.None));

        Assert.Equal("QR không thuộc giải đang check-in.", error.Message);
        await h.Registrations.DidNotReceive().GetByEventAndBibAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await h.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("{}")]
    [InlineData("{\"bib\":\"unknown\"}")]
    [Trait("Feature", "MF-06")]
    public async Task Invalid_Or_Unknown_Qr_Does_Not_Record_CheckIn(string qr)
    {
        var h = new Harness();

        await Assert.ThrowsAsync<DomainException>(() =>
            h.CheckIn.Handle(new CheckInRegistrationCommand(h.Race.Id, null, qr), CancellationToken.None));

        Assert.Null(h.Registration.CheckedInAtUtc);
        await h.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    [Trait("Feature", "MF-06")]
    public async Task Unassigned_User_Cannot_Check_In_An_Event()
    {
        var h = new Harness();
        h.Current.UserId.Returns(Guid.NewGuid());

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            h.CheckIn.Handle(new CheckInRegistrationCommand(h.Race.Id, "21K0001", null), CancellationToken.None));

        Assert.Equal("Bạn không có quyền check-in giải này.", error.Message);
        await h.Registrations.DidNotReceive().GetByEventAndBibAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await h.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    [Trait("Feature", "MF-06")]
    public async Task Anonymous_User_Cannot_Check_In()
    {
        var h = new Harness();
        h.Current.UserId.Returns((Guid?)null);

        await Assert.ThrowsAsync<DomainException>(() =>
            h.CheckIn.Handle(new CheckInRegistrationCommand(h.Race.Id, "21K0001", null), CancellationToken.None));

        await h.Events.DidNotReceive().GetByIdWithDetailsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(RegistrationStatus.PendingPayment)]
    [InlineData(RegistrationStatus.PendingApproval)]
    [InlineData(RegistrationStatus.Rejected)]
    [InlineData(RegistrationStatus.Cancelled)]
    [InlineData(RegistrationStatus.Finished)]
    [Trait("Feature", "MF-06")]
    public async Task Ineligible_Registration_Cannot_Check_In(RegistrationStatus status)
    {
        var h = new Harness(status);

        await Assert.ThrowsAsync<DomainException>(() =>
            h.CheckIn.Handle(new CheckInRegistrationCommand(h.Race.Id, "21K0001", null), CancellationToken.None));

        Assert.Null(h.Registration.CheckedInAtUtc);
        Assert.Null(h.Registration.CheckedInByUserId);
        await h.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    [Trait("Feature", "MF-06")]
    public async Task Replayed_CheckIn_Preserves_First_Timestamp_And_Staff()
    {
        var h = new Harness();
        var firstStaff = Guid.NewGuid();
        h.Registration.CheckIn(firstStaff);
        var firstTimestamp = h.Registration.CheckedInAtUtc;

        var result = await h.CheckIn.Handle(new CheckInRegistrationCommand(h.Race.Id, "21K0001", null), CancellationToken.None);

        Assert.True(result.AlreadyCheckedIn);
        Assert.Equal(firstTimestamp, result.CheckedInAtUtc);
        Assert.Equal(firstStaff, h.Registration.CheckedInByUserId);
        h.Registrations.DidNotReceive().Update(Arg.Any<EventRegistration>());
        await h.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    [Trait("Feature", "MF-06")]
    public async Task Signed_Ticket_Qr_Checks_In()
    {
        var h = new Harness();
        h.Registration.ActivateTicket(h.Registration.UserId, DateTime.UtcNow);
        var bib = h.Registration.BibNumber!;
        h.Registrations.GetByEventAndBibAsync(h.Race.Id, bib, Arg.Any<CancellationToken>()).Returns(h.Registration);
        var qr = JsonSerializer.Serialize(TicketQr.Payload(h.Registration, h.Distance));

        var result = await h.CheckIn.Handle(new CheckInRegistrationCommand(h.Race.Id, null, qr), CancellationToken.None);

        Assert.Equal(h.Registration.Id, result.RegistrationId);
        Assert.False(result.AlreadyCheckedIn);
        await h.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Correctly_signed_qr_is_refused_until_the_runner_activates_the_ticket(bool claimed)
    {
        var h = new Harness();
        if (claimed)
        {
            h.Registration.RequireTicketClaim(h.Registration.Email);
            h.Registration.ClaimTicket(Guid.NewGuid(), DateTime.UtcNow);
        }
        var qr = JsonSerializer.Serialize(TicketQr.Payload(h.Registration, h.Distance));

        var scan = await Assert.ThrowsAsync<DomainException>(() =>
            h.CheckIn.Handle(new(h.Race.Id, null, qr), default));
        Assert.Equal("TICKET_NOT_ACTIVATED", scan.Code);
        var preview = await Assert.ThrowsAsync<DomainException>(() => h.Preview.Handle(new(h.Race.Id, null, qr), default));
        Assert.Equal("TICKET_NOT_ACTIVATED", preview.Code);
        Assert.Null(h.Registration.CheckedInAtUtc);

        h.Registration.ActivateTicket(h.Registration.RunnerUserId!.Value, DateTime.UtcNow);
        Assert.Equal(h.Registration.Id, (await h.CheckIn.Handle(new(h.Race.Id, null, qr), default)).RegistrationId);
    }

    [Fact]
    public async Task Bib_lookup_still_checks_in_a_runner_without_an_activated_ticket()
    {
        var h = new Harness();
        await h.CheckIn.Handle(new(h.Race.Id, "21K0001", null), default);
        Assert.NotNull(h.Registration.CheckedInAtUtc);
        Assert.Null(h.Registration.TicketActivatedAtUtc);
    }

    [Fact]
    public async Task Only_the_ticket_holder_activates_and_repeat_keeps_the_first_time()
    {
        var h = new Harness();
        var sender = Substitute.For<MediatR.ISender>();
        var handler = new ActivateTicketCommandHandler(h.Events, h.Registrations, h.Current, h.UnitOfWork, sender);

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new(h.Registration.Id), default)); // organizer
        Assert.Null(h.Registration.TicketActivatedAtUtc);

        h.Current.UserId.Returns(h.Registration.UserId);
        await handler.Handle(new(h.Registration.Id), default);
        var first = h.Registration.TicketActivatedAtUtc;
        Assert.NotNull(first);
        await handler.Handle(new(h.Registration.Id), default);
        Assert.Equal(first, h.Registration.TicketActivatedAtUtc);
        await h.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Cancelled_event_blocks_activation()
    {
        var h = new Harness();
        typeof(RaceEvent).GetProperty(nameof(RaceEvent.Status))!.SetValue(h.Race, RaceEventStatus.Cancelled);
        h.Current.UserId.Returns(h.Registration.UserId);
        var handler = new ActivateTicketCommandHandler(h.Events, h.Registrations, h.Current, h.UnitOfWork,
            Substitute.For<MediatR.ISender>());
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new(h.Registration.Id), default));
        Assert.Null(h.Registration.TicketActivatedAtUtc);
    }

    [Theory]
    [InlineData(RegistrationStatus.PendingPayment)]
    [InlineData(RegistrationStatus.PendingApproval)]
    [InlineData(RegistrationStatus.Cancelled)]
    public void Unapproved_ticket_cannot_be_activated(RegistrationStatus status)
    {
        var h = new Harness(status);
        Assert.False(h.Registration.CanActivateTicket);
        Assert.Throws<DomainException>(() => h.Registration.ActivateTicket(h.Registration.UserId, DateTime.UtcNow));
    }

    [Fact]
    public void Group_ticket_is_activated_by_its_recipient_and_reissue_requires_a_new_activation()
    {
        var h = new Harness();
        var reg = h.Registration;
        var now = DateTime.UtcNow;
        reg.RequireTicketClaim(reg.Email);
        Assert.False(reg.CanActivateTicket);
        Assert.Throws<DomainException>(() => reg.ActivateTicket(reg.UserId, now)); // buyer
        var runner = Guid.NewGuid();
        reg.ClaimTicket(runner, now);
        Assert.False(RegistrationDtoMapper.ToDto(reg, h.Race, h.Distance, groupSummary: true).CanActivateTicket);
        Assert.True(reg.ActivateTicket(runner, now));

        reg.SuspendTicket(h.OrganizerId, "Đối chiếu", now);
        reg.ReissueTicket(h.OrganizerId, "new@raceday.vn", "Sai người", now, now.AddHours(1));
        Assert.Null(reg.TicketActivatedAtUtc);
    }

    [Fact]
    public async Task Group_leader_sees_a_proxy_bib_but_cannot_check_that_runner_in_with_a_qr()
    {
        var h = new Harness();
        var reg = h.Registration;
        reg.ActivateTicket(reg.UserId, DateTime.UtcNow); // legacy ticket: activated before proxies lost their QR
        typeof(EventRegistration).GetProperty(nameof(EventRegistration.IsProxy))!.SetValue(reg, true);

        var ticket = RegistrationDtoMapper.ToDto(reg, h.Race, h.Distance);
        Assert.Equal("21K0001", ticket.BibNumber);
        Assert.Null(ticket.QrPayload);
        Assert.False(ticket.CanActivateTicket);
        Assert.Throws<DomainException>(() => reg.ActivateTicket(reg.UserId, DateTime.UtcNow));

        var qr = JsonSerializer.Serialize(TicketQr.Payload(reg, h.Distance));
        await Assert.ThrowsAsync<DomainException>(() => h.CheckIn.Handle(new(h.Race.Id, null, qr), default));
        Assert.Null(reg.CheckedInAtUtc);

        await h.CheckIn.Handle(new(h.Race.Id, "21K0001", null), default); // staff looks the runner up
        Assert.NotNull(reg.CheckedInAtUtc);
    }

    public static TheoryData<string> BadTicketQrs => new()
    {
        "unsigned",
        "wrong-sig",
        "other-bib",
        "other-user",
    };

    [Theory]
    [MemberData(nameof(BadTicketQrs))]
    [Trait("Feature", "MF-06")]
    public async Task Unsigned_Or_Tampered_Ticket_Qr_Is_Rejected(string variant)
    {
        var h = new Harness();
        var bib = h.Registration.BibNumber!;
        h.Registrations.GetByEventAndBibAsync(h.Race.Id, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(h.Registration);
        var sig = TicketQr.Sign(h.Race.Id, bib, h.Registration.UserId);
        object payload = variant switch
        {
            "unsigned" => new { user_id = h.Registration.UserId, bib, event_id = h.Race.Id },
            "wrong-sig" => new { user_id = h.Registration.UserId, bib, event_id = h.Race.Id, sig = new string('0', sig.Length) },
            "other-bib" => new { user_id = h.Registration.UserId, bib = bib + "9", event_id = h.Race.Id, sig },
            _ => new { user_id = Guid.NewGuid(), bib, event_id = h.Race.Id, sig },
        };

        var error = await Assert.ThrowsAsync<DomainException>(() => h.CheckIn.Handle(
            new CheckInRegistrationCommand(h.Race.Id, null, JsonSerializer.Serialize(payload)), CancellationToken.None));

        Assert.Equal(CheckInRegistrationCommandHandler.InvalidTicketQr, error.Message);
        Assert.Null(h.Registration.CheckedInAtUtc);
    }

    [Fact]
    [Trait("Feature", "MF-06")]
    public async Task Signed_Qr_Whose_Bib_Now_Belongs_To_Another_Runner_Is_Rejected()
    {
        var h = new Harness();
        var bib = h.Registration.BibNumber!;
        var other = h.CreateRegistration();
        other.Confirm(bib);
        h.Registrations.GetByEventAndBibAsync(h.Race.Id, bib, Arg.Any<CancellationToken>()).Returns(other);
        var qr = JsonSerializer.Serialize(TicketQr.Payload(h.Registration, h.Distance));

        await Assert.ThrowsAsync<DomainException>(() =>
            h.CheckIn.Handle(new CheckInRegistrationCommand(h.Race.Id, null, qr), CancellationToken.None));
        Assert.Null(other.CheckedInAtUtc);
    }

    [Fact]
    [Trait("Feature", "MF-06")]
    public async Task Staff_checks_in_by_id_number_ignoring_spaces_and_dots()
    {
        var h = new Harness();
        h.Registrations.ListByEventAndIdNumberAsync(h.Race.Id, "079123456789", Arg.Any<CancellationToken>())
            .Returns([h.Registration]);

        var result = await h.CheckIn.Handle(
            new CheckInRegistrationCommand(h.Race.Id, null, null, " 079 123.456-789 "), CancellationToken.None);

        Assert.Equal(h.Registration.Id, result.RegistrationId);
        Assert.False(result.AlreadyCheckedIn);
        await h.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    [Trait("Feature", "MF-06")]
    public async Task Id_number_check_in_refuses_to_guess_between_two_confirmed_registrations()
    {
        var h = new Harness();
        var other = h.CreateRegistration();
        other.MarkPaidPendingApproval();
        other.Confirm("21K0002");
        h.Registrations.ListByEventAndIdNumberAsync(h.Race.Id, "079123456789", Arg.Any<CancellationToken>())
            .Returns([h.Registration, other]);

        var error = await Assert.ThrowsAsync<DomainException>(() => h.CheckIn.Handle(
            new CheckInRegistrationCommand(h.Race.Id, null, null, "079123456789"), CancellationToken.None));

        Assert.Contains("BIB hoặc QR", error.Message);
        await h.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("0791234567890123456789012345678")]
    [Trait("Feature", "MF-06")]
    public async Task Id_number_check_in_rejects_unknown_or_malformed_numbers(string idNumber)
    {
        var h = new Harness();
        h.Registrations.ListByEventAndIdNumberAsync(h.Race.Id, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<EventRegistration>());

        await Assert.ThrowsAsync<DomainException>(() => h.CheckIn.Handle(
            new CheckInRegistrationCommand(h.Race.Id, null, null, idNumber), CancellationToken.None));
        await Assert.ThrowsAsync<DomainException>(() => h.CheckIn.Handle(
            new CheckInRegistrationCommand(h.Race.Id, null, null, "079999999999"), CancellationToken.None));
        Assert.Null(h.Registration.CheckedInAtUtc);
    }

    private static DateTime VietnamNow(double addHours = 0)
        => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, RaceLocalTime.Zone).AddHours(addHours);

    /// <summary>Staff (not organizer) actor with the kit window shifted so "now" is outside it.</summary>
    private static Harness StaffOutsideWindow(out Guid staffId)
    {
        var h = new Harness();
        staffId = Guid.NewGuid();
        h.Current.UserId.Returns(staffId);
        h.Staff.ExistsActiveStaffUserAsync(h.Race.Id, staffId, Arg.Any<CancellationToken>()).Returns(true);
        h.Race.SetKitPickup(VietnamNow(2), VietnamNow(5), "Nhà văn hoá Thanh Niên");
        return h;
    }

    [Fact]
    [Trait("Feature", "MF-06")]
    public async Task Staff_cannot_check_in_outside_the_window_even_with_a_reason()
    {
        var h = StaffOutsideWindow(out var staffId);

        var error = await Assert.ThrowsAsync<DomainException>(() => h.CheckIn.Handle(
            new CheckInRegistrationCommand(h.Race.Id, "21K0001", null), CancellationToken.None));
        Assert.Equal(KitPickupPolicy.OutsideWindowCode, error.Code);
        Assert.Null(h.Registration.CheckedInAtUtc);

        var retry = await Assert.ThrowsAsync<DomainException>(() => h.CheckIn.Handle(new CheckInRegistrationCommand(
            h.Race.Id, "21K0001", null, OutsideWindowReason: "VĐV ở xa, BTC đồng ý"), CancellationToken.None));
        Assert.Equal(KitPickupPolicy.OutsideWindowCode, retry.Code);
        Assert.Null(h.Registration.CheckedInByUserId);
        h.Registrations.DidNotReceive().Update(Arg.Any<EventRegistration>());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [Trait("Feature", "MF-06")]
    public async Task Organizer_and_admin_cannot_check_in_before_opening_or_after_closing(bool admin, bool afterClosing)
    {
        var h = new Harness();
        h.Current.IsAdmin.Returns(admin);
        h.Race.SetKitPickup(VietnamNow(afterClosing ? -5 : 2), VietnamNow(afterClosing ? -2 : 5), null);
        var error = await Assert.ThrowsAsync<DomainException>(() => h.CheckIn.Handle(
            new CheckInRegistrationCommand(h.Race.Id, "21K0001", null, OutsideWindowReason: "BTC cho phép"), default));
        Assert.Equal(KitPickupPolicy.OutsideWindowCode, error.Code);
        Assert.Null(h.Registration.CheckedInAtUtc);
        await h.UnitOfWork.DidNotReceive().SaveChangesAsync(default);
    }

    [Fact]
    [Trait("Feature", "MF-06")]
    public async Task Inside_window_proxy_pickup_is_recorded_and_audited_without_the_full_id()
    {
        var h = new Harness();
        var staffId = Guid.NewGuid();
        h.Current.UserId.Returns(staffId);
        h.Staff.ExistsActiveStaffUserAsync(h.Race.Id, staffId, Arg.Any<CancellationToken>()).Returns(true);
        h.Race.SetKitPickup(VietnamNow(-1), VietnamNow(1), null);
        var bus = Substitute.For<IEventBus>();
        var handler = new CheckInRegistrationCommandHandler(h.Events, h.Registrations, h.Staff, h.Current, h.UnitOfWork, bus);

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new CheckInRegistrationCommand(
            h.Race.Id, "21K0001", null, ProxyName: "Nguyễn Văn Nhận"), CancellationToken.None));
        var result = await handler.Handle(new CheckInRegistrationCommand(
            h.Race.Id, "21K0001", null, ProxyName: " Nguyễn Văn Nhận ", ProxyIdNumber: "079 123 456 789"), CancellationToken.None);

        Assert.False(result.OutsideWindow);
        Assert.Equal("Nguyễn Văn Nhận", result.ProxyName);
        Assert.Equal("6789", result.ProxyIdNumberLast4);
        Assert.Equal("079123456789", h.Registration.KitProxyIdNumber);
        await bus.Received(1).PublishAsync(
            Arg.Is<RaceDay.Modules.Event.Contracts.Events.KitCollectedIntegrationEvent>(e =>
                e.RegistrationId == h.Registration.Id && e.ProxyIdNumberLast4 == "6789" && !e.OutsideWindow),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    [Trait("Feature", "MF-06")]
    public async Task Offline_scan_keeps_its_capture_time_within_24_hours()
    {
        var h = new Harness();
        var captured = DateTime.UtcNow.AddHours(-3);
        h.Race.SetKitPickup(VietnamNow(-4), VietnamNow(-2), null);

        await h.CheckIn.Handle(new CheckInRegistrationCommand(h.Race.Id, "21K0001", null, CapturedAtUtc: captured),
            CancellationToken.None);
        Assert.Equal(captured, h.Registration.CheckedInAtUtc);

        var old = new Harness();
        old.Race.SetKitPickup(VietnamNow(-1), VietnamNow(1), null);
        var error = await Assert.ThrowsAsync<DomainException>(() => old.CheckIn.Handle(
            new CheckInRegistrationCommand(old.Race.Id, "21K0001", null, CapturedAtUtc: DateTime.UtcNow.AddDays(-3)), default));
        Assert.Equal("CHECK_IN_CAPTURE_INVALID", error.Code);
        Assert.Null(old.Registration.CheckedInAtUtc);
    }

    [Fact]
    public async Task Offline_scan_outside_the_window_is_rejected_even_when_syncing_inside_the_window()
    {
        var h = new Harness();
        h.Race.SetKitPickup(VietnamNow(-1), VietnamNow(1), null);
        var error = await Assert.ThrowsAsync<DomainException>(() => h.CheckIn.Handle(new(
            h.Race.Id, "21K0001", null, CapturedAtUtc: DateTime.UtcNow.AddHours(-2),
            OutsideWindowReason: "Phát kit lúc mất mạng, đồng bộ sau"), default));
        Assert.Equal(KitPickupPolicy.OutsideWindowCode, error.Code);
        Assert.Null(h.Registration.CheckedInAtUtc);
    }

    [Fact]
    public async Task Offline_scan_with_a_future_timestamp_is_rejected()
    {
        var h = new Harness();
        var error = await Assert.ThrowsAsync<DomainException>(() => h.CheckIn.Handle(new(
            h.Race.Id, "21K0001", null, CapturedAtUtc: DateTime.UtcNow.AddMinutes(5)), default));
        Assert.Equal("CHECK_IN_CAPTURE_INVALID", error.Code);
        Assert.Null(h.Registration.CheckedInAtUtc);
    }

    [Theory]
    [InlineData("staff", false)]
    [InlineData("organizer", false)]
    [InlineData("admin", false)]
    [InlineData("staff", true)]
    [InlineData("organizer", true)]
    [InlineData("admin", true)]
    public async Task Kit_handover_outside_the_window_is_blocked_for_every_role(string role, bool afterClosing)
    {
        var h = new Harness();
        if (role == "staff")
        {
            var id = Guid.NewGuid();
            h.Current.UserId.Returns(id);
            h.Staff.ExistsActiveStaffUserAsync(h.Race.Id, id, default).Returns(true);
        }
        h.Current.IsAdmin.Returns(role == "admin");
        h.Registration.CheckIn(h.OrganizerId);
        h.Race.SetKitPickup(VietnamNow(afterClosing ? -5 : 2), VietnamNow(afterClosing ? -2 : 5), null);
        var storage = Substitute.For<IKitPhotoStorage>();
        var handler = new ConfirmKitCollectedCommandHandler(h.Events, h.Registrations, h.Staff, h.Current,
            h.UnitOfWork, photoStorage: storage);
        var error = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new(
            h.Race.Id, h.Registration.Id, new(null, null, "BTC cho phép")), default));
        Assert.Equal(KitPickupPolicy.OutsideWindowCode, error.Code);
        Assert.Null(h.Registration.KitCollectedAtUtc);
        await storage.DidNotReceive().SaveAsync(Arg.Any<Guid>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>());
        await h.UnitOfWork.DidNotReceive().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Kit_handover_inside_the_window_requires_check_in_and_remains_idempotent_after_closing()
    {
        var h = new Harness();
        h.Race.SetKitPickup(VietnamNow(-1), VietnamNow(1), null);
        var handler = new ConfirmKitCollectedCommandHandler(h.Events, h.Registrations, h.Staff, h.Current, h.UnitOfWork);
        var command = new ConfirmKitCollectedCommand(h.Race.Id, h.Registration.Id);
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, default));
        h.Registration.CheckIn(h.OrganizerId);
        var result = await handler.Handle(command, default);
        Assert.False(result.AlreadyConfirmed);
        h.Race.SetKitPickup(VietnamNow(-5), VietnamNow(-2), null);
        var replay = await handler.Handle(command, default);
        Assert.True(replay.AlreadyConfirmed);
        Assert.Equal(result.KitCollectedAtUtc, replay.KitCollectedAtUtc);
    }

    [Fact]
    public void Default_kit_window_is_three_hours_before_the_earliest_start_until_the_start()
    {
        var race = RaceEvent.CreateDraft(Guid.NewGuid(), "Kit", "Đà Nẵng", new DateOnly(2026, 12, 14),
            new GeoPoint(16.05, 108.2), OrganizerInfo.Create("BTC", "org@raceday.vn", "0901234567"), 10);
        Assert.Null(KitPickupPolicy.Resolve(race).OpensAtUtc); // no start time: nothing enforced

        var tenK = EventDistance.Create(race.Id, "10K", 10, 10, 100_000, type: "10K");
        var half = EventDistance.Create(race.Id, "21K", 21, 10, 100_000, type: "21K");
        race.ReplaceDistances([tenK, half]);
        typeof(EventDistance).GetProperty(nameof(EventDistance.StartAt))!.SetValue(tenK, new TimeOnly(5, 30));
        typeof(EventDistance).GetProperty(nameof(EventDistance.StartAt))!.SetValue(half, new TimeOnly(4, 45));

        var window = KitPickupPolicy.Resolve(race);
        Assert.True(window.IsDefault);
        // 04:45 Vietnam = 21:45 UTC the day before.
        Assert.Equal(new DateTime(2026, 12, 13, 18, 45, 0, DateTimeKind.Utc), window.OpensAtUtc);
        Assert.Equal(new DateTime(2026, 12, 13, 21, 45, 0, DateTimeKind.Utc), window.ClosesAtUtc);

        race.SetKitPickup(new DateTime(2026, 12, 13, 8, 0, 0), new DateTime(2026, 12, 13, 20, 0, 0), " Công viên 23/9 ");
        window = KitPickupPolicy.Resolve(race);
        Assert.False(window.IsDefault);
        Assert.Equal(new DateTime(2026, 12, 13, 1, 0, 0, DateTimeKind.Utc), window.OpensAtUtc);
        Assert.Equal("Công viên 23/9", window.Location);

        Assert.Throws<DomainException>(() => race.SetKitPickup(new DateTime(2026, 12, 13, 8, 0, 0), null, null));
        Assert.Throws<DomainException>(() => race.SetKitPickup(new DateTime(2026, 12, 13, 9, 0, 0), new DateTime(2026, 12, 13, 8, 0, 0), null));
    }

    [Fact]
    public async Task Kit_support_resolves_once_and_keeps_original_kit_evidence()
    {
        var h = new Harness();
        var now = DateTime.UtcNow;
        h.Registration.CheckIn(h.OrganizerId);
        h.Registration.ConfirmKitCollected(h.OrganizerId, now);
        var originalPhoto = Guid.NewGuid();
        h.Registration.AttachKitPhoto(originalPhoto, now.AddDays(30));
        h.Registration.ReportKitNotReceived(h.Registration.RunnerUserId!.Value, "Thiếu áo", now);
        var handler = new ResolveKitSupportCommandHandler(h.Events, h.Registrations, h.Staff,
            h.Current, h.UnitOfWork, Substitute.For<IKitPhotoStorage>());
        var result = await handler.Handle(new(h.Race.Id, h.Registration.Id, "verified", "Đã đối chiếu tại quầy"), default);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(h.OrganizerId, result.ResolvedByUserId);
        Assert.Equal("Organizer", result.ResolvedByName);
        Assert.Equal(now, h.Registration.KitCollectedAtUtc);
        Assert.Equal(originalPhoto, h.Registration.KitPhotoKey);
        Assert.Equal(result, RegistrationDtoMapper.ToDto(h.Registration).KitSupport);
        Assert.Null(RegistrationDtoMapper.ToDto(h.Registration, groupSummary: true).KitSupport);
        var duplicate = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new(h.Race.Id, h.Registration.Id, "other", "Overwrite"), default));
        Assert.Equal("KIT_SUPPORT_RESOLVED", duplicate.Code);
        await h.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("supplemented", null)]
    [InlineData("other", " ")]
    [InlineData("invalid", "note")]
    public void Kit_support_rejects_incomplete_resolution(string outcome, string? note)
    {
        var h = new Harness();
        var now = DateTime.UtcNow;
        Assert.Throws<DomainException>(() => h.Registration.ResolveKitSupport(h.OrganizerId, outcome, note, now));
        h.Registration.CheckIn(h.OrganizerId);
        h.Registration.ConfirmKitCollected(h.OrganizerId, now);
        h.Registration.ReportKitNotReceived(h.Registration.RunnerUserId!.Value, null, now);
        Assert.Throws<DomainException>(() => h.Registration.ResolveKitSupport(h.OrganizerId, outcome, note, now));
        Assert.Null(h.Registration.KitSupportResolvedAtUtc);
    }

    [Theory]
    [InlineData(EventStaffRole.RaceStaff, true)]
    [InlineData(EventStaffRole.Photographer, false)]
    public async Task Kit_support_only_allows_assigned_race_staff(EventStaffRole role, bool allowed)
    {
        var h = new Harness();
        var id = Guid.NewGuid();
        var member = TestStaff.Member(h.Race.Id, role, "Staff", "staff@test.vn");
        member.LinkUser(id);
        h.Current.UserId.Returns(id);
        h.Staff.ListActiveByUserIdAsync(id, Arg.Any<CancellationToken>()).Returns([member]);
        h.Registrations.ListByEventAsync(h.Race.Id, default).Returns([h.Registration]);
        var query = new ListKitSupportQueryHandler(h.Events, h.Registrations, h.Staff, h.Current);
        if (allowed) Assert.Empty(await query.Handle(new(h.Race.Id), default));
        else await Assert.ThrowsAsync<DomainException>(() => query.Handle(new(h.Race.Id), default));
    }

    [Fact]
    public async Task Kit_support_supplement_saves_separate_photo_and_authorizes_its_reader()
    {
        var h = new Harness();
        h.Race.SetKitPickup(VietnamNow(-1), VietnamNow(1), null);
        var now = DateTime.UtcNow;
        h.Registration.CheckIn(h.OrganizerId);
        h.Registration.ConfirmKitCollected(h.OrganizerId, now);
        var originalKey = Guid.NewGuid();
        h.Registration.AttachKitPhoto(originalKey, now.AddDays(30));
        h.Registration.ReportKitNotReceived(h.Registration.RunnerUserId!.Value, "Thiếu áo", now);
        var storage = Substitute.For<IKitPhotoStorage>();
        var handler = new ResolveKitSupportCommandHandler(h.Events, h.Registrations, h.Staff, h.Current, h.UnitOfWork, storage);
        var bytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAIAAAD91JpzAAAAEElEQVR4nGP8zwACTGCSAQANHQEDgslx/wAAAABJRU5ErkJggg==");
        var upload = new KitPhotoUpload(Guid.NewGuid(), bytes);
        var result = await handler.Handle(new(h.Race.Id, h.Registration.Id, "supplemented", "Đã trao áo", upload), default);
        Assert.True(result.HasResolutionPhoto);
        Assert.Equal(originalKey, h.Registration.KitPhotoKey);
        Assert.Equal(upload.Key, h.Registration.KitSupportPhotoKey);
        await storage.Received(1).SaveAsync(upload.Key, bytes, Arg.Any<CancellationToken>());
        storage.ReadAsync(upload.Key, Arg.Any<CancellationToken>()).Returns(bytes);
        var reader = new GetKitPhotoQueryHandler(h.Registrations, h.Events, h.Staff, h.Current, storage);
        h.Current.UserId.Returns(h.Registration.RunnerUserId);
        Assert.Equal(bytes, (await reader.Handle(new(h.Registration.Id, Resolution: true), default))!.Bytes);
        h.Current.UserId.Returns(Guid.NewGuid());
        Assert.Null(await reader.Handle(new(h.Registration.Id, Resolution: true), default));
    }

    private sealed class Harness
    {
        public Guid OrganizerId { get; } = Guid.NewGuid();
        public RaceEvent Race { get; }
        public EventDistance Distance { get; }
        public EventRegistration Registration { get; }
        public IRaceEventRepository Events { get; } = Substitute.For<IRaceEventRepository>();
        public IEventRegistrationRepository Registrations { get; } = Substitute.For<IEventRegistrationRepository>();
        public IEventStaffMemberRepository Staff { get; } = Substitute.For<IEventStaffMemberRepository>();
        public ICurrentUserAccessor Current { get; } = Substitute.For<ICurrentUserAccessor>();
        public IEventUnitOfWork UnitOfWork { get; } = Substitute.For<IEventUnitOfWork>();
        public CheckInRegistrationCommandHandler CheckIn { get; }
        public PreviewCheckInQueryHandler Preview => new(Events, Registrations, Staff, Current);
        public ApproveRegistrationCommandHandler Approve { get; }

        public Harness(RegistrationStatus status = RegistrationStatus.Confirmed)
        {
            Race = RaceEvent.CreateDraft(OrganizerId, "Race-Day Test", "Da Nang", new DateOnly(2026, 12, 14),
                new GeoPoint(16.05, 108.2), OrganizerInfo.Create("Organizer", "org@raceday.vn", "0901234567"), 10);
            Distance = EventDistance.Create(Race.Id, "Half Marathon", 21, 10, 500_000, type: "21K");
            Distance.SetBibConfig("21K", 1, 10);
            Race.ReplaceDistances([Distance]);
            Registration = CreateRegistration();
            if (status == RegistrationStatus.Cancelled)
                Registration.CancelUnpaid();
            else if (status != RegistrationStatus.PendingPayment)
            {
                Registration.MarkPaidPendingApproval();
                if (status == RegistrationStatus.Rejected)
                    Registration.Reject("Missing document");
                else if (status is RegistrationStatus.Confirmed or RegistrationStatus.Finished)
                {
                    Registration.Confirm("21K0001");
                    if (status == RegistrationStatus.Finished)
                        Registration.Finish(DateTime.UtcNow, 3600);
                }
            }

            Current.UserId.Returns(OrganizerId);
            Events.GetByIdWithDetailsAsync(Race.Id, Arg.Any<CancellationToken>()).Returns(Race);
            Registrations.GetByIdAsync(Registration.Id, Arg.Any<CancellationToken>()).Returns(Registration);
            Registrations.GetByEventAndBibAsync(Race.Id, "21K0001", Arg.Any<CancellationToken>()).Returns(Registration);
            CheckIn = new CheckInRegistrationCommandHandler(Events, Registrations, Staff, Current, UnitOfWork);
            Approve = new ApproveRegistrationCommandHandler(Events, Registrations, Current, UnitOfWork,
                Substitute.For<IEventBus>(), Substitute.For<IEmailSender>(), NullLogger<ApproveRegistrationCommandHandler>.Instance);
        }

        public EventRegistration CreateRegistration(Guid? groupId = null, bool isProxy = false) => EventRegistration.Create(
            Race.Id, Distance.Id, Guid.NewGuid(), "Runner", "runner@raceday.vn", "0901234567",
            null, null, "079123456789", null, null, null, null, null, null, null, null, "[]", null, null, true, groupId, isProxy);
    }
}
