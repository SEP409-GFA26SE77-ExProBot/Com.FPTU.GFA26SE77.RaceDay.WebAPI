using RaceDay.Modules.Event.Application.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public sealed class EventShirtSizesTests
{
    [Fact]
    public void Resolve_accepts_any_size_when_organizer_has_not_configured_sizes()
        => Assert.Equal("XXL", EventShirtSizes.Resolve(Race("{}"), " XXL "));

    [Theory]
    [InlineData("xm", "XM")]
    [InlineData(" M ", "M")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Resolve_returns_the_organizer_label(string? size, string? expected)
        => Assert.Equal(expected, EventShirtSizes.Resolve(Race("""{"shirtSizes":["M","XM"]}"""), size));

    [Fact]
    public void Resolve_rejects_a_size_the_event_does_not_offer()
    {
        var error = Assert.Throws<DomainException>(
            () => EventShirtSizes.Resolve(Race("""{"shirtSizes":["M","XM"]}"""), "XS"));

        Assert.Contains("M, XM", error.Message);
    }

    [Fact]
    public void Resolve_keeps_the_size_already_on_the_registration()
        => Assert.Equal("XS", EventShirtSizes.Resolve(Race("""{"shirtSizes":["M"]}"""), "XS", "XS"));

    [Theory]
    [InlineData(true, "XXS", "XM", "XXXL")]
    [InlineData(false)]
    [InlineData(false, "M", " m ")]
    [InlineData(false, "M", " ")]
    [InlineData(false, "M", "123456789012345678901")]
    public void Validator_limits_sizes(bool valid, params string[] sizes)
        => Assert.Equal(valid, new ReplaceEventApparelCommandValidator()
            .Validate(new ReplaceEventApparelCommand(Guid.NewGuid(), null, null, sizes)).IsValid);

    private static RaceEvent Race(string apparelJson)
    {
        var race = RaceEvent.CreateDraft(
            Guid.NewGuid(), "Giải thử size áo", "Đà Nẵng",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)), new GeoPoint(16, 108),
            OrganizerInfo.Create("BTC", "btc@raceday.vn", "0901234567"), 100);
        race.SetApparelJson(apparelJson);
        return race;
    }
}
