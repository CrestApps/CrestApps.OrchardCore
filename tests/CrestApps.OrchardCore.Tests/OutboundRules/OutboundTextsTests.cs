using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Texts;
using CrestApps.OrchardCore.OutboundRules.Models;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// What the law asks of a text that may go: it says who sends it and how to stop, once, and that is kept with the
/// decision.
/// </summary>
public sealed class OutboundTextsTests
{
    [Theory]
    [InlineData("We open at nine.", "Acme: We open at nine.\nReply STOP to opt out.")]
    [InlineData("Acme opens at nine.", "Acme opens at nine.\nReply STOP to opt out.")]
    [InlineData("We open at nine. Text STOP to end.", "Acme: We open at nine. Text STOP to end.")]
    [InlineData("Stop by our store at nine.", "Acme: Stop by our store at nine.\nReply STOP to opt out.")]
    [InlineData("Acme: nine. Responda ALTO para no recibir más.", "Acme: nine. Responda ALTO para no recibir más.")]
    public async Task AuthorizeAsync_AddsTheNameAndTheWayOut_UnlessTheTextHasThem(string body, string expected)
    {
        // Arrange
        var outbound = TestOutbound.Asking(OutboundObligationKinds.NameSender, OutboundObligationKinds.OptOutLine);

        // Act
        var permission = await AuthorizeAsync(outbound, body);

        // Assert
        Assert.Equal(expected, permission.Message.Body);
    }

    [Fact]
    public async Task AuthorizeAsync_WhenNothingIsAsked_LeavesTheTextAsItIs()
    {
        // Act
        var permission = await AuthorizeAsync(new TestOutbound(), "We open at nine.");

        // Assert
        Assert.Equal("We open at nine.", permission.Message.Body);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReportAsync_KeepsWhatTheTextSaid_OnlyWhenItLeft(bool isAccepted)
    {
        // Arrange
        var outbound = TestOutbound.Asking(OutboundObligationKinds.NameSender, OutboundObligationKinds.OptOutLine);
        var permission = await AuthorizeAsync(outbound, "We open at nine.");

        await outbound.Guard.UseAsync(OutboundLeg.ToNumber(permission.Permit), ConsentChannels.Sms, outbound.Texts.ReadNumber("+12125550199"), TestContext.Current.CancellationToken);

        // Act
        await outbound.Texts.ReportAsync(permission, isAccepted, "provider-1", TestContext.Current.CancellationToken);

        // Assert
        var record = Assert.Single(outbound.Records);

        Assert.Equal(isAccepted ? 2 : 0, record.DoneObligations.Count);
        Assert.Equal(isAccepted ? OutboundAttemptState.Accepted : OutboundAttemptState.NotAccepted, record.AttemptState);
    }

    private static Task<OutboundTextPermission> AuthorizeAsync(TestOutbound outbound, string body)
        => outbound.Texts.AuthorizeAsync(
            new OutboundContactRequest { SourceKey = "test-text", AttemptKey = "text-1" },
            new SmsMessage { From = "+12125550199", To = "+13055550101", Body = body },
            TestContext.Current.CancellationToken);
}
