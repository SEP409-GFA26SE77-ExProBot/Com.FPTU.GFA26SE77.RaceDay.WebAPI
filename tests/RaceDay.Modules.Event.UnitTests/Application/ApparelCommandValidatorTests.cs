using RaceDay.Modules.Event.Application.Events;

namespace RaceDay.Modules.Event.UnitTests.Application;

public sealed class ApparelCommandValidatorTests
{
    [Fact]
    public void Validate_accepts_shirt_image_and_size_chart_image()
    {
        var command = new ReplaceEventApparelCommand(
            Guid.NewGuid(),
            new EventShirtDesignDto(
                "RaceDay Official Shirt",
                "Áo chạy bộ chính thức",
                "https://storage.raceday.vn/event-apparel/shirt.png",
                "https://storage.raceday.vn/event-apparel/size-chart.png"),
            new EventBibDesignDto(
                "RaceDay BIB",
                "Mẫu BIB chính thức",
                "https://storage.raceday.vn/bibs/design.png"));

        var result = new ReplaceEventApparelCommandValidator().Validate(command);

        Assert.True(result.IsValid, string.Join("; ", result.Errors.Select(error => error.ErrorMessage)));
    }

    [Fact]
    public void Validate_rejects_invalid_image_urls()
    {
        var command = new ReplaceEventApparelCommand(
            Guid.NewGuid(),
            new EventShirtDesignDto(
                "RaceDay Official Shirt",
                null,
                "javascript:alert(1)",
                "ftp://example.com/size.png"),
            null);

        var result = new ReplaceEventApparelCommandValidator().Validate(command);

        Assert.Contains(result.Errors, error => error.PropertyName == "Shirt.ImageUrl");
        Assert.Contains(result.Errors, error => error.PropertyName == "Shirt.SizeChartImageUrl");
    }

    [Theory]
    [InlineData("shirt", "image/png", 1024, true)]
    [InlineData("size-chart", "image/webp", 1024, true)]
    [InlineData("bib", "image/jpeg", 10 * 1024 * 1024, true)]
    [InlineData("front", "image/png", 1024, false)]
    [InlineData("shirt", "application/pdf", 1024, false)]
    [InlineData("shirt", "image/png", 10 * 1024 * 1024 + 1, false)]
    [InlineData("shirt", "image/png", 0, false)]
    public void Upload_image_validator_limits_kind_type_and_size(string kind, string type, long size, bool valid)
    {
        var result = new UploadApparelImageCommandValidator().Validate(
            new UploadApparelImageCommand(Guid.NewGuid(), kind, Stream.Null, "anh.png", type, size));

        Assert.Equal(valid, result.IsValid);
    }
}
