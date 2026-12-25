using System.Reflection;
using CrestApps.OrchardCore.Accounts.B2B;
using CrestApps.OrchardCore.Accounts.B2B.Controllers;
using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Controllers;
using CrestApps.OrchardCore.Marketing;
using CrestApps.OrchardCore.Marketing.Controllers;
using CrestApps.OrchardCore.Memberships;
using CrestApps.OrchardCore.Memberships.Controllers;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// RL-3 (review): the OCI punchout start signs a buyer in with an account's key, and the unsubscribe page acts on a
/// token anyone can send, and neither was in a request group, so neither had a limit under Orchard Core's Rate Limits.
/// </summary>
public sealed class GuestTokenRouteRateLimitGroupTests
{
    [Fact]
    public void ThePunchoutStart_IsInItsRequestGroup()
        => Assert.Equal(new[] { B2BAccountsConstants.PunchoutRateLimitGroup }, GroupsOf(typeof(PunchoutController), nameof(PunchoutController.Start)));

    [Fact]
    public void JoiningAWaitlist_IsInItsRequestGroup()
        => Assert.Equal(new[] { BookingsConstants.WaitlistRateLimitGroup }, GroupsOf(typeof(BookingWaitlistController), nameof(BookingWaitlistController.Join)));

    [Theory]
    [InlineData(nameof(AccountMembershipsController.AddPerson))]
    [InlineData(nameof(AccountMembershipsController.RemovePerson))]
    public void ChangingThePeopleOfAMembership_IsInItsRequestGroup(string action)
        => Assert.Equal(new[] { MembershipsConstants.PeopleRateLimitGroup }, GroupsOf(typeof(AccountMembershipsController), action));

    [Fact]
    public void BothUnsubscribeActions_AreInTheirRequestGroup()
    {
        var actions = typeof(UnsubscribeController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => method.Name is nameof(UnsubscribeController.Index) or nameof(UnsubscribeController.IndexPost))
            .ToArray();

        Assert.Equal(2, actions.Length);
        Assert.All(actions, action => Assert.Equal(new[] { MarketingConstants.UnsubscribeRateLimitGroup }, action.GetCustomAttribute<RateLimitGroupAttribute>()?.GroupNames ?? Array.Empty<string>()));
    }

    private static IReadOnlyList<string> GroupsOf(Type controller, string action)
        => controller.GetMethod(action, BindingFlags.Public | BindingFlags.Instance)?.GetCustomAttribute<RateLimitGroupAttribute>()?.GroupNames ?? Array.Empty<string>();
}
