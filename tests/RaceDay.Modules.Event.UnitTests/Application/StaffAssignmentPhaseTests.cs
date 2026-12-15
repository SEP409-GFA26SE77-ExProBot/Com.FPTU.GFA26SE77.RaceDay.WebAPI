using RaceDay.Modules.Event.Application.Staff;
using RaceDay.Modules.Event.Domain.Events;

namespace RaceDay.Modules.Event.UnitTests.Application;

public class StaffAssignmentPhaseTests
{
    private static readonly DateOnly Today = new(2027, 10, 15);

    [Theory]
    [InlineData("2027-10-15", null, "ongoing")]
    [InlineData("2027-10-14", "2027-10-16", "ongoing")]
    [InlineData("2027-10-14", "2027-10-15", "ongoing")]
    [InlineData("2027-10-16", null, "upcoming")]
    [InlineData("2027-10-14", null, "past")]
    [InlineData("2027-10-10", "2027-10-14", "past")]
    public void Of_Uses_Vietnam_Today_And_Inclusive_End_Date(string start, string? end, string expected)
    {
        var phase = StaffAssignmentPhase.Of(
            DateOnly.Parse(start),
            end is null ? null : DateOnly.Parse(end),
            RaceEventStatus.Approved,
            Today);

        Assert.Equal(expected, phase);
    }

    [Fact]
    public void Of_Cancelled_Event_Is_Past_Even_When_Upcoming()
    {
        Assert.Equal(
            StaffAssignmentPhase.Past,
            StaffAssignmentPhase.Of(new DateOnly(2027, 12, 1), null, RaceEventStatus.Cancelled, Today));
    }

    [Fact]
    public void Sort_Puts_Ongoing_Then_Nearest_Upcoming_Then_Most_Recent_Past()
    {
        var items = new[]
        {
            Item("Đã qua lâu", "2027-01-10", StaffAssignmentPhase.Past),
            Item("Sắp tới xa", "2027-12-20", StaffAssignmentPhase.Upcoming),
            Item("Đã qua gần", "2027-10-01", StaffAssignmentPhase.Past, "2027-10-03"),
            Item("Hôm nay", "2027-10-14", StaffAssignmentPhase.Ongoing, "2027-10-16"),
            Item("Sắp tới gần", "2027-11-01", StaffAssignmentPhase.Upcoming),
        };

        var sorted = StaffAssignmentPhase.Sort(items).Select(x => x.EventName).ToArray();

        Assert.Equal(new[] { "Hôm nay", "Sắp tới gần", "Sắp tới xa", "Đã qua gần", "Đã qua lâu" }, sorted);
    }

    private static StaffAssignmentDto Item(string name, string start, string phase, string? end = null)
        => new(
            Guid.NewGuid(),
            name,
            "race-staff",
            "active",
            null,
            null,
            [],
            DateOnly.Parse(start),
            end is null ? null : DateOnly.Parse(end),
            null,
            phase);
}
