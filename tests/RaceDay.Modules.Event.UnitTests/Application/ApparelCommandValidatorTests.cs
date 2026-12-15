using RaceDay.Modules.Event.Application.Events;

namespace RaceDay.Modules.Event.UnitTests.Application;

public sealed class ApparelCommandValidatorTests
{
    [Fact]
    public void Validate_accepts_apparel_designs_with_size_measurements()
    {
        var command = new ReplaceEventApparelCommand(
            Guid.NewGuid(),
            new EventShirtDesignDto(
                "RaceDay Official Shirt",
                "Áo chạy bộ chính thức",
                "https://storage.raceday.vn/shirts/front.png",
                "https://storage.raceday.vn/shirts/back.png",
                [
                    new EventShirtSizeDto("S", 46m, 65m, 19m),
                    new EventShirtSizeDto("M", 49m, 68m, 20m)
                ]),
            new EventBibDesignDto(
                "RaceDay BIB",
                "Mẫu BIB chính thức",
                "https://storage.raceday.vn/bibs/design.png"));

        var result = new ReplaceEventApparelCommandValidator().Validate(command);

        Assert.True(result.IsValid, string.Join("; ", result.Errors.Select(error => error.ErrorMessage)));
    }

    [Fact]
    public void Validate_rejects_duplicate_sizes_invalid_image_urls_and_measurements()
    {
        var command = new ReplaceEventApparelCommand(
            Guid.NewGuid(),
            new EventShirtDesignDto(
                "RaceDay Official Shirt",
                null,
                "javascript:alert(1)",
                null,
                [
                    new EventShirtSizeDto("L", 52m, 71m, 21m),
                    new EventShirtSizeDto("l", 201m, 71m, 21m)
                ]),
            null);

        var result = new ReplaceEventApparelCommandValidator().Validate(command);

        Assert.Contains(result.Errors, error => error.PropertyName == "Shirt.ImageUrl");
        Assert.Contains(result.Errors, error => error.PropertyName == "Shirt.AvailableSizes");
        Assert.Contains(result.Errors, error => error.PropertyName == "Shirt.AvailableSizes[1].ChestWidth");
    }
}
