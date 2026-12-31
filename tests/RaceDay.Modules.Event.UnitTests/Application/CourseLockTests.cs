using MediatR;
using NSubstitute;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Map.Application.Courses;
using RaceDay.Modules.Map.Domain.Courses;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

/// <summary>Gửi duyệt xong là khoá bản đồ, kể cả với Admin.</summary>
public sealed class CourseLockTests
{
    private readonly Guid _eventId = Guid.NewGuid();
    private readonly Guid _distanceId = Guid.NewGuid();
    private readonly Guid _organizerId = Guid.NewGuid();
    private readonly IRaceCourseRepository _courses = Substitute.For<IRaceCourseRepository>();
    private readonly IMapUnitOfWork _unitOfWork = Substitute.For<IMapUnitOfWork>();
    private readonly IEventDistanceAccessQuery _access = Substitute.For<IEventDistanceAccessQuery>();
    private readonly IEventCheckpointSync _sync = Substitute.For<IEventCheckpointSync>();
    private readonly ICurrentUserAccessor _user = Substitute.For<ICurrentUserAccessor>();

    [Fact]
    public async Task Save_OnlyWhileTheOrganizerCanStillEditTheEvent()
    {
        foreach (var status in Enum.GetValues<RaceEventStatus>())
        {
            foreach (var admin in new[] { false, true })
            {
                _courses.ClearReceivedCalls();
                _sync.ClearReceivedCalls();
                _user.UserId.Returns(admin ? Guid.NewGuid() : _organizerId);
                _user.IsAdmin.Returns(admin);
                _access.GetAsync(_eventId, _distanceId, Arg.Any<CancellationToken>())
                    .Returns(new EventDistanceAccessInfo(_eventId, _distanceId, _organizerId, "5K", 5, status.ToString()));

                if (status is RaceEventStatus.Draft or RaceEventStatus.Rejected)
                {
                    await Save();
                    await _courses.Received(1).AddAsync(Arg.Any<RaceCourse>(), Arg.Any<CancellationToken>());
                    continue;
                }

                var ex = await Assert.ThrowsAsync<DomainException>(Save);
                Assert.Equal("Chỉ sửa được bản đồ khi giải ở trạng thái nháp hoặc bị từ chối.", ex.Message);
                Assert.Empty(_courses.ReceivedCalls());
                Assert.Empty(_sync.ReceivedCalls());
            }
        }
    }

    private Task<CourseConfigDto> Save()
        => new UpsertCourseCommandHandler(_courses, _unitOfWork, _access, _sync, _user, Substitute.For<IPublisher>()).Handle(
            new UpsertCourseCommand(_eventId, _distanceId, new UpsertCourseRequest(
                "5K", _distanceId, 5, [], [new LatLngDto(16.05, 108.2), new LatLngDto(16.06, 108.21)], [])),
            CancellationToken.None);
}
