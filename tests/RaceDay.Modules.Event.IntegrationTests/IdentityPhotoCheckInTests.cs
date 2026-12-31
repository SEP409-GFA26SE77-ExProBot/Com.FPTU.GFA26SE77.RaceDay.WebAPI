using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.IntegrationTests;

/// <summary>Staff đối chiếu runner với ảnh giấy tờ: ai xem được, xem khi nào và khung đối chiếu hiện gì.</summary>
public sealed class IdentityPhotoCheckInTests
{
    private const string RunnerEmail = "runner@test.vn";
    private const string RunnerName = "Nguyễn Văn Mẫu";
    private const string RunnerId = "079098001234";
    private static readonly IdentityCardFields Card = new(RunnerId, RunnerName, new DateOnly(1998, 2, 5), Gender.Male);

    [Theory]
    [InlineData("staff")]
    [InlineData("organizer")]
    [InlineData("admin")]
    public async Task Photo_opens_inside_the_check_in_window_and_every_view_is_audited(string viewer)
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var (runner, ticket) = await AddTicketAsync(h);
        await SetWindowAsync(h, -1, 1);
        await SignInAsync(h, viewer);

        var photo = await h.OpenPhotoAsync(ticket.Id);
        await h.OpenPhotoAsync(ticket.Id);

        Assert.Equal(RegistrationHarness.PhotoBytes, photo);
        await h.Bus.Received(2).PublishAsync(Arg.Is<AuditRecordIntegrationEvent>(e =>
            e.Action == EventAudit.IdentityPhotoViewed && e.ActorUserId == h.CurrentUser.UserId
            && e.ResourceId == ticket.Id.ToString() && e.PayloadJson.Contains(viewer)
            && e.PayloadJson.Contains(runner.Id.ToString())), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("stranger")]
    [InlineData("runner")]
    [InlineData("photographer")]
    [InlineData("other-event")]
    [InlineData("signed-out")]
    public async Task Photo_stays_closed_for_everyone_else(string viewer)
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var (runner, ticket) = await AddTicketAsync(h);
        await SetWindowAsync(h, -1, 1);
        if (viewer == "runner") h.CurrentUser.UserId.Returns(runner.Id);
        else await SignInAsync(h, viewer);

