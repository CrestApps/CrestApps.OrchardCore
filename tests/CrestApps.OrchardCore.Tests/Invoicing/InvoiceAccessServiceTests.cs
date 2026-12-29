using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// The account scope of invoices: the broad permission sees every account, the narrow one the accounts the user looks
/// after, and anyone else nothing.
/// </summary>
public sealed class InvoiceAccessServiceTests
{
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
