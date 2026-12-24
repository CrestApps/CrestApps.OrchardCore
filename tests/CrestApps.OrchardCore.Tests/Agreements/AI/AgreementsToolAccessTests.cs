using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements.AI;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Agreements.AI;

/// <summary>
/// Who may call the balance of an agreement: it names the account, so the caller must be allowed to see the account too.
/// </summary>
public sealed class AgreementsToolAccessTests
{
    [Theory]
    [InlineData("ViewAgreements,ViewContent", "northwind", true)]
    [InlineData("ViewAgreements", "northwind", false)]
    [InlineData("ViewContent", "northwind", false)]
    [InlineData("ViewAgreements", "missing", true)]
    public async Task TheBalanceOfAnAccount_NeedsToViewAgreements_AndToViewTheAccount(string held, string accountId, bool expected)
    {
        // Arrange
        var account = new ContentItem { ContentItemId = "northwind", ContentType = "Account", Latest = true };
        account.Weld(new AccountPart());
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync("northwind", VersionOptions.Latest)).ReturnsAsync(account);
        var collection = AgentToolTestContext.CreateServices(authorize: (permission, _) => held.Split(',').Contains(permission.Name));
        collection.AddSingleton(contentManager.Object);
        using var services = collection.BuildServiceProvider();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(GetAgreementBalanceTool.TheName, services, new() { ["accountId"] = accountId });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }
}
