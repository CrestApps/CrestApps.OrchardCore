using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Entities;
using OrchardCore.Security;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Accounts;

/// <summary>
/// Account health: the weighted average of the signals present, no score without a signal, a child account the viewer
/// may not view kept off its parent's roll-up, and "the account manager" resolved through the account team.
/// </summary>
public sealed class AccountHealthTests
{
    [Fact]
    public async Task Score_WeightedAverageOfPresentSignals()
    {
        // Arrange: open tickets 40 (weight 1, the default), targets 100 (weight 3), satisfaction absent.
        var provider = Provider(
            new AccountHealthSignal("tickets.open", "Open tickets", 40, "6 tickets open"),
            new AccountHealthSignal("tickets.targets", "Targets", 100, "9 of 9 met"));
        var service = Service([provider], new Dictionary<string, int> { ["tickets.targets"] = 3, ["tickets.satisfaction"] = 5 });

        // Act
        var health = await service.GetHealthAsync("acc-1", TestSecurity.User("pat"), TestContext.Current.CancellationToken);

        // Assert: (40 * 1 + 100 * 3) / 4 = 85; the absent satisfaction signal's weight counts for nothing.
        Assert.Equal(85, health.Score);
        Assert.Equal(2, health.Signals.Count);
    }

    [Fact]
    public async Task Score_EqualWeightsByDefault_AndZeroWeightLeavesASignalOut()
    {
        // Arrange
        var provider = Provider(
            new AccountHealthSignal("a", "A", 20, string.Empty),
            new AccountHealthSignal("b", "B", 81, string.Empty),
            new AccountHealthSignal("c", "C", 0, string.Empty));

        // Act
        var equal = await Service([provider], []).GetHealthAsync("acc-1", TestSecurity.User("pat"), TestContext.Current.CancellationToken);
        var withoutC = await Service([provider], new Dictionary<string, int> { ["c"] = 0 }).GetHealthAsync("acc-1", TestSecurity.User("pat"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(34, equal.Score);
        Assert.Equal(51, withoutC.Score);
    }

    [Fact]
    public async Task Score_NoSignals_Null()
    {
        // Arrange
        var service = Service([Provider()], []);

        // Act
        var health = await service.GetHealthAsync("acc-1", TestSecurity.User("pat"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(health.Score);
        Assert.Empty(health.Signals);
    }

    [Fact]
    public async Task Score_FailingProvider_LeftOut()
    {
        // Arrange
        var failing = new Mock<IAccountHealthSignalProvider>();

        failing.Setup(provider => provider.GetSignalsAsync(It.IsAny<string>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("down"));

        var service = Service([failing.Object, Provider(new AccountHealthSignal("a", "A", 70, string.Empty))], []);

        // Act
        var health = await service.GetHealthAsync("acc-1", TestSecurity.User("pat"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(70, health.Score);
    }

    [Fact]
    public async Task RollUp_HidesChildWithoutPermission()
    {
        // Arrange
        var visible = Account("child-visible", "Contoso East");
        var hidden = Account("child-hidden", "Contoso West");
        var children = new FixedChildAccounts("parent", visible, hidden);

        var authorization = new Mock<IAuthorizationService>();

        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements) =>
                resource is ContentItem item && item.ContentItemId == visible.ContentItemId
                && requirements.OfType<PermissionRequirement>().All(requirement => requirement.Permission.Name == CommonPermissions.ViewContent.Name)
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        var health = Service([Provider(new AccountHealthSignal("a", "A", 60, "2 tickets open"))], []);
        var rollUp = new AccountRollUpService(children, authorization.Object, health);

        // Act
        var rows = await rollUp.GetChildrenAsync("parent", TestSecurity.User("pat"), TestContext.Current.CancellationToken);

        // Assert
        var row = Assert.Single(rows);

        Assert.Equal("child-visible", row.AccountId);
        Assert.Equal("Contoso East", row.Name);
        Assert.Equal(60, row.Health.Score);
    }

    [Fact]
    public async Task AccountManager_ResolvesToTheOwnersUser_TeamToEveryone()
    {
        // Arrange
        var staff = new Mock<IStaffDirectory>();

        staff.Setup(directory => directory.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<string> ids, CancellationToken _) => ids.ToDictionary(
                id => id,
                id => new StaffMember { ItemId = id, UserId = id == "staff-nouser" ? null : "user-" + id },
                StringComparer.Ordinal));

        var resolver = new AccountTeamResolver(Mock.Of<IContentManager>(), staff.Object);
        var team = new AccountTeamPart { OwnerStaffId = "staff-owner", TeamStaffIds = ["staff-tech", "staff-nouser", "staff-owner"] };

        // Act
        var manager = await resolver.ResolveAsync(team, AccountTeamRole.Manager, TestContext.Current.CancellationToken);
        var everyone = await resolver.ResolveAsync(team, AccountTeamRole.Team, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["user-staff-owner"], manager);
        Assert.Equal(["user-staff-owner", "user-staff-tech"], everyone);
    }

    private sealed class FixedChildAccounts : IAccountChildAccounts
    {
        private readonly string _parentId;
        private readonly ContentItem[] _children;

        public FixedChildAccounts(string parentId, params ContentItem[] children)
        {
            _parentId = parentId;
            _children = children;
        }

        public Task<IReadOnlyList<ContentItem>> ListAsync(string parentId, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ContentItem>>(parentId == _parentId ? [.. _children.Take(take)] : []);
    }

    private static ContentItem Account(string id, string name)
    {
        var item = new ContentItem { ContentItemId = id, ContentType = "Account", DisplayText = name };

        item.Weld<AccountPart>();

        return item;
    }

    private static IAccountHealthSignalProvider Provider(params AccountHealthSignal[] signals)
    {
        var provider = new Mock<IAccountHealthSignalProvider>();

        provider.Setup(value => value.Describe()).Returns([.. signals.Select(signal => new AccountHealthSignalDescriptor(signal.Key, signal.Name))]);
        provider.Setup(value => value.GetSignalsAsync(It.IsAny<string>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(signals);

        return provider.Object;
    }

    private static AccountHealthService Service(IEnumerable<IAccountHealthSignalProvider> providers, Dictionary<string, int> weights)
    {
        var site = new SiteSettings();

        site.Put(new AccountHealthSettings { Weights = weights });

        var siteService = new Mock<ISiteService>();

        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        return new AccountHealthService(providers, siteService.Object, NullLogger<AccountHealthService>.Instance);
    }
}
