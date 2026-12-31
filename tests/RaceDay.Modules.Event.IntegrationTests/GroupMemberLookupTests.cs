using FluentValidation;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.IntegrationTests;

/// <summary>Trưởng nhóm nhập email trước: tra tài khoản, che thông tin và lấy giá trị thật ở server khi tạo đơn.</summary>
public sealed class GroupMemberLookupTests
{
    private const string MemberEmail = "member@test.vn";
    private const string MemberName = "Trần Thị Mẫu";
    private const string MemberId = "079198004321";
    private const string MemberPhone = "0901239456";

    [Fact]
    public async Task Account_shows_the_full_name_and_masks_the_rest()
    {
        await using var h = await OpenAsync();
        await h.AddCompleteAccountAsync(MemberEmail, MemberName, MemberId, MemberPhone);

        var found = await h.LookupAsync("  Member@Test.vn ");

        Assert.Equal(GroupMemberLookupDto.Found, found.Status);
        Assert.Equal(MemberName, found.FullName);
        Assert.Equal("Female", found.Gender);
        Assert.Equal("xx/xx/1998", found.DateOfBirth);
        Assert.Equal("09xxxx94xx", found.Phone);
        Assert.Equal("07xxxxxx43xx", found.IdNumber);
        Assert.Empty(found.MissingFields!);
    }

    [Fact]
    public async Task Only_the_missing_fields_are_left_for_the_leader()
    {
        await using var h = await OpenAsync();
        var member = await h.AddAccountAsync(MemberEmail);
        member.UpdateProfile(MemberName, null, null, Gender.Female, null, null, null, "123456789");
        await h.Iam.SaveChangesAsync();

        var found = await h.LookupAsync(MemberEmail);

        Assert.Equal(GroupMemberLookupDto.Found, found.Status);
        Assert.Equal(MemberName, found.FullName);
        Assert.Null(found.Phone);
        Assert.Null(found.DateOfBirth);
        Assert.Null(found.IdNumber);
        Assert.Equal([ProfileFields.DateOfBirth, ProfileFields.Phone, ProfileFields.IdNumber], found.MissingFields);
    }

    [Theory]
    [InlineData("nobody", GroupMemberLookupDto.NoAccount)]
    [InlineData("unverified", GroupMemberLookupDto.NoAccount)]
    [InlineData("locked", GroupMemberLookupDto.Unavailable)]
    [InlineData("staff", GroupMemberLookupDto.Unavailable)]
    [InlineData("self", GroupMemberLookupDto.Self)]
    public async Task Other_accounts_return_a_status_without_personal_data(string kind, string expected)
    {
        await using var h = await OpenAsync();
        if (kind is "unverified" or "locked" or "staff")
        {
            await h.AddAccountAsync(MemberEmail, verified: kind != "unverified", locked: kind == "locked",
                roleName: kind == "staff" ? "Race-staff" : null);
        }

        var result = await h.LookupAsync(kind == "self" ? RegistrationHarness.OwnerEmail.ToUpperInvariant() : MemberEmail);

        Assert.Equal(new GroupMemberLookupDto(expected), result);
    }

    [Theory]
    [InlineData("email")]
    [InlineData("id-number")]
    [InlineData("account")]
    public async Task Existing_slot_is_found_by_email_id_number_or_account(string kind)
    {
        await using var h = await OpenAsync();
        var member = await h.AddCompleteAccountAsync(MemberEmail, MemberName, MemberId, MemberPhone);
        var held = await h.AddUnpaidMemberAsync(kind == "email" ? MemberEmail : "other@test.vn",
            kind == "id-number" ? MemberId : "079000000001");
        if (kind == "account")
        {
            await h.PayAsync(held.Id);
            (await h.LoadAsync(held.Id)).ClaimTicket(member.Id, DateTime.UtcNow);
            await h.Db.SaveChangesAsync();
        }

        Assert.Equal(new GroupMemberLookupDto(GroupMemberLookupDto.AlreadyRegistered), await h.LookupAsync(MemberEmail));
        var error = await Assert.ThrowsAsync<DomainException>(() => h.CreateGroupAsync(Self(h), Locked(h, MemberEmail)));
        Assert.Contains("đăng ký trên giải", error.Message);
    }

