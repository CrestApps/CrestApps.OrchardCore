using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Handlers;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Tests.OutboundRules;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// A number somebody dials by hand and may not call is on the event log, where a workflow can follow it.
/// </summary>
public sealed class ManualDialRefusalObserverTests
{
    private const string Number = "+14255551212";

    [Fact]
    public async Task RefusedHandDialedCall_IsOnTheEventLog_Once()
    {
        // Arrange
        var events = new List<InteractionEvent>();
        var outbound = CreateOutbound(events, new RefusingRule());
        var request = Request(TelephonyOutboundSources.SoftPhone);

        // Act
        await outbound.Gate.DecideAsync(request, TestContext.Current.CancellationToken);
        await outbound.Gate.ConfirmAsync(request.AttemptKey, cancellationToken: TestContext.Current.CancellationToken);
        await outbound.Gate.PreviewAsync(request, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var refused = Assert.Single(events);
        Assert.Equal(ContactCenterConstants.Events.ManualDialSuppressed, refused.EventType);
        var data = refused.GetData<ManualDialSuppressionEventData>();
        Assert.Equal(DialerSuppressionReason.DoNotCall, data.Reason);
        Assert.Equal(Number, data.Destination);
    }

    [Theory]
    [InlineData(TelephonyOutboundSources.SoftPhone, false)]
    [InlineData(ContactCenterOutboundSources.PacedDial, true)]
    public async Task AllowedCall_OrACallOfTheDialer_IsNot(string source, bool isRefused)
    {
        // Arrange
        var events = new List<InteractionEvent>();
        var outbound = isRefused ? CreateOutbound(events, new RefusingRule()) : CreateOutbound(events);

        // Act
        await outbound.Gate.DecideAsync(Request(source), TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(events);
    }

    private static TestOutbound CreateOutbound(List<InteractionEvent> events, params IOutboundRule[] rules)
    {
        var publisher = new Mock<IContactCenterEventPublisher>();
        publisher
            .Setup(item => item.PublishAsync(It.IsAny<InteractionEvent>(), It.IsAny<CancellationToken>()))
            .Callback<InteractionEvent, CancellationToken>((published, _) => events.Add(published))
            .Returns(Task.CompletedTask);

        return new TestOutbound(rules, [], [new ManualDialRefusalObserver(publisher.Object)]);
    }

    private static OutboundContactRequest Request(string source)
        => new()
        {
            SourceKey = source,
            Destination = PhoneNumber.FromE164(Number),
            AttemptKey = "attempt1",
        };

    private sealed class RefusingRule : IOutboundRule
    {
        public string Name => "refusing";

        public string Family => OutboundRuleFamilies.OptOut;

        public IReadOnlyCollection<string> FactKeys => [];

        public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
            => [this.Refuse(OutboundReasonCodes.OptedOut)];
    }
}
