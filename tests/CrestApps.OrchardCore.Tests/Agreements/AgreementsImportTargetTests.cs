using System.Security.Claims;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.ContentTransfer;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Users;
using static CrestApps.OrchardCore.Tests.Agreements.AgreementPeriodsTests;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// An import changes an overage rate only for someone who may see the money of agreements, and says so in the row's
/// result; it refuses an agreement with money and no currency.
/// </summary>
public sealed class AgreementsImportTargetTests
{
    [Theory]
    [InlineData(true, 160)]
    [InlineData(false, 150)]
    public async Task TheOverageRate_IsImported_OnlyForSomeoneWhoSeesMoney(bool seesMoney, double expected)
    {
        // Arrange
        await using var kit = await CreateKitAsync(seesMoney);
        var agreement = await CreateDraftAsync(kit);
        var row = Row(("Amount", "12"), ("OverageRate", "160"));

        // Act
        await ImportAsync(kit, row);
        var entitlement = Assert.Single((await FindAsync(kit, agreement.ItemId)).Entitlements);

        // Assert: the rest of the row is saved, and its result says what wasn't.
        Assert.Equal((720m, (decimal)expected), (entitlement.Amount, entitlement.OverageRate));
        Assert.Equal(!seesMoney, row.Failed);
        Assert.Equal(!seesMoney, row.Error?.Contains("OverageRate was ignored", StringComparison.Ordinal) ?? false);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFileWithoutTheRate_LeavesItAsItIs(bool seesMoney)
    {
        // Arrange
        await using var kit = await CreateKitAsync(seesMoney);
        var agreement = await CreateDraftAsync(kit);
        var row = Row(("Amount", "12"));

        // Act
        await ImportAsync(kit, row);
        var entitlement = Assert.Single((await FindAsync(kit, agreement.ItemId)).Entitlements);

        // Assert
        Assert.False(row.Failed, row.Error);
        Assert.Equal((720m, 150m), (entitlement.Amount, entitlement.OverageRate));
    }

    [Theory]
    [InlineData("USD", "eur", true, "EUR", false)]
    [InlineData("USD", "eur", false, "USD", true)]
    [InlineData("USD", "usd", false, "USD", false)]
    [InlineData(null, "eur", false, "EUR", false)]
    public async Task TheCurrencyOfPrices_IsImported_OnlyForSomeoneWhoSeesMoney(string stored, string given, bool seesMoney, string expected, bool told)
    {
        // Arrange: an agreement with an overage rate.
        await using var kit = await CreateKitAsync(seesMoney);
        var agreement = await CreateDraftAsync(kit);
        await kit.Harness.RunAsync(async services =>
        {
            // Stored without its rules being asked, as a version of the site before them did.
            var manager = services.GetRequiredService<IAgreementManager>();
            var draft = await manager.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
            draft.Currency = stored;
            await manager.UpdateAsync(draft, cancellationToken: TestContext.Current.CancellationToken);

            return true;
        });
        var row = Row(("Amount", "12"), ("Currency", given));

        // Act
        await ImportAsync(kit, row);
        var saved = await FindAsync(kit, agreement.ItemId);

        // Assert: the rest of the row is saved.
        Assert.Equal((expected, 720m), (saved.Currency, Assert.Single(saved.Entitlements).Amount));
        Assert.Equal(told, row.Error?.Contains("Currency was ignored", StringComparison.Ordinal) ?? false);
    }

    [Theory]
    [InlineData(true, "EUR")]
    [InlineData(false, "USD")]
    public async Task ANewAgreementOfAPricedType_KeepsTheTypesCurrency_ForSomeoneWhoDoesNotSeeMoney(bool seesMoney, string expected)
    {
        // Arrange
        await using var kit = await CreateKitAsync(seesMoney);
        await kit.Harness.RunAsync(async services =>
        {
            var types = services.GetRequiredService<IAgreementTypeManager>();
            var type = await types.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            type.Name = "Managed services";
            type.Currency = "USD";
            type.Additions = [new AgreementAddition { Id = "ws", Description = "Workstations", UnitPrice = 25m }];
            await types.CreateAsync(type, TestContext.Current.CancellationToken);

            return true;
        });
        var row = Row(("Type", "Managed services"), ("Amount", "12"), ("StartDate", "2026-11-01"), ("Status", "Draft"), ("Currency", "eur"));

        // Act
        await ImportAsync(kit, row);
        var saved = await kit.Harness.RunAsync(async services => (await services.GetRequiredService<IAgreementManager>().GetAllAsync(TestContext.Current.CancellationToken)).ToList(), commit: false);

        // Assert
        Assert.Equal(expected, Assert.Single(saved).Currency);
        Assert.Equal(!seesMoney, row.Error?.Contains("Currency was ignored", StringComparison.Ordinal) ?? false);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("usd")]
    public async Task ANewAgreementWithARate_NeedsItsCurrency(string currency)
    {
        // Arrange
        await using var kit = await CreateKitAsync(seesMoney: true);
        var row = Row(("Amount", "10"), ("OverageRate", "150"), ("StartDate", "2026-11-01"), ("Currency", currency));

        // Act
        await ImportAsync(kit, row);
        var stored = await kit.Harness.RunAsync(async services => (await services.GetRequiredService<IAgreementManager>().GetAllAsync(TestContext.Current.CancellationToken)).ToList(), commit: false);

        // Assert
        if (currency is null)
        {
            Assert.StartsWith("Enter the currency", row.Error, StringComparison.Ordinal);
            Assert.Empty(stored);
        }
        else
        {
            Assert.False(row.Failed, row.Error);
            Assert.Equal(("USD", AgreementStatus.Active), (Assert.Single(stored).Currency, stored[0].Status));
        }
    }

    private static Task<Agreement> CreateDraftAsync(AgreementsTests.Kit kit)
        => kit.CreateAsync(item =>
        {
            item.Name = "Support";
            item.AccountId = "contoso";
            item.StartDate = new DateOnly(2026, 11, 1);
            item.Entitlements = [new AgreementEntitlement { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 150m }];
        });

    private static ContentTransferImportRow Row(params (string Column, string Value)[] values)
        => new(1, new (string Column, string Value)[] { ("Agreement", "Support"), ("Account", "contoso"), ("Entitlement", "Support hours"), ("EntitlementKind", "Hours"), ("Period", "Month") }
            .Concat(values)
            .Select(value => KeyValuePair.Create(value.Column, value.Value)));

    private static Task<bool> ImportAsync(AgreementsTests.Kit kit, ContentTransferImportRow row)
        => kit.Harness.RunAsync(async services =>
        {
            await ActivatorUtilities.CreateInstance<AgreementsImportTarget>(services).ImportAsync(
                new ContentTransferImportBatch(new ContentTransferEntry { EntryId = "entry-1", UploadedFileName = "agreements.csv", Owner = "user-7" }, [row]),
                TestContext.Current.CancellationToken);

            return true;
        });

    private static Task<AgreementsTests.Kit> CreateKitAsync(bool seesMoney)
    {
        var user = Mock.Of<IUser>(item => item.UserName == "ana");
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-7")], "Test"));
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        users.Setup(manager => manager.FindByIdAsync("user-7")).ReturnsAsync(user);
        var principals = new Mock<IUserClaimsPrincipalFactory<IUser>>();
        principals.Setup(factory => factory.CreateAsync(user)).ReturnsAsync(principal);
        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal asked, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                asked == principal && seesMoney && requirements.OfType<PermissionRequirement>().All(requirement => requirement.Permission.Name == AgreementsPermissions.ViewAgreementFinancials.Name)
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());
        var parties = new Mock<IPartyDirectory>();
        parties.Setup(directory => directory.GetNameAsync(new PartyRef(PartyKinds.Account, "contoso"), It.IsAny<CancellationToken>())).ReturnsAsync("Contoso");

        return AgreementsTests.Kit.CreateAsync(services => services
            .AddSingleton(users.Object)
            .AddSingleton(principals.Object)
            .AddSingleton(authorization.Object)
            .AddSingleton(parties.Object)
            .AddSingleton(Mock.Of<ILocalClock>()));
    }
}
