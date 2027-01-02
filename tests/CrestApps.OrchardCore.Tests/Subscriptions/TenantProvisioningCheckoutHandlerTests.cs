using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Handlers;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Json;
using OrchardCore.Setup.Services;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// A completed checkout records the site to create, and which subscription it was sold with.
/// </summary>
public sealed class TenantProvisioningCheckoutHandlerTests
{
    /// <summary>
    /// A checkout starts a subscription for each billing interval. The site goes by the one that bills its plan, whichever is
    /// found first, or by the first when none does.
    /// </summary>
    [Theory]
    [InlineData("plan-v1", "site")]
    [InlineData("another-line", "support")]
    public async Task TheSite_BelongsToTheSubscriptionThatBillsItsPlan(string lineOfSite, string expected)
    {
        // Arrange
        var session = new CheckoutSession { SessionId = "session-1", OwnerId = "buyer-1" };
        session.SavedSteps[SubscriptionConstants.StepKey.TenantProvisioning] = new JsonObject { ["TenantName"] = "bluebird", ["ProtectedAdminPassword"] = "protected" };
        var subscriptions = new InMemorySubscriptionStore(
            new Subscription { ItemId = "support", CheckoutSessionId = "session-1", ReferenceVersionId = "plan-v1", Lines = [new SubscriptionLine { ItemId = "support-line" }] },
            new Subscription { ItemId = "site", CheckoutSessionId = "session-1", ReferenceVersionId = "plan-v1", Lines = [new SubscriptionLine { ItemId = lineOfSite }] });
        var jobs = new InMemoryTenantProvisioningJobStore();
        var handler = new TenantProvisioningCheckoutHandler(
            Mock.Of<IShellHost>(),
            Mock.Of<ISetupService>(),
            Mock.Of<IContentManager>(),
            jobs,
            new SubscriptionManager(subscriptions, [], NullLogger<CatalogManager<Subscription>>.Instance),
            new FakePaymentProviderResolver(),
            new TestClock(new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc)),
            NullLogger<TenantProvisioningCheckoutHandler>.Instance,
            Options.Create(new DocumentJsonSerializerOptions()),
            new PassThroughStringLocalizer<TenantProvisioningCheckoutHandler>());

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(session)));

        // Assert
        Assert.Equal(expected, Assert.Single(jobs.Jobs).SubscriptionId);
    }
}
