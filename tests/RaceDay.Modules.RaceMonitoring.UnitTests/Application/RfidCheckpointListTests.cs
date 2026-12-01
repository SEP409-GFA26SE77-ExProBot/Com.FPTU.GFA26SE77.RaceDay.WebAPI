using NSubstitute;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.RaceMonitoring.Application.Rfid;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.RaceMonitoring.UnitTests.Application;

public class RfidCheckpointListTests
{
    private static readonly Guid EventId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid DistanceA = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid DistanceB = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid Owner = Guid.Parse("44444444-4444-4444-8444-444444444444");
    private static readonly Guid StartId = Guid.Parse("f1d10000-0000-4000-8000-000000000010");
    private static readonly Guid MiddleId = Guid.Parse("f1d10000-0000-4000-8000-000000000011");
    private static readonly Guid FinishId = Guid.Parse("f1d10000-0000-4000-8000-000000000012");

    [Fact]
    public async Task Lists_start_middle_and_finish_of_the_selected_distance()
    {
        var handler = Handler(owner: true, out var checkpoints);
        checkpoints.ListByEventAsync(EventId, Arg.Any<CancellationToken>()).Returns(new List<EventCheckpointInfo>
        {
            new(FinishId, EventId, DistanceA, "Đích", Type: "Finish", Km: 5),
            new(MiddleId, EventId, DistanceA, "Checkpoint 1", Type: "Water", Km: 2.5),
            new(StartId, EventId, DistanceA, "Xuất phát", Type: "Start", Km: 0),
            new(Guid.Parse("f1d10000-0000-4000-8000-000000000099"), EventId, DistanceB, "Đích khác", Type: "Finish", Km: 10)
        });

        var rows = await handler.Handle(new ListRfidCheckpointsQuery(EventId, DistanceA), CancellationToken.None);

        Assert.Equal([StartId, MiddleId, FinishId], rows.Select(row => row.CheckpointId));
        Assert.Equal(["Start", "Water", "Finish"], rows.Select(row => row.Type));
        Assert.All(rows, row => Assert.Equal(DistanceA, row.DistanceId));
    }

    [Fact]
    public async Task A_user_who_does_not_own_the_event_is_rejected()
    {
        var handler = Handler(owner: false, out _);
        var error = await Assert.ThrowsAsync<DomainException>(() =>
            handler.Handle(new ListRfidCheckpointsQuery(EventId, DistanceA), CancellationToken.None));
        Assert.Equal("Bạn không phải chủ giải này.", error.Message);
    }

    private static ListRfidCheckpointsQueryHandler Handler(bool owner, out IEventCheckpointQuery checkpoints)
    {
        checkpoints = Substitute.For<IEventCheckpointQuery>();
        var access = Substitute.For<IEventOrganizerAccessQuery>();
        access.GetAsync(EventId, Arg.Any<CancellationToken>())
            .Returns(new EventOrganizerAccessInfo(EventId, owner ? Owner : Guid.NewGuid(), "Approved", "Demo"));
        return new ListRfidCheckpointsQueryHandler(checkpoints, access, new TestUser(Owner));
    }

    private sealed class TestUser(Guid userId) : ICurrentUserAccessor
    {
        public Guid? UserId { get; } = userId;
        public bool IsInRole(string role) => false;
    }
}
