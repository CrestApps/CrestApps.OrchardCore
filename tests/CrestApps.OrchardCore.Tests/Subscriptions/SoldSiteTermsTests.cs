using CrestApps.Core;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Json;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// When a payment is for real money, and when a text is approved for it.
/// </summary>
public sealed class SoldSiteTermsTests
{
    [Theory]
    [InlineData("stripe", true, true)]
    [InlineData("stripe", false, false)]
    [InlineData("test", true, false)]
    [InlineData("pay-later", true, true)]
    [InlineData("pay-later", false, false)]
    public void APaymentWithoutAMode_FollowsTheGateways(string provider, bool stripeIsLive, bool expected)
    {
        // Arrange
        var terms = Create(Mode("stripe", stripeIsLive ? GatewayMode.Live : GatewayMode.Testing), Mode("test", GatewayMode.Testing));

        // Act
        var isLive = terms.IsLivePayment(provider);

        // Assert
        Assert.Equal(expected, isLive);
    }

    [Fact]
    public void APaymentInAStoreWithoutGateways_IsForRealMoney()
    {
        // Act & Assert
        Assert.True(Create().IsLivePayment("pay-later"));
        Assert.False(Create().TakesLivePayments());
    }

    [Fact]
    public void ANewVersion_IsNotApproved_UntilSomebodyApprovesIt()
    {
        // Arrange
        var document = new WaiverDocument { Versions = [new WaiverDocumentVersion { Number = 1, Body = "One" }] };

        // Act
        var never = SoldSiteTerms.IsApproved(document);
        document.Put(new SiteTermsMetadata { AskBuyers = true, ApprovedVersion = 1 });
        var approved = SoldSiteTerms.IsApproved(document);
        document.Versions.Add(new WaiverDocumentVersion { Number = 2, Body = "Two" });
        var changed = SoldSiteTerms.IsApproved(document);

        // Assert
        Assert.Equal((false, true, false), (never, approved, changed));
    }

    private static SoldSiteTerms Create(params ICheckoutGatewayModeProvider[] modes)
        => new(null, null, null, null, modes, null, null, Options.Create(new DocumentJsonSerializerOptions()), null, null);

    private static ICheckoutGatewayModeProvider Mode(string key, GatewayMode mode)
        => Mock.Of<ICheckoutGatewayModeProvider>(provider => provider.Key == key && provider.Mode == mode);
}
