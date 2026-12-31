using Microsoft.EntityFrameworkCore;
using NSubstitute;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.IntegrationTests;

/// <summary>Hồ sơ đủ thông tin và có ảnh giấy tờ thì mới đăng ký giải và lấy QR check-in được.</summary>
public sealed class CompleteProfileRegistrationTests
{
    private const string Email = "runner@test.vn";
    private const string IdNumber = "079098001234";

    [Theory]
    [InlineData("fullName", "họ tên")]
    [InlineData("phone", "số điện thoại")]
    [InlineData("dateOfBirth", "ngày sinh")]
    [InlineData("gender", "giới tính")]
    [InlineData("idNumber", "số CCCD hoặc hộ chiếu")]
    [InlineData("identityPhoto", "ảnh CCCD hoặc hộ chiếu")]
    public async Task Any_missing_item_blocks_registration_and_the_check_in_qr(string missing, string label)
    {
        await using var h = await RegistrationHarness.CreateAsync();
        await h.OpenRegistrationAsync();
        var runner = await AddRunnerAsync(h, missing);
        var ticket = await AddTicketAsync(h, runner.Id);

        var register = await Assert.ThrowsAsync<DomainException>(() => h.RegisterAsync(Form(h)));
        var activate = await Assert.ThrowsAsync<DomainException>(() => h.ActivateAsync(ticket.Id));

        Assert.All([register, activate], e => Assert.Equal(ProfileCompletenessGuard.Code, e.Code));
        Assert.Equal($"Hồ sơ của bạn còn thiếu: {label}. Hãy hoàn thiện hồ sơ trước khi đăng ký giải.", register.Message);
        Assert.Equal($"Hồ sơ của bạn còn thiếu: {label}. Hãy hoàn thiện hồ sơ trước khi lấy mã QR check-in.", activate.Message);
        Assert.False((await h.LoadAsync(ticket.Id)).IsTicketActivated);
    }

    [Fact]
    public async Task Complete_profile_registers_and_gets_the_check_in_qr()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        await h.OpenRegistrationAsync();
        await AddRunnerAsync(h);

        var reg = await h.RegisterAsync(Form(h));
        await h.PayAsync(reg.Id);
        await h.ActivateAsync(reg.Id);

        Assert.True((await h.LoadAsync(reg.Id)).IsTicketActivated);
    }

    [Fact]
    public async Task Ticket_that_already_has_a_qr_keeps_it_when_the_photo_is_removed()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        await h.OpenRegistrationAsync();
        var runner = await AddRunnerAsync(h);
        var ticket = await AddTicketAsync(h, runner.Id);
        await h.ActivateAsync(ticket.Id);
        await h.Iam.IdentityPhotos.ExecuteDeleteAsync();
        h.Iam.ChangeTracker.Clear();

        await h.ActivateAsync(ticket.Id);

        Assert.True((await h.LoadAsync(ticket.Id)).IsTicketActivated);
    }

    [Fact]
    public async Task Registering_again_puts_the_new_profile_on_the_unpaid_order()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        await h.OpenRegistrationAsync();
        var runner = await AddRunnerAsync(h);
        var first = await h.RegisterAsync(Form(h));
        var price = (await h.LoadAsync(first.Id)).QuotedAmount;
        runner.UpdateProfile("Nguyễn Văn Đúng", "0901239456", new DateOnly(1998, 2, 6), Gender.Male, null, null, null, "079098005678");
        await h.Iam.SaveChangesAsync();

        var second = await h.RegisterAsync(Form(h) with
        {
            FullName = "Nguyễn Văn Đúng", DateOfBirth = new DateOnly(1998, 2, 6), Gender = "Male", IdNumber = "079098005678"
        });

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(("Nguyễn Văn Đúng", "079098005678"), (second.FullName, second.IdNumber));
        var saved = await h.LoadAsync(first.Id);
        Assert.Equal(("Nguyễn Văn Đúng", new DateOnly(1998, 2, 6), "Male", "079098005678", "079098005678"),
            (saved.FullName, saved.DateOfBirth, saved.Gender, saved.IdNumber, saved.IdNumberNormalized));
        Assert.Equal(price, saved.QuotedAmount);
        Assert.Equal(RegistrationStatus.PendingPayment, saved.Status);
        Assert.Equal(1, await h.Db.Registrations.CountAsync());
    }

    [Fact]
    public async Task Registering_again_with_an_id_number_of_someone_else_is_refused()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        await h.OpenRegistrationAsync();
        var runner = await AddRunnerAsync(h);
        var first = await h.RegisterAsync(Form(h));
        await h.AddUnpaidMemberAsync("other@test.vn", "079098005678");
        runner.UpdateProfile(runner.FullName, runner.Phone, runner.DateOfBirth, runner.Gender, null, null, null, "079098005678");
        await h.Iam.SaveChangesAsync();

        await Assert.ThrowsAsync<DomainException>(() => h.RegisterAsync(Form(h) with { IdNumber = "079098005678" }));

        Assert.Equal(IdNumber, (await h.LoadAsync(first.Id)).IdNumber);
    }

    private static async Task<User> AddRunnerAsync(RegistrationHarness h, string? missing = null)
    {
        var user = await h.AddAccountAsync(Email);
        user.UpdateProfile("Nguyễn Văn Mẫu", missing == "phone" ? null : "0901239456",
            missing == "dateOfBirth" ? null : new DateOnly(1998, 2, 5), missing == "gender" ? Gender.Unknown : Gender.Male,
            null, null, null, missing == "idNumber" ? "123456789" : IdNumber);
        await h.Iam.SaveChangesAsync();
        if (missing == "fullName")
        {
            await h.Iam.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.FullName, " "));
            h.Iam.ChangeTracker.Clear();
        }
        if (missing != "identityPhoto") await h.AddPhotoAsync(user.Id);
        h.CurrentUser.UserId.Returns(user.Id);
        return user;
    }

    private static async Task<EventRegistration> AddTicketAsync(RegistrationHarness h, Guid userId)
    {
        var reg = EventRegistration.Create(h.Race.Id, h.DistanceId, userId, "Nguyễn Văn Mẫu", Email, "0901239456", null, null,
            IdNumber, null, null, null, null, null, null, null, null, "[]", null, null, true);
        reg.ReserveSlotHold(DateTime.UtcNow.AddMinutes(15));
        h.Db.Add(reg);
        await h.Db.SaveChangesAsync();
        await h.PayAsync(reg.Id);
        h.Db.ChangeTracker.Clear();
        return reg;
    }

    private static CreateRegistrationCommand Form(RegistrationHarness h) => new(h.Race.Id, h.DistanceId, "Nguyễn Văn Mẫu", Email,
        "0901239456", new DateOnly(1998, 2, 5), "Nam", IdNumber, 170, 60, "O+", "Người thân", "0912345679", null, null, null,
        ["none"], null, null, true);
}
