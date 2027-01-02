using System.Net;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Tests.OutboundRules;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;

namespace CrestApps.OrchardCore.Tests.Telephony;

/// <summary>
/// What the Contact Center is told of a dial that Telnyx didn't confirm. A failed dial releases the agent and the record, and
/// one whose outcome is unknown is paused.
/// </summary>
public sealed class TelnyxContactCenterDialOutcomeTests
{
    [Theory]
    [InlineData("timeout")]
    [InlineData("lost-response")]
    [InlineData("circuit-open")]
    [InlineData("no-connection")]
    public async Task DialAsync_WithoutAnAnswer_Failed(string failure)
    {
        // Arrange
        using var handler = new TelnyxBridgedDialTests.ThrowingHttpMessageHandler(TelnyxBridgedDialTests.NoAnswer(failure));

        // Act
        var result = await DialAsync(handler);

        // Assert
        Assert.False(result.Succeeded);
        Assert.False(result.OutcomeUnknown);
        Assert.Equal("dial_failed", result.ErrorCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout, true)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.BadGateway, true)]
    [InlineData(HttpStatusCode.UnprocessableEntity, false)]
    public async Task DialAsync_WhenTelnyxAnswers_IsUnknownOnlyForAStatusThatDoesNotTell(HttpStatusCode statusCode, bool unknown)
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler().AlwaysRespondWith(statusCode);

        // Act
        var result = await DialAsync(handler);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(unknown, result.OutcomeUnknown);
        Assert.Equal(unknown ? "dial_outcome_unknown" : "dial_failed", result.ErrorCode);
    }

    private static async Task<ContactCenterVoiceProviderResult> DialAsync(HttpMessageHandler handler)
    {
        var telephony = TelnyxBridgedDialTests.CreateProvider(handler, TelnyxBridgedDialTests.Credentials());
        var provider = TelnyxContactCenterProviderFactory.Create(handler, telephony: telephony);

        return await provider.DialAsync(
            new ContactCenterDialRequest { Destination = "+17025550101", CallerId = "+17785550000", Leg = TestOutbound.LegTo("+17025550101", "+17785550000"), Metadata = new Dictionary<string, string>() },
            TestContext.Current.CancellationToken);
    }
}
