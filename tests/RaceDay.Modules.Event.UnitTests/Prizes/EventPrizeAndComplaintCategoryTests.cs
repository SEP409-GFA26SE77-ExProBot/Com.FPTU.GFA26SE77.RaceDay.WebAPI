using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Prizes;
using RaceDay.Modules.Event.Domain.Complaints;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Prizes;

public class EventPrizeAndComplaintCategoryTests
{
    private static readonly Guid EventId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid DistanceId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid OrganizerId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid RunnerId = Guid.Parse("44444444-4444-4444-8444-444444444444");
    private static readonly Guid RegistrationId = Guid.Parse("55555555-5555-4555-8555-555555555555");

    [Fact]
    public void Complaint_Stores_Normalized_Category_And_Details()
    {
        var complaint = EventComplaint.Create(
            EventId,
            DistanceId,
            RunnerId,
            "Chưa nhận tiền thưởng",
            "Đã quá 7 ngày từ khi công bố nhưng chưa nhận chuyển khoản.",
            ["https://drive.google.com/file/d/abc"],
            "PRIZE_AWARD",
            new Dictionary<string, string>
            {
                ["bibNumber"] = "50001",
                ["prizeTitle"] = "Giải Nhất 21K Nam"
            });

        Assert.Equal(ComplaintCategories.PrizeAward, complaint.Category);
        var details = complaint.GetDetails();
        Assert.Equal("50001", details["bibNumber"]);
        Assert.Equal("Giải Nhất 21K Nam", details["prizeTitle"]);
    }

    [Fact]
    public void StaffTimingReport_Defaults_Category_To_TimingResult()
    {
        var report = EventComplaint.CreateTimingReport(
            EventId, DistanceId, RunnerId, "50001", "Lệch giờ CP2", "Mất chip ở CP2", null);

        Assert.Equal(ComplaintSource.RaceStaff, report.Source);
        Assert.Equal(ComplaintCategories.TimingResult, report.Category);
        Assert.Equal("50001", report.BibNumber);
    }

    [Fact]
    public void PrizeAward_Full_Lifecycle_And_Guards()
    {
        var award = EventPrizeAward.Create(
            EventId,
            DistanceId,
            null,
            RegistrationId,
            RunnerId,
            "Nguyễn Văn A",
            "runner@example.com",
            "50001",
            "21KM",
            "Male",
            1,
            "Giải Nhất 21K Nam",
            5_000_000m,
            "Cúp vô địch",
            OrganizerId);

        Assert.Equal(PrizeAwardStatus.Awarded, award.Status);

        award.SubmitBankInfo("Vietcombank", "0011001234567", "NGUYEN VAN A", "Chi nhánh HCM");
        Assert.Equal(PrizeAwardStatus.BankSubmitted, award.Status);
        Assert.Equal("0011001234567", award.BankAccountNumber);

        award.MarkPaid(OrganizerId, "bank_transfer", "FT261203001", "https://cdn.example.com/receipt.jpg", "Đã CK");
        Assert.Equal(PrizeAwardStatus.Paid, award.Status);
        Assert.Equal("FT261203001", award.TransferReference);

        Assert.Throws<DomainException>(() => award.Cancel("Nhầm"));

        award.ConfirmByRunner("Đã nhận đủ 5.000.000đ");
        Assert.Equal(PrizeAwardStatus.ConfirmedByRunner, award.Status);
        Assert.NotNull(award.RunnerConfirmedAtUtc);
    }

    [Fact]
    public async Task MarkPaid_Handler_Updates_Status_And_Sends_Email()
    {
        var race = RaceEvent.CreateDraft(
            OrganizerId,
            "RaceDay Marathon",
            "Hà Nội",
            new DateOnly(2026, 12, 20),
            new GeoPoint(21, 105),
            OrganizerInfo.Create("BTC", "btc@test.vn", "0900000000"),
            500);

        var award = EventPrizeAward.Create(
            race.Id,
            DistanceId,
            null,
            RegistrationId,
            RunnerId,
            "Trần Thị B",
            "b@example.com",
            "10002",
            "10KM",
            "Female",
            1,
            "Giải Nhất 10K Nữ",
            3_000_000m,
            null,
            OrganizerId);

        var events = Substitute.For<IRaceEventRepository>();
        events.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);

        var awards = Substitute.For<IEventPrizeAwardRepository>();
        awards.GetByIdAsync(award.Id, Arg.Any<CancellationToken>()).Returns(award);

        var uow = Substitute.For<IEventUnitOfWork>();
        var currentUser = Substitute.For<ICurrentUserAccessor>();
        currentUser.UserId.Returns(OrganizerId);
        var emailSender = Substitute.For<IEmailSender>();

        var handler = new MarkPrizeAwardPaidCommandHandler(events, awards, uow, currentUser, emailSender);
        var dto = await handler.Handle(
            new MarkPrizeAwardPaidCommand(race.Id, award.Id, "bank_transfer", "TX-999", "https://cdn/r.jpg", "Đã chuyển"),
            CancellationToken.None);

        Assert.Equal("paid", dto.Status);
        Assert.Equal("TX-999", dto.TransferReference);
        await uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await emailSender.Received(1).SendAsync(
            Arg.Is<EmailMessage>(m => m.To == "b@example.com" && m.HtmlBody.Contains("3.000.000")),
            Arg.Any<CancellationToken>());
    }
}
