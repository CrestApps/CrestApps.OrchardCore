using System.Security.Claims;
using CrestApps.OrchardCore.Agreements.Drivers;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using static CrestApps.OrchardCore.Tests.Agreements.AgreementPeriodsTests;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// What the editor's cards tell before something is done, or when something is missing: the automatic renewal a cancel
/// turns off, until when late work is recorded, and a currency that was never given.
/// </summary>
public sealed class AgreementCardTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheLifecycleCard_NamesTheAgreementThatNoLongerRenews(bool renewsOnItsOwn)
    {
        // Arrange: a renewal that hasn't started.
        await using var kit = await CreateKitAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Support";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2025, 12, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = renewsOnItsOwn, TermMonths = 12 };
        });
        var renewed = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken));

        // Act
        var renewal = await BuildAsync<AgreementLifecycleDisplayDriver, AgreementLifecycleViewModel>(kit, renewed.Created.ItemId);
        var first = await BuildAsync<AgreementLifecycleDisplayDriver, AgreementLifecycleViewModel>(kit, agreement.ItemId);
        kit.Now = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        var started = await BuildAsync<AgreementLifecycleDisplayDriver, AgreementLifecycleViewModel>(kit, renewed.Created.ItemId);
        kit.Now = AgreementsTests.Noon;
        var canceled = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(renewed.Created.ItemId, AgreementAction.Cancel, TestContext.Current.CancellationToken));

        // Assert: what the card says is what canceling does.
        Assert.Equal(renewsOnItsOwn ? agreement.Number : null, renewal.NoLongerRenews);
        Assert.Null(first.NoLongerRenews);
        Assert.Equal(renewed.Created.Number, first.RenewalCanceledToo);
        Assert.Null(started.NoLongerRenews);
        Assert.Equal(renewal.NoLongerRenews, canceled.NoLongerRenews?.Number);
    }

    [Theory]
    [InlineData(null, new[] { "", "America/Anchorage" }, "")]
    [InlineData("Europe/Paris", new[] { "Europe/Paris", "America/Anchorage" }, "Europe/Paris")]
    public async Task TheTimeZone_IsShownAsNotSet_OnlyWhenItIsNot(string stored, string[] expected, string chosen)
    {
        // Arrange: one without a time zone, as an import leaves it.
        await using var kit = await CreateKitAsync();
        var agreement = await kit.CreateAsync(item => (item.Name, item.TimeZoneId) = ("Support", stored));

        // Act
        var model = await BuildAsync<AgreementDisplayDriver, AgreementViewModel>(kit, agreement.ItemId);

        // Assert: a browser posts the first choice when none is selected.
        Assert.Equal(expected, model.TimeZones.Select(option => option.Value));
        Assert.Equal(chosen, Assert.Single(model.TimeZones, option => option.Selected).Value);
    }

    [Fact]
    public async Task TheEntitlementsCard_TellsUntilWhenLateWorkIsRecorded()
    {
        // Arrange: an agreement of November, settled in December.
        await using var kit = await CreateKitAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Support";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 11, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
        });
        kit.Now = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();

        // Act: on the last day, and the day after.
        kit.Now = new DateTime(2027, 2, 28, 12, 0, 0, DateTimeKind.Utc);
        var onTheLastDay = await BuildAsync<AgreementEntitlementsDisplayDriver, AgreementEntitlementsViewModel>(kit, agreement.ItemId);
        kit.Now = new DateTime(2027, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        var after = await BuildAsync<AgreementEntitlementsDisplayDriver, AgreementEntitlementsViewModel>(kit, agreement.ItemId);

        // Assert
        Assert.Equal((new DateOnly(2027, 2, 28), null), (onTheLastDay.LateWorkUntil, after.LateWorkUntil));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("USD", false)]
    public async Task TheGeneralCard_SaysThatTheCurrencyIsMissing(string currency, bool missing)
    {
        // Arrange: stored without its rules being asked, as a version of the site before them did.
        await using var kit = await CreateKitAsync();
        var agreement = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var item = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            item.Name = "Support";
            item.Currency = currency;
            item.Additions = [new AgreementAddition { Id = "ws", Description = "Workstations", UnitPrice = 25m }];
            await manager.CreateAsync(item, TestContext.Current.CancellationToken);

            return item;
        });

        // Act
        var model = await BuildAsync<AgreementDisplayDriver, AgreementViewModel>(kit, agreement.ItemId);

        // Assert
        Assert.Equal((currency, missing), (model.Currency, model.CurrencyIsMissing));
    }

    [Theory]
    [InlineData(true, "USD", true, "EUR", false)]
    [InlineData(false, "USD", true, "USD", true)]
    [InlineData(false, "USD", false, "EUR", false)]
    [InlineData(false, null, true, "EUR", false)]
    public async Task TheCurrencyOfPrices_ChangesOnlyForSomeoneWhoSeesMoney(bool seesMoney, string stored, bool hasLine, string expected, bool kept)
    {
        // Arrange
        await using var kit = await CreateKitAsync(seesMoney);
        var id = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var item = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            item.Name = "Support";
            item.Currency = stored;
            item.Additions = hasLine ? [new AgreementAddition { Id = "ws", Description = "Workstations", UnitPrice = 25m }] : [];
            await manager.CreateAsync(item, TestContext.Current.CancellationToken);

            return item.ItemId;
        });

        // Act
        var model = await BuildAsync<AgreementDisplayDriver, AgreementViewModel>(kit, id);
        var currency = await kit.Harness.RunAsync(async services =>
        {
            var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(id, TestContext.Current.CancellationToken);
            await ((IDisplayDriver<Agreement>)ActivatorUtilities.CreateInstance<AgreementDisplayDriver>(services)).UpdateEditorAsync(agreement, PostedFormUpdateModel.CreateContext(new AgreementViewModel { Name = "Support", Currency = "eur" }));

            return agreement.Currency;
        }, commit: false);

        // Assert
        Assert.Equal((expected, kept), (currency, model.CurrencyIsKept));
    }

    [Theory]
    [InlineData(true, "USD", true, "EUR", false)]
    [InlineData(false, "USD", true, "USD", true)]
    [InlineData(false, "USD", false, "EUR", false)]
    [InlineData(false, null, false, "EUR", false)]
    public async Task ANewAgreementWithPricesOfItsType_KeepsTheirCurrency_ForSomeoneWhoDoesNotSeeMoney(bool seesMoney, string currency, bool hasLine, string expected, bool kept)
    {
        // Arrange: as a type, or the agreement it copies, made it.
        await using var kit = await CreateKitAsync(seesMoney);

        // Act
        var (saved, model) = await kit.Harness.RunAsync(async services =>
        {
            var agreement = await services.GetRequiredService<IAgreementManager>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            agreement.Currency = currency;
            agreement.Additions = hasLine ? [new AgreementAddition { Id = "ws", Description = "Workstations", UnitPrice = 25m }] : [];
            var result = await ((IDisplayDriver<Agreement>)ActivatorUtilities.CreateInstance<AgreementDisplayDriver>(services)).UpdateEditorAsync(agreement, PostedFormUpdateModel.CreateContext(new AgreementViewModel { Name = "Support", Currency = "eur" }, isNew: true));
            agreement.Additions = [new AgreementAddition { Id = "srv", Description = "Servers", UnitPrice = 90m }];

            return (agreement.Currency, Assert.Single(await DisplayResultModels.BuildAsync<AgreementViewModel>(result)));
        }, commit: false);

        // Assert: what was posted with it doesn't lock the field when the form comes back.
        Assert.Equal((expected, kept), (saved, model.CurrencyIsKept));
    }

    [Theory]
    [InlineData(true, "rate", "EUR")]
    [InlineData(false, "rate", "USD")]
    [InlineData(false, "line", "USD")]
    [InlineData(false, "none", "EUR")]
    public async Task TheCurrencyOfATypesPrices_ChangesOnlyForSomeoneWhoSeesMoney(bool seesMoney, string price, string expected)
    {
        // Arrange
        await using var kit = await CreateKitAsync(seesMoney);
        var type = new AgreementType
        {
            Name = "Support",
            Currency = "USD",
            Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, OverageRate = price == "rate" ? 150m : null }],
            Additions = price == "line" ? [new AgreementAddition { Id = "ws", Description = "Workstations", UnitPrice = 25m }] : [],
        };

        // Act
        await kit.Harness.RunAsync(
            async services => await ((IDisplayDriver<AgreementType>)ActivatorUtilities.CreateInstance<AgreementTypeDisplayDriver>(services)).UpdateEditorAsync(type, PostedFormUpdateModel.CreateContext(new AgreementTypeViewModel { Name = "Support", Currency = "eur" })),
            commit: false);

        // Assert
        Assert.Equal(expected, type.Currency);
    }

    private static async Task<TModel> BuildAsync<TDriver, TModel>(AgreementsTests.Kit kit, string id)
        where TDriver : IDisplayDriver<Agreement>
        where TModel : class
    {
        var agreement = await FindAsync(kit, id);

        return await kit.Harness.RunAsync(
            async services => Assert.Single(await DisplayResultModels.BuildAsync<TModel>(await ActivatorUtilities.CreateInstance<TDriver>(services).BuildEditorAsync(agreement, PostedFormUpdateModel.CreateContext(null, isNew: false)))),
            commit: false);
    }

    private static Task<AgreementsTests.Kit> CreateKitAsync(bool seesMoney = true)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>())).ReturnsAsync(seesMoney ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        var timeZones = new Mock<ITimeZoneSelectListProvider>();
        timeZones.Setup(provider => provider.GetTimeZoneSelectListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new("America/Anchorage", "Alaska")]);

        return AgreementsTests.Kit.CreateAsync(services => services
            .AddSingleton(authorization.Object)
            .AddSingleton(timeZones.Object)
            .AddSingleton<IStringLocalizerFactory, SourceTextLocalizerFactory>()
            .AddSingleton(Mock.Of<IContentManager>())
            .AddSingleton(Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == new DefaultHttpContext())));
    }
}
