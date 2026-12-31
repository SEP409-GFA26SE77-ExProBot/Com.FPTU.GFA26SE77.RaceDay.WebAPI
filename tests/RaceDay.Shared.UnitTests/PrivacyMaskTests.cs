using RaceDay.Shared.Application.Validation;

namespace RaceDay.Shared.UnitTests;

public class PrivacyMaskTests
{
    [Theory]
    [InlineData("0901239456", "09xxxx94xx")]
    [InlineData("+84901239456", "09xxxx94xx")]
    public void Phone_keeps_two_first_and_two_before_the_last_two_digits(string phone, string masked)
        => Assert.Equal(masked, PrivacyMask.Phone(phone));

    [Theory]
    [InlineData("079198004321", "07xxxxxx43xx")]
    [InlineData("B1234567", "B1xx45xx")]
    [InlineData("C123456", "C1xxxxx")]
    [InlineData("AB", "AB")]
    [InlineData("", "")]
    public void Text_never_shows_more_than_four_characters(string value, string masked)
        => Assert.Equal(masked, PrivacyMask.Text(value));

    [Fact]
    public void Date_of_birth_keeps_the_year() => Assert.Equal("xx/xx/1998", PrivacyMask.DateOfBirth(new DateOnly(1998, 2, 5)));
}
