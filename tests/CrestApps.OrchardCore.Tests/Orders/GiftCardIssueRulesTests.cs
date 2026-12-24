using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Tests.Agent.AIModels;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// The Create gift card form's checks, which moved from <c>GiftCardsAdminController</c> into
/// <see cref="GiftCardIssueRules"/>. These pin what the form did before the move: the same errors, worded the same, on
/// the same fields, and none for a good card, so a bad card is never issued.
/// </summary>
public sealed class GiftCardIssueRulesTests
{
    private static readonly DateTime _now = new(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);

    private static readonly PassThroughStringLocalizer<GiftCardIssueRulesTests> _localizer = new();

    /// <summary>
    /// A good card, with or without its own code and an expiry, has no error.
    /// </summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData("ABCD-1234", true)]
    [InlineData("abcd efgh ijkl mnop qrst uvwx yz12 3456", false)]
    public void Validate_WhenTheCardIsGood_ReturnsNoError(string code, bool expires)
    {
        // Act
        var errors = GiftCardIssueRules.Validate(25m, " usd ", code, expires ? _now.AddDays(1) : null, sendEmail: true, "ana@example.com", _now, _localizer);

        // Assert
        Assert.Empty(errors);
    }

    /// <summary>
    /// Each bad value gives the form's error, worded as before and named after the field it belongs to.
    /// </summary>
    [Fact]
    public void Validate_WhenEveryValueIsBad_ReturnsTheFormsErrorsOnTheirFields()
    {
        // Act
        var errors = GiftCardIssueRules.Validate(0m, "US", "SHORT", _now, sendEmail: true, " ", _now, _localizer);

        // Assert
        Assert.Equal(
            [
                ("Value", "Enter an amount greater than zero."),
                ("Currency", "Enter the three-letter currency code, such as USD."),
                ("Code", "A code is 8 to 32 letters and digits. Leave it blank to have one made up."),
                ("Expires", "The expiry date must be in the future."),
                ("RecipientEmail", "Enter the email to send the card to, or clear 'Email the card'."),
            ],
            errors.Select(error => (error.Field, error.Message.Value)));
    }

    /// <summary>
    /// No value, no currency and a code longer than 32 letters and digits are refused.
    /// </summary>
    [Fact]
    public void Validate_WhenTheValueIsMissingAndTheCodeIsTooLong_RefusesThem()
    {
        // Act
        var errors = GiftCardIssueRules.Validate(null, null, new string('A', 33), null, sendEmail: false, null, _now, _localizer);

        // Assert
        Assert.Equal(["Value", "Currency", "Code"], errors.Select(error => error.Field));
    }

    /// <summary>
    /// A recipient email is needed only when the card is emailed.
    /// </summary>
    [Fact]
    public void Validate_WhenTheCardIsNotEmailed_NeedsNoRecipient()
    {
        // Act
        var errors = GiftCardIssueRules.Validate(25m, "USD", null, null, sendEmail: false, null, _now, _localizer);

        // Assert
        Assert.Empty(errors);
    }
}
