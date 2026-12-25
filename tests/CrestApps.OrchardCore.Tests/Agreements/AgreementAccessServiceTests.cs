using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The account scope of agreements and invoices (plan 16.2, PSA lane hardening-2): the broad permission sees every
/// account, the narrow one the accounts the user looks after, and anyone else nothing.
/// </summary>
public sealed class AgreementAccessServiceTests
{
    [Fact]
    public async Task AgreementScope_IsEveryAccount_MyAccounts_OrNothing()
    {
        // Arrange
        await using var harness = await CalendarTestHarness.CreateAsync(configure: null, createSchema: null, indexProviders: [], collections: []);
        var authorization = harness.Services.GetRequiredService<IAuthorizationService>();
        var service = new AgreementAccessService(authorization, [Scopes()]);

        // Act
        var manager = await service.GetScopeAsync(CalendarTestHarness.User("u1", AgreementsPermissions.ManageAgreements.Name), TestContext.Current.CancellationToken);
        var accountManager = await service.GetScopeAsync(CalendarTestHarness.User("u1", AgreementsPermissions.ViewAccountAgreements.Name), TestContext.Current.CancellationToken);
        var noAccounts = await service.GetScopeAsync(CalendarTestHarness.User("u9", AgreementsPermissions.ViewAccountAgreements.Name), TestContext.Current.CancellationToken);
        var other = await service.GetScopeAsync(CalendarTestHarness.User("u1", AgreementsPermissions.ManageAgreementTypes.Name), TestContext.Current.CancellationToken);
        var anonymous = await service.GetScopeAsync(new ClaimsPrincipal(new ClaimsIdentity()), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(manager.All);
        Assert.False(accountManager.All);
        Assert.True(accountManager.Includes("account-a"));
        Assert.False(accountManager.Includes("account-b"));
        Assert.False(noAccounts.All);
        Assert.Empty(noAccounts.AccountIds);
        Assert.Null(other);
        Assert.Null(anonymous);
    }

    [Fact]
    public async Task InvoiceScope_HoldsOnlyTheInvoicesOfMyAccounts()
    {
        // Arrange
        await using var harness = await CalendarTestHarness.CreateAsync(configure: null, createSchema: null, indexProviders: [], collections: []);
        var authorization = harness.Services.GetRequiredService<IAuthorizationService>();
        var service = new InvoiceAccessService(authorization, [Scopes()]);
        var mine = Invoice(PartyKinds.Account, "account-a");
        var theirs = Invoice(PartyKinds.Account, "account-b");
        var aPerson = Invoice(PartyKinds.User, "account-a");

        // Act
        var finance = await service.GetScopeAsync(CalendarTestHarness.User("u1", InvoicingPermissions.IssueInvoices.Name), TestContext.Current.CancellationToken);
        var accountManager = await service.GetScopeAsync(CalendarTestHarness.User("u1", InvoicingPermissions.ViewAccountInvoices.Name), TestContext.Current.CancellationToken);
        var customer = await service.GetScopeAsync(CalendarTestHarness.User("u1", InvoicingPermissions.ViewOwnInvoices.Name), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(finance.All);
        Assert.Null(finance.BillToParties());
        Assert.True(finance.Includes(theirs));
        Assert.True(accountManager.Includes(mine));
        Assert.False(accountManager.Includes(theirs));
        Assert.False(accountManager.Includes(aPerson));
        Assert.Equal([new PartyRef(PartyKinds.Account, "account-a")], accountManager.BillToParties());
        Assert.Null(customer);
        Assert.False(customer.Includes(mine));
    }

    // u1 looks after account A.
    private static IAccountScopeService Scopes()
    {
        var scopes = new Mock<IAccountScopeService>();

        scopes.Setup(value => value.GetAccountIdsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) => (IReadOnlyCollection<string>)(userId == "u1" ? ["account-a"] : Array.Empty<string>()));

        return scopes.Object;
    }

    private static Invoice Invoice(string kind, string id)
        => new() { ItemId = $"{kind}-{id}", BillTo = new DocumentParty { Party = new PartyRef(kind, id) } };
}
