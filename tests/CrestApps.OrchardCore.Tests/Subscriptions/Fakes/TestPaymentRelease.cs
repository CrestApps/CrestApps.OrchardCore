using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Transactions.Services;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Subscriptions.Fakes;

/// <summary>
/// Creates a <see cref="TenantProvisioningPaymentRelease"/> for a store whose customers paid nothing, unless attempts are given.
/// </summary>
internal static class TestPaymentRelease
{
    public static TenantProvisioningPaymentRelease Create(
        ITenantProvisioningJobStore jobs,
        ISubscriptionManager subscriptions,
        IShellHost shellHost,
        IClock clock,
        IPaymentIssueRecorder issues = null,
        Checkout.InMemoryPaymentAttemptStore attempts = null)
        => new(jobs, [], subscriptions, [], issues ?? Mock.Of<IPaymentIssueRecorder>(), TestSoldSitePayments.Create(attempts: attempts), shellHost, clock);
}
