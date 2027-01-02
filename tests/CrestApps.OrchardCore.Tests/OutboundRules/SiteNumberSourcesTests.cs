using CrestApps.Core;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Facts;
using Moq;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// The site's own lists say whose a number to show is, and how it is registered where the carrier can't be asked.
/// </summary>
public sealed class SiteNumberSourcesTests
{
    [Theory]
    [InlineData("+12125550199", CallerIdOwnership.Owned)]
    [InlineData("+12125550111", CallerIdOwnership.NotOwned)]
    public async Task TheAddressList_VouchesForItsNumbers(string listed, CallerIdOwnership expected)
    {
        // Arrange
        var source = new ChannelEndpointCallerIdSource(Endpoints(new OmnichannelChannelEndpoint { Channel = OmnichannelConstants.Channels.Sms, Value = listed }));

        // Act
        var answer = await source.FindAsync(OutboundRulesKit.OwnNumber, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, answer.Ownership);
    }

    [Fact]
    public async Task AnAddressListWithoutNumbers_SaysNothing()
    {
        // Arrange
        var source = new ChannelEndpointCallerIdSource(Endpoints(new OmnichannelChannelEndpoint { AddressType = OmnichannelAddressTypes.EmailAddress, Value = "help@example.com" }));

        // Act
        var answer = await source.FindAsync(OutboundRulesKit.OwnNumber, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(answer);
    }

    [Fact]
    public async Task TheContactCentersOwnNumbers_AreVouchedFor()
    {
        // Arrange
        var numbers = new Mock<IContactCenterOwnNumberSource>();
        numbers.Setup(value => value.GetOwnNumbersAsync(It.IsAny<CancellationToken>())).ReturnsAsync(["sip:front-desk", "+12125550199"]);

        // Act
        var answer = await new OwnNumberCallerIdSource([numbers.Object]).FindAsync(OutboundRulesKit.OwnNumber, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(new CallerIdAnswer(CallerIdOwnership.Owned, true), answer);
    }

    [Fact]
    public async Task ARegistrationAPersonEntered_IsUsed_AndANumberWithoutOneIsNotKnown()
    {
        // Arrange
        var endpoint = new OmnichannelChannelEndpoint { Value = "+12125550199" };
        var provider = new EndpointSenderRegistrationProvider(Endpoints(endpoint));

        // Act
        var before = await provider.FindAsync(OutboundRulesKit.OwnNumber, TestContext.Current.CancellationToken);
        endpoint.Put(new SmsSenderRegistration { State = SenderRegistrationState.NotRegistered });
        var after = await provider.FindAsync(OutboundRulesKit.OwnNumber, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(before);
        Assert.Equal(SenderRegistrationState.NotRegistered, after.State);
    }

    private static IOmnichannelChannelEndpointManager Endpoints(OmnichannelChannelEndpoint endpoint)
    {
        var manager = new Mock<IOmnichannelChannelEndpointManager>();
        manager.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([endpoint]);
        manager.Setup(value => value.GetByServiceAddressAsync(OmnichannelConstants.Channels.Sms, endpoint.Value, It.IsAny<CancellationToken>())).ReturnsAsync(endpoint);

        return manager.Object;
    }
}
