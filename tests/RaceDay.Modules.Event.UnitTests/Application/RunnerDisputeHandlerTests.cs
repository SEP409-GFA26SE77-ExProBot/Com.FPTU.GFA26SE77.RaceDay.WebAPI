using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Disputes;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public class RunnerDisputeHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 10, 0, 0, TimeSpan.Zero);
    private readonly IRecentJoinedEventQuery _recentEvents = Substitute.For<IRecentJoinedEventQuery>();
    private readonly ICurrentUserAccessor _currentUser = Substitute.For<ICurrentUserAccessor>();
    private readonly Guid _userId = Guid.NewGuid();

    public RunnerDisputeHandlerTests() => _currentUser.UserId.Returns(_userId);

    [Fact]
    public async Task ListRecent_UsesServerDateAndCurrentUser()
    {
        var expected = new RunnerPageDto<RecentJoinedEventDto>([], 0, 1, 20);
        _recentEvents.ListAsync(_userId, new(2026, 10, 26), 1, 20, Arg.Any<CancellationToken>()).Returns(expected);

        var result = await new ListRecentJoinedEventsQueryHandler(_recentEvents, _currentUser, new FixedTimeProvider())
            .Handle(new(), CancellationToken.None);

        Assert.Same(expected, result);
    }

    [Fact]
    public async Task ListRecent_AnonymousRunner_Rejects()
    {
        _currentUser.UserId.Returns((Guid?)null);
        await Assert.ThrowsAsync<DomainException>(() => new ListRecentJoinedEventsQueryHandler(
            _recentEvents, _currentUser, new FixedTimeProvider()).Handle(new(), CancellationToken.None));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    [InlineData(int.MaxValue, 100)]
    public void ListValidators_InvalidPagination_Reject(int page, int pageSize)
    {
        Assert.False(new ListRecentJoinedEventsQueryValidator().Validate(new ListRecentJoinedEventsQuery(page, pageSize)).IsValid);
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
