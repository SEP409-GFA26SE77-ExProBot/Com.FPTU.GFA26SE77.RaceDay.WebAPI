using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Registrations;

namespace RaceDay.Modules.Event.UnitTests.Application;

public class MedicalEligibilityTests
{
    public static TheoryData<string[]> Conditions => new()
    {
        new[] { "cardiovascular" }, new[] { "respiratory" }, new[] { "cns" }, new[] { "injury" },
        new[] { "pregnancy" }, new[] { "ma_benh_moi" }, new[] { "none", "seizure" }
    };

    private static CreateRegistrationCommand Single(string[]? codes) => new(
        Guid.NewGuid(), Guid.NewGuid(), "Người thử", "a@example.com", "0901234567", new DateOnly(1995, 1, 1), "Nam",
        "079200000001", null, null, "O+", "Liên hệ", "0907654321", null, "M", null, codes, "a.pdf", null, true);

    private static ResubmitRejectedRegistrationCommand Resubmit(string[]? codes) => new(
        Guid.NewGuid(), "Người thử", "a@example.com", "0901234567", new DateOnly(1995, 1, 1), "Nam",
        "079200000001", null, null, "O+", "Liên hệ", "0907654321", null, "M", null, codes, "a.pdf", null, true);

    private static CreateRegistrationGroupCommand Group(string[] codes) => new(Guid.NewGuid(),
    [
        RegistrationGroupTests.Member(Guid.NewGuid(), "079200000001"),
        RegistrationGroupTests.Member(Guid.NewGuid(), "079200000002", name: "Trần B") with { MedicalCodes = codes }
    ], true);

    [Theory]
    [MemberData(nameof(Conditions))]
    public void Any_declared_condition_is_refused(string[] codes)
    {
        Assert.Equal(MedicalEligibility.RefusedMessage,
            Assert.Single(new CreateRegistrationCommandValidator().Validate(Single(codes)).Errors).ErrorMessage);
        Assert.Equal(MedicalEligibility.RefusedMessage,
            Assert.Single(new ResubmitRejectedRegistrationCommandValidator().Validate(Resubmit(codes)).Errors).ErrorMessage);
        Assert.Contains("Trần B",
            Assert.Single(new CreateRegistrationGroupCommandValidator().Validate(Group(codes)).Errors).ErrorMessage);
    }

    [Fact]
    public void Healthy_declaration_is_accepted()
    {
        string[] none = ["none"];
        Assert.True(new CreateRegistrationCommandValidator().Validate(Single(none)).IsValid);
        Assert.True(new ResubmitRejectedRegistrationCommandValidator().Validate(Resubmit(none)).IsValid);
        Assert.True(new CreateRegistrationGroupCommandValidator().Validate(Group(none)).IsValid);
    }

    [Fact]
    public void Medication_is_limited_but_never_refuses_a_registration()
    {
        string[] none = ["none"];
        var ok = new string('a', EventRegistration.MedicationMaxLength);
        Assert.True(new CreateRegistrationCommandValidator().Validate(Single(none) with { Medication = ok }).IsValid);
        Assert.False(new CreateRegistrationCommandValidator().Validate(Single(none) with { Medication = ok + "a" }).IsValid);
        Assert.False(new ResubmitRejectedRegistrationCommandValidator().Validate(Resubmit(none) with { Medication = ok + "a" }).IsValid);
        var group = Group(none);
        Assert.False(new CreateRegistrationGroupCommandValidator()
            .Validate(group with { Members = [group.Members[0], group.Members[1] with { Medication = ok + "a" }] }).IsValid);
    }

    [Fact]
    public void Medication_is_saved_and_kept_when_resubmit_does_not_send_it()
    {
        var reg = EventRegistration.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A", "a@example.com",
            "0901234567", null, null, null, null, null, "O+", "B", "0907654321", null, null, null, "[\"none\"]",
            null, null, true, medication: "  Ventolin ");
        Assert.Equal("Ventolin", RegistrationDtoMapper.ToDto(reg).Medication);
        Assert.Null(RegistrationDtoMapper.ToDto(reg, groupSummary: true).Medication);

        reg.MarkPaidPendingApproval();
        reg.Reject("Thiếu thông tin");
        void Resubmit(string? medication) => reg.UpdateProfileAndResubmit("A", "a@example.com", "0901234567", null, null,
            null, null, null, "O+", "B", "0907654321", null, null, null, "[\"none\"]", null, null, true, medication: medication);
        Resubmit(null);
        Assert.Equal("Ventolin", reg.Medication);
        reg.Reject("Thiếu thông tin");
        Resubmit("Không có");
        Assert.Equal("Không có", reg.Medication);
    }
}