    [Fact]
    public async Task Released_slot_no_longer_blocks_the_member()
    {
        await using var h = await OpenAsync();
        await h.AddCompleteAccountAsync(MemberEmail, MemberName, MemberId, MemberPhone);
        await h.AddUnpaidMemberAsync(MemberEmail, MemberId);
        await h.Db.Registrations.ExecuteUpdateAsync(s => s.SetProperty(r => r.SlotHeldUntilUtc, DateTime.UtcNow.AddMinutes(-1)));
        h.Db.ChangeTracker.Clear();

        Assert.Equal(GroupMemberLookupDto.Found, (await h.LookupAsync(MemberEmail)).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("not-an-email")]
    public async Task Invalid_email_is_refused(string? email)
    {
        await using var h = await OpenAsync();
        await Assert.ThrowsAsync<ValidationException>(() => h.LookupAsync(email));
    }

    [Fact]
    public async Task Leader_with_an_incomplete_profile_cannot_look_up_or_create()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        await h.OpenRegistrationAsync();
        var leader = await h.AddAccountAsync(RegistrationHarness.OwnerEmail);
        h.CurrentUser.UserId.Returns(leader.Id);

        var lookup = await Assert.ThrowsAsync<DomainException>(() => h.LookupAsync(MemberEmail));
        var create = await Assert.ThrowsAsync<DomainException>(() => h.CreateGroupAsync(Typed(h, "a@test.vn", "079000000011"),
            Typed(h, "b@test.vn", "079000000012")));

        Assert.All([lookup, create], error =>
        {
            Assert.Equal(ProfileCompletenessGuard.Code, error.Code);
            Assert.Contains("số điện thoại, ngày sinh, giới tính, số CCCD hoặc hộ chiếu, ảnh CCCD hoặc hộ chiếu", error.Message);
        });
    }

