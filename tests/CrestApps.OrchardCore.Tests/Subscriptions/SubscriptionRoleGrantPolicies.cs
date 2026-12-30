using CrestApps.OrchardCore.Users;
using Moq;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// A role policy where a purchase may give any role but the administrator role, and "Site Manager" holds a
/// security-critical permission.
/// </summary>
internal static class SubscriptionRoleGrantPolicies
{
    public const string SecurityCriticalRole = "Site Manager";

    public static IRoleGrantPolicy Create()
    {
        var policy = new Mock<IRoleGrantPolicy>();
        policy.Setup(value => value.IsGrantableAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string role, CancellationToken _) => role != "Administrator");
        policy.Setup(value => value.IsSecurityCriticalAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string role, CancellationToken _) => role == SecurityCriticalRole);

        return policy.Object;
    }
}