        Assert.Null(await h.OpenPhotoAsync(ticket.Id));
        await h.Bus.DidNotReceiveWithAnyArgs().PublishAsync<AuditRecordIntegrationEvent>(default!, default);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(-3, -2)]
    public async Task Photo_is_closed_outside_the_window_of_the_distance_for_the_organizer_too(int opens, int closes)
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var (_, ticket) = await AddTicketAsync(h);
        await SetWindowAsync(h, opens, closes);
        await SignInAsync(h, "organizer");

        var error = await Assert.ThrowsAsync<DomainException>(() => h.OpenPhotoAsync(ticket.Id));

        Assert.Equal(RegistrationIdentity.PhotoClosedCode, error.Code);
        await h.Bus.DidNotReceiveWithAnyArgs().PublishAsync<AuditRecordIntegrationEvent>(default!, default);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task Distance_without_a_start_time_opens_the_photo_on_race_day_only(int daysFromToday, bool open)
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var (_, ticket) = await AddTicketAsync(h);
        (await DistanceAsync(h)).KeepStartDate(RaceLocalTime.Today(DateTime.UtcNow).AddDays(daysFromToday));
        await h.Db.SaveChangesAsync();
        await SignInAsync(h, "staff");

        if (open) Assert.NotNull(await h.OpenPhotoAsync(ticket.Id));
        else await Assert.ThrowsAsync<DomainException>(() => h.OpenPhotoAsync(ticket.Id));
    }

    [Fact]
    public async Task Started_distance_and_unconfirmed_ticket_close_the_photo()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var (_, ticket) = await AddTicketAsync(h, confirmed: false);
        await SetWindowAsync(h, -1, 1);
        await SignInAsync(h, "staff");
        Assert.Equal(RegistrationIdentity.PhotoClosedCode,
            (await Assert.ThrowsAsync<DomainException>(() => h.OpenPhotoAsync(ticket.Id))).Code);

        await h.PayAsync(ticket.Id);
        Assert.NotNull(await h.OpenPhotoAsync(ticket.Id));
        (await DistanceAsync(h)).MarkStarted(DateTime.UtcNow.AddMinutes(-1));
        await h.Db.SaveChangesAsync();
        Assert.Equal("DISTANCE_STARTED",
            (await Assert.ThrowsAsync<DomainException>(() => h.OpenPhotoAsync(ticket.Id))).Code);
    }

    [Fact]
    public async Task Old_proxy_ticket_never_shows_the_leaders_photo()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var leader = await h.SignInOwnerAsync();
        var group = RegistrationGroup.Create(h.Race.Id, leader.Id, 2);
        var old = EventRegistration.Create(h.Race.Id, h.DistanceId, leader.Id, "Người Chạy Hộ", "old@test.vn", "0900000000",
            null, null, "079000000077", null, null, null, null, null, null, null, null, "[]", null, null, true,
            group.Id, isProxy: true);
        old.ReserveSlotHold(DateTime.UtcNow.AddMinutes(15));
        h.Db.AddRange(group, old);
        await h.Db.SaveChangesAsync();
        await h.PayAsync(old.Id);
        await SetWindowAsync(h, -1, 1);
        await SignInAsync(h, "staff");

        var preview = await h.PreviewAsync((await h.LoadAsync(old.Id)).BibNumber!);

        Assert.False(preview.HasIdentityPhoto);
        Assert.Null(await h.OpenPhotoAsync(old.Id));
    }

    [Fact]
    public async Task Staff_must_be_checked_in_before_opening_the_photo()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var (_, ticket) = await AddTicketAsync(h);
        await SignInAsync(h, "staff");
        var duty = Substitute.For<IStaffDutyQuery>();
        var behavior = new StaffDutyBehavior<GetRegistrationIdentityPhotoQuery, byte[]?>(duty, h.CurrentUser,
            new Infrastructure.Repositories.RaceEventRepository(h.Db), h.Registrations);
        var request = new GetRegistrationIdentityPhotoQuery(ticket.Id);

        var error = await Assert.ThrowsAsync<DomainException>(() => behavior.Handle(request, () => Task.FromResult<byte[]?>([1]), default));
        Assert.Equal("STAFF_CHECK_IN_REQUIRED", error.Code);

        duty.GetCheckedInAtAsync(h.Race.Id, h.CurrentUser.UserId!.Value, default).Returns(DateTimeOffset.UtcNow);
        Assert.NotNull(await behavior.Handle(request, () => Task.FromResult<byte[]?>([1]), default));
    }

    [Fact]
    public async Task Preview_says_the_ticket_matches_the_card()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var (_, ticket) = await AddTicketAsync(h, Card with { FullName = "NGUYỄN  VĂN MẪU".Normalize(System.Text.NormalizationForm.FormD) });
        await SignInAsync(h, "staff");

        var preview = await h.PreviewAsync(await BibAsync(h, ticket.Id));

        Assert.Equal((new DateOnly(1998, 2, 5), "Male"), (preview.DateOfBirth, preview.Gender));
        Assert.Equal((true, "cccd", false, true),
            (preview.HasIdentityPhoto, preview.IdentityDocumentType, preview.IsGuardianDocument, preview.IdentityQrRead));
        Assert.Empty(preview.IdentityMismatches!);
        Assert.False((await h.LoadAsync(ticket.Id)).CheckedInAtUtc.HasValue);
    }

    [Fact]
    public async Task Preview_names_every_field_that_differs_from_the_card()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var (_, ticket) = await AddTicketAsync(h, new IdentityCardFields("079098009999", "Trần Văn Khác", new DateOnly(1998, 2, 6), Gender.Female));
        await SignInAsync(h, "staff");

        var preview = await h.PreviewAsync(await BibAsync(h, ticket.Id));

        Assert.Equal([ProfileFields.FullName, ProfileFields.DateOfBirth, ProfileFields.Gender, ProfileFields.IdNumber],
            preview.IdentityMismatches);
    }

    [Theory]
    [InlineData("cccd", false)]
    [InlineData("passport", false)]
    [InlineData("cccd", true)]
    public async Task Preview_without_a_readable_qr_asks_staff_to_look_at_the_photo(string documentType, bool guardian)
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var (_, ticket) = await AddTicketAsync(h, card: null, documentType: documentType, guardian: guardian);
        await SignInAsync(h, "staff");

        var preview = await h.PreviewAsync(await BibAsync(h, ticket.Id));

        Assert.Equal((true, documentType, guardian, false),
            (preview.HasIdentityPhoto, preview.IdentityDocumentType, preview.IsGuardianDocument, preview.IdentityQrRead));
        Assert.Empty(preview.IdentityMismatches!);
    }

    private static async Task<(User Runner, EventRegistration Ticket)> AddTicketAsync(RegistrationHarness h,
        IdentityCardFields? card = null, string documentType = IdentityDocuments.CitizenId, bool guardian = false, bool confirmed = true)
    {
        var runner = await h.AddCompleteAccountAsync(RunnerEmail, RunnerName, RunnerId, "0901239456", Gender.Male,
            documentType, card, guardian);
        var reg = EventRegistration.Create(h.Race.Id, h.DistanceId, runner.Id, RunnerName, RunnerEmail, "0901239456",
            new DateOnly(1998, 2, 5), "Male", RunnerId, null, null, null, null, null, null, null, null, "[]", null, null, true);
        reg.ReserveSlotHold(DateTime.UtcNow.AddMinutes(15));
        h.Db.Add(reg);
        await h.Db.SaveChangesAsync();
        if (confirmed) await h.PayAsync(reg.Id);
        h.Bus.ClearReceivedCalls();
        return (runner, reg);
    }

    private static async Task<string> BibAsync(RegistrationHarness h, Guid registrationId)
        => (await h.LoadAsync(registrationId)).BibNumber!;

    private static async Task<Domain.Events.EventDistance> DistanceAsync(RegistrationHarness h)
        => (await new Infrastructure.Repositories.RaceEventRepository(h.Db).GetByIdWithDetailsAsync(h.Race.Id))!.Distances.First();

    private static async Task SetWindowAsync(RegistrationHarness h, int opensInHours, int closesInHours)
    {
        var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, RaceLocalTime.Zone);
        (await DistanceAsync(h)).SetCheckInWindow(now.AddHours(opensInHours), now.AddHours(closesInHours));
        await h.Db.SaveChangesAsync();
    }

    private static async Task SignInAsync(RegistrationHarness h, string viewer)
    {
        var userId = viewer == "organizer" ? h.Race.OrganizerUserId : Guid.NewGuid();
        if (viewer == "signed-out") h.CurrentUser.UserId.Returns((Guid?)null);
        else h.CurrentUser.UserId.Returns(userId);
        h.CurrentUser.IsAdmin.Returns(viewer == "admin");
        if (viewer is not ("staff" or "photographer" or "other-event")) return;

        var profile = OrganizerStaff.Create(h.Race.OrganizerUserId, $"{viewer}@test.vn",
            viewer == "photographer" ? EventStaffRole.Photographer : EventStaffRole.RaceStaff, "Nhân sự", null);
        profile.LinkUser(userId);
        profile.Activate(DateTime.UtcNow);
        var eventId = h.Race.Id;
        if (viewer == "other-event")
        {
            var other = Domain.Events.RaceEvent.CreateDraft(h.Race.OrganizerUserId, "Giải khác", "Huế",
                DateOnly.FromDateTime(DateTime.UtcNow.AddDays(40)), new Domain.Events.GeoPoint(16, 107),
                Domain.Events.OrganizerInfo.Create("BTC", "org@test.vn", "0900000000"), 10);
            h.Db.Add(other);
            eventId = other.Id;
        }
        h.Db.AddRange(profile, EventStaffMember.Assign(eventId, profile));
        await h.Db.SaveChangesAsync();
    }
}
