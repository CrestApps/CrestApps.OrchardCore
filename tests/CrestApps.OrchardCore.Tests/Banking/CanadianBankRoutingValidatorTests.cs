using CrestApps.OrchardCore.Banking.Core.Services;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.Banking;

public sealed class CanadianBankRoutingValidatorTests
{
    private readonly CanadianBankRoutingValidator _validator = new();

    [Theory]
    [InlineData("12345-001", "000112345")]
    [InlineData(" 12345 001 ", "000112345")]
    [InlineData("001-12345", "000112345")]
    [InlineData("000112345", "000112345")]
    [InlineData("12345001", null)]
    [InlineData("1234-001", null)]
    [InlineData("123456-001", null)]
    [InlineData("12345-0A1", null)]
    [InlineData("121000248", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void TryNormalizeRoutingNumber_OnlyWhatSaysWhichPartIsWhich_IsAccepted(string value, string expected)
    {
        // Act
        var accepted = _validator.TryNormalizeRoutingNumber(value, out var normalized);

        // Assert
        Assert.Equal((expected is not null, expected), (accepted, normalized));
    }

    [Theory]
    [InlineData("12345", "12345")]
    [InlineData("1234-567 89012", "123456789012")]
    [InlineData("1234", null)]
    [InlineData("1234567890123", null)]
    [InlineData("12345A", null)]
    public void TryNormalizeAccountNumber_FiveToTwelveDigits_IsAccepted(string value, string expected)
    {
        // Act
        var accepted = _validator.TryNormalizeAccountNumber(value, out var normalized);

        // Assert
        Assert.Equal((expected is not null, expected), (accepted, normalized));
    }

    [Theory]
    [InlineData("000112345", "Institution 001, transit 12345")]
    [InlineData("12345", null)]
    public void DescribeRoutingNumber_NamesItsParts(string value, string expected)
        => Assert.Equal(expected, _validator.DescribeRoutingNumber(value, RecipeRoundTrip.Localizer<IBankRoutingValidator>()));
}
