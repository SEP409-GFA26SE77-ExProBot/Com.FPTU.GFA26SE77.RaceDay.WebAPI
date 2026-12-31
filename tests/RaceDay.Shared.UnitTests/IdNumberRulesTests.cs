using RaceDay.Shared.Application.Validation;

namespace RaceDay.Shared.UnitTests;

public class IdNumberRulesTests
{
    [Theory]
    [InlineData("079098001234", true, false, true, true)]
    [InlineData("123456789", false, true, false, true)] // CMND hoặc hộ chiếu chỉ có số: chỉ nhận khi biết là hộ chiếu
    [InlineData(" b1234567 ", false, true, true, true)]
    [InlineData("12345", false, false, false, false)]
    [InlineData("1234567890123", false, false, false, false)]
    [InlineData("AB-12345", false, false, false, false)]
    [InlineData("٠٧٩٠٩٨٠٠١٢٣٤", false, false, false, false)]
    [InlineData(null, false, false, true, true)]
    [InlineData("  ", false, false, true, true)]
    public void Id_number_rules(string? value, bool citizenId, bool passport, bool unknownType, bool format)
        => Assert.Equal((citizenId, passport, unknownType, format), (InputRules.IsCitizenIdNumber(value),
            InputRules.IsPassportNumber(value), InputRules.IsValidOptionalIdNumber(value), InputRules.IsValidOptionalIdNumberFormat(value)));
}