    [Fact]
    public async Task Created_ticket_has_the_members_real_values_even_when_the_client_sends_others()
    {
        await using var h = await OpenAsync();
        await h.AddCompleteAccountAsync(MemberEmail, MemberName, MemberId, MemberPhone);
        var tampered = Typed(h, MemberEmail, "079000000055") with { FullName = "Tên Khác", Phone = "0988888888", Gender = "Nam" };

        var blank = await h.CreateGroupAsync(Self(h), Locked(h, MemberEmail));

        var ticket = await h.Db.Registrations.AsNoTracking().SingleAsync(r => r.GroupId == blank.Id && r.IsProxy);
        Assert.Equal(MemberName, ticket.FullName);
        Assert.Equal(MemberPhone, ticket.Phone);
        Assert.Equal(MemberId, ticket.IdNumber);
        Assert.Equal(MemberId, ticket.IdNumberNormalized);
        Assert.Equal(new DateOnly(1998, 2, 5), ticket.DateOfBirth);
        Assert.Equal("Female", ticket.Gender);
        var summary = blank.Members.Single(m => m.IsProxy);
        Assert.Null(summary.IdNumber);
        Assert.Null(summary.DateOfBirth);

        await h.Db.Registrations.ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RegistrationStatus.Cancelled));
        h.Db.ChangeTracker.Clear();
        var second = await h.CreateGroupAsync(Self(h), tampered);
        var again = await h.Db.Registrations.AsNoTracking().SingleAsync(r => r.GroupId == second.Id && r.IsProxy);
        Assert.Equal((MemberName, MemberPhone, MemberId, "Female"), (again.FullName, again.Phone, again.IdNumber, again.Gender));
    }

    [Fact]
    public async Task Passport_with_digits_only_is_accepted_from_the_members_profile()
    {
        await using var h = await OpenAsync();
        await h.AddCompleteAccountAsync(MemberEmail, "John Smith", "512345678", MemberPhone, Gender.Male, IdentityDocuments.Passport);

        Assert.Equal("51xxx56xx", (await h.LookupAsync(MemberEmail)).IdNumber);
        var group = await h.CreateGroupAsync(Self(h), Locked(h, MemberEmail));

        Assert.Equal("512345678", (await h.Db.Registrations.SingleAsync(r => r.GroupId == group.Id && r.IsProxy)).IdNumber);
    }

    [Fact]
    public async Task Missing_member_fields_are_named_and_typed_values_fill_them()
    {
        await using var h = await OpenAsync();
        var member = await h.AddAccountAsync(MemberEmail);
        member.UpdateProfile(MemberName, MemberPhone, null, Gender.Female, null, null, null);
        await h.Iam.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<DomainException>(() => h.CreateGroupAsync(Self(h), Locked(h, MemberEmail)));
        Assert.Equal("Người 2 còn thiếu: ngày sinh, số CCCD hoặc hộ chiếu.", error.Message);

        var group = await h.CreateGroupAsync(Self(h),
            Locked(h, MemberEmail) with { DateOfBirth = new DateOnly(1998, 2, 5), IdNumber = MemberId });
        var ticket = await h.Db.Registrations.SingleAsync(r => r.GroupId == group.Id && r.IsProxy);
        Assert.Equal((MemberName, MemberId), (ticket.FullName, ticket.IdNumber));
    }

    [Theory]
    [InlineData("123456789")]
    [InlineData("12345678901")]
    public async Task Member_without_an_account_cannot_use_an_old_nine_digit_id(string idNumber)
    {
        await using var h = await OpenAsync();
        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            h.CreateGroupAsync(Self(h), Typed(h, MemberEmail, idNumber)));
        Assert.Contains("Không nhận CMND", error.Message);
    }

    [Fact]
    public async Task Leaders_own_email_and_staff_email_are_refused_for_other_members()
    {
        await using var h = await OpenAsync();
        await h.AddAccountAsync("staff@test.vn", roleName: "Photographer");

        var own = await Assert.ThrowsAsync<DomainException>(() => h.CreateGroupAsync(
            Typed(h, "a@test.vn", "079000000011"), Typed(h, RegistrationHarness.OwnerEmail, "079000000012")));
        var staff = await Assert.ThrowsAsync<DomainException>(() => h.CreateGroupAsync(
            Typed(h, "a@test.vn", "079000000011"), Typed(h, "staff@test.vn", "079000000012")));

        Assert.Contains("Tôi cũng tham gia", own.Message);
        Assert.StartsWith("Người 2: không dùng được email này", staff.Message);
        Assert.Empty(await h.Db.Registrations.ToListAsync());
    }

    private static async Task<RegistrationHarness> OpenAsync()
    {
        var h = await RegistrationHarness.CreateAsync();
        await h.OpenRegistrationAsync();
        await h.SignInOwnerAsync();
        return h;
    }

    private static GroupMemberInput Self(RegistrationHarness h)
        => Typed(h, RegistrationHarness.OwnerEmail, "079000000999") with { IsSelf = true };

    /// <summary>Thành viên đã có tài khoản: web và app gửi các ô bị khóa là chuỗi trống.</summary>
    private static GroupMemberInput Locked(RegistrationHarness h, string email)
        => Typed(h, email, "") with { FullName = "", Phone = "", DateOfBirth = null, Gender = "" };

    private static GroupMemberInput Typed(RegistrationHarness h, string email, string idNumber) => new(h.DistanceId, false,
        "Người Nhập Tay", email, "0912345678", new DateOnly(1990, 1, 1), "Nam", idNumber, 170, 60, "O+", "Người thân",
        "0912345679", null, null, null, ["none"], null, null);
}
