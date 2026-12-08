using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Payment.Contracts.Events;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;

namespace RaceDay.Modules.Event.UnitTests.Application;

public sealed class LatePaymentHandlerTests
{
    private readonly IRaceEventRepository _events = Substitute.For<IRaceEventRepository>();
    private readonly IEventRegistrationRepository _registrations = Substitute.For<IEventRegistrationRepository>();
    private readonly IEventUnitOfWork _uow = Substitute.For<IEventUnitOfWork>();
    private readonly IEventBus _bus = Substitute.For<IEventBus>();
    private readonly IEmailSender _email = Substitute.For<IEmailSender>();

    private static (RaceEvent Race, EventDistance Distance, EventRegistration CancelledReg) CreateScenario(
        bool openRegistration = true,
        string medicalJson = "[\"asthma\"]")
    {
        var organizerId = Guid.NewGuid();
        var race = RaceEvent.CreateDraft(
            organizerId,
            "Da Nang Marathon",
            "Đà Nẵng",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
            new GeoPoint(16.05, 108.2),
            OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"),
            100);
        var distance = EventDistance.Create(
            race.Id,
            "10K",
            10,
            capacity: 10,
            price: 399_000m,
            checkpoints:
            [
                ("CP-0", "Start", 0, 16.05, 108.2, CheckpointType.Start, "05:00", 300),
                ("CP-1", "Finish", 10, 16.05, 108.2, CheckpointType.Finish, "08:00", 300)
            ]);
        distance.SetBibConfig(null, 1, 10);
        race.ReplaceDistances([distance]);
        race.ReplaceDocuments(
        [
            EventDocument.Create(race.Id, "official-letter", "Official letter", "letter.pdf", "/files/letter.pdf", required: true),
            EventDocument.Create(race.Id, "security", "Security plan", "security.pdf", "/files/security.pdf", required: true),
            EventDocument.Create(race.Id, "plan", "Kế hoạch", "plan.pdf", "/files/plan.pdf", required: true),
            EventDocument.Create(race.Id, "rules", "Điều lệ", "rules.pdf", "/files/rules.pdf", required: true)
        ]);
        race.SubmitForApproval();
        race.Approve();
        if (openRegistration)
        {
            race.OpenRegistration();
        }

        var reg = EventRegistration.Create(
            race.Id,
            distance.Id,
            Guid.NewGuid(),
            "Nguyễn Văn B",
            "b@test.vn",
            "0901234567",
            null, null, null, null, null, null, null, null, null, null, null,
            medicalJson,
            null, null, true);
        reg.CancelUnpaid();

        return (race, distance, reg);
    }

    private PaymentCompletedEventHandler CreateHandler()
        => new(_events, _registrations, _uow, _bus, _email, NullLogger<PaymentCompletedEventHandler>.Instance);

    [Fact]
    public async Task LatePayment_CancelledRegistration_WithFreeSlot_RestoresRegistration()
    {
        var (race, distance, reg) = CreateScenario(openRegistration: true);
        var paymentId = Guid.NewGuid();

        _registrations.GetByIdAsync(reg.Id, Arg.Any<CancellationToken>()).Returns(reg);
        _events.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);
        _registrations.ListActiveByUserEventAsync(race.Id, reg.UserId, Arg.Any<CancellationToken>())
            .Returns([reg]);
        _events.TryReserveDistanceSlotAsync(distance.Id, Arg.Any<CancellationToken>()).Returns(true);

        await CreateHandler().Handle(
            new IntegrationEventOccurred(
                new PaymentCompletedIntegrationEvent(paymentId, reg.Id, reg.UserId, 399_000m, "VND", "PayOS", "gw-1")),
            default);

        Assert.Equal(RegistrationStatus.PendingApproval, reg.Status);
        await _bus.Received(1).PublishAsync(
            Arg.Is<LatePaymentRestoredIntegrationEvent>(e =>
                e.PaymentId == paymentId && e.RegistrationId == reg.Id && e.RaceEventId == race.Id),
            Arg.Any<CancellationToken>());
        await _bus.DidNotReceive().PublishAsync(
            Arg.Any<LatePaymentRefundRequiredIntegrationEvent>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LatePayment_CancelledRegistration_WhenNoSlotLeft_TriggersRefundClaim()
    {
        var (race, distance, reg) = CreateScenario(openRegistration: true);
        var paymentId = Guid.NewGuid();

        _registrations.GetByIdAsync(reg.Id, Arg.Any<CancellationToken>()).Returns(reg);
        _events.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);
        _registrations.ListActiveByUserEventAsync(race.Id, reg.UserId, Arg.Any<CancellationToken>())
            .Returns([reg]);
        _events.TryReserveDistanceSlotAsync(distance.Id, Arg.Any<CancellationToken>()).Returns(false);

        await CreateHandler().Handle(
            new IntegrationEventOccurred(
                new PaymentCompletedIntegrationEvent(paymentId, reg.Id, reg.UserId, 399_000m, "VND", "PayOS", "gw-2")),
            default);

        Assert.Equal(RegistrationStatus.Cancelled, reg.Status);
        await _bus.Received(1).PublishAsync(
            Arg.Is<LatePaymentRefundRequiredIntegrationEvent>(e =>
                e.PaymentId == paymentId
                && e.RegistrationId == reg.Id
                && e.RaceEventId == race.Id
                && e.Amount == 399_000m),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LatePayment_WhenUserAlreadyHasActiveRegistrationInEvent_TriggersRefundInsteadOfRestore()
    {
        var (race, distance, reg) = CreateScenario(openRegistration: true);
        var activeSibling = EventRegistration.Create(
            race.Id,
            distance.Id,
            reg.UserId,
            "Nguyễn Văn B",
            "b@test.vn",
            "0901234567",
            null, null, null, null, null, null, null, null, null, null, null,
            "[]",
            null, null, true);
        activeSibling.MarkPaidPendingApproval();

        var paymentId = Guid.NewGuid();
        _registrations.GetByIdAsync(reg.Id, Arg.Any<CancellationToken>()).Returns(reg);
        _events.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);
        _registrations.ListActiveByUserEventAsync(race.Id, reg.UserId, Arg.Any<CancellationToken>())
            .Returns([reg, activeSibling]);

        await CreateHandler().Handle(
            new IntegrationEventOccurred(
                new PaymentCompletedIntegrationEvent(paymentId, reg.Id, reg.UserId, 399_000m, "VND", "PayOS", "gw-3")),
            default);

        Assert.Equal(RegistrationStatus.Cancelled, reg.Status);
        await _events.DidNotReceive().TryReserveDistanceSlotAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _bus.Received(1).PublishAsync(
            Arg.Is<LatePaymentRefundRequiredIntegrationEvent>(e => e.PaymentId == paymentId),
            Arg.Any<CancellationToken>());
    }
}
