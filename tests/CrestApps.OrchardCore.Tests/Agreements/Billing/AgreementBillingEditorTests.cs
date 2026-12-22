using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing.Drivers;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.ViewModels;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Security;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// The Billing card of the agreement editor: how an agreement is collected and from when are changed only by those who may
/// issue invoices, whatever is posted, and a copy of an agreement chooses neither.
/// </summary>
public sealed class AgreementBillingEditorTests
{
    [Theory]
    [InlineData(false, AgreementCollectionMode.AutoPay, "2026-11-13", 1)]
    [InlineData(false, AgreementCollectionMode.Manual, "2020-01-01", 1)]
    [InlineData(false, AgreementCollectionMode.Manual, "2026-11-13", 0)]
    [InlineData(true, AgreementCollectionMode.AutoPay, "2020-01-01", 0)]
    public async Task TheCollectionAndTheFirstDay_AreChangedOnlyByWhoMayIssueInvoices(bool mayIssue, AgreementCollectionMode mode, string from, int warnings)
    {
        // Arrange (billed from 13 November, by hand; nothing is billed yet)
        var notifier = new RecordingNotifier();
        await using var kit = await CreateAsync(configure: services =>
        {
            AddPage(services, notifier);
            services.AddSingleton(Allowing(mayIssue ? InvoicingPermissions.IssueInvoices.Name : InvoicingPermissions.ViewInvoices.Name));
            services.AddSingleton(Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == new DefaultHttpContext()));
        });
        var agreement = await kit.CreateAgreementAsync(item => item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.Manual, BillFrom = new DateOnly(2026, 11, 13) }));
        var day = DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture);
        var updater = new FakeUpdateModel(new AgreementBillingTermsViewModel { CollectionMode = mode, BillFrom = day });

        // Act
        await kit.RunAsync(async services =>
        {
            var driver = ActivatorUtilities.CreateInstance<AgreementBillingDisplayDriver>(services);

            return await driver.UpdateAsync(agreement, new UpdateEditorContext(null, string.Empty, false, string.Empty, null, null, updater));
        });

        // Assert
        Assert.True(agreement.TryGet<AgreementBillingTerms>(out var terms));
        Assert.Equal(0, updater.ModelState.ErrorCount);
        Assert.Equal(warnings, notifier.Entries.Count(entry => entry.Type == NotifyType.Warning));
        Assert.Equal(
            mayIssue ? (mode, day) : (AgreementCollectionMode.Manual, new DateOnly(2026, 11, 13)),
            (terms.CollectionMode.Value, terms.BillFrom.Value));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThePriceOfAPlan_IsShownOnlyToWhoMaySeePrices(bool maySeePrices)
    {
        // Arrange
        await using var kit = await CreateAsync(configure: services =>
        {
            AddPage(services, new RecordingNotifier());
            services.AddSingleton(Allowing(maySeePrices ? AgreementsPermissions.ViewAgreementFinancials.Name : InvoicingPermissions.ViewInvoices.Name));
            services.AddSingleton(Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == new DefaultHttpContext()));
        });
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var record = await kit.FindAsync(agreement.ItemId);
        var model = new AgreementBillingStatusViewModel();

        // Act
        await kit.RunAsync(async services =>
        {
            await ActivatorUtilities.CreateInstance<AgreementBillingDisplayDriver>(services).FillAsync(model, agreement, record);

            return true;
        });

        // Assert
        var plan = Assert.Single(model.Plans);
        Assert.Equal(maySeePrices ? 300m : null, plan.Total);
        Assert.Equal(new DateOnly(2026, 12, 1), plan.NextRunDate);
    }

    // Changing the account and choosing automatically in one save is a choice for the new account; leaving automatically as
    // it was isn't, and neither is what someone who may not issue invoices posts.
    [Theory]
    [InlineData(true, AgreementCollectionMode.Manual, true)]
    [InlineData(true, AgreementCollectionMode.AutoPay, false)]
    [InlineData(false, AgreementCollectionMode.Manual, false)]
    [InlineData(false, AgreementCollectionMode.AutoPay, false)]
    public async Task AutomaticallyIsChosenForOneAccount(bool mayIssue, AgreementCollectionMode before, bool expected)
    {
        // Arrange (a draft, whose account the page changes with the same save)
        await using var kit = await CreateAsync(configure: services =>
        {
            AddPage(services, new RecordingNotifier());
            services.AddSingleton(Allowing(mayIssue ? InvoicingPermissions.IssueInvoices.Name : InvoicingPermissions.ViewInvoices.Name));
            services.AddSingleton(Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == new DefaultHttpContext()));
        });
        kit.SetCard(true);
        kit.SetCard(true, account: "account-2");
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Status = AgreementStatus.Draft;
            item.Additions = [Line()];
            item.Put(new AgreementBillingTerms { CollectionMode = before });
        });
        var updater = new FakeUpdateModel(new AgreementBillingTermsViewModel { CollectionMode = AgreementCollectionMode.AutoPay });

        // Act
        await kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var edited = await manager.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
            edited.AccountId = "account-2";
            await ActivatorUtilities.CreateInstance<AgreementBillingDisplayDriver>(services).UpdateAsync(edited, new UpdateEditorContext(null, string.Empty, false, string.Empty, null, null, updater));
            await manager.UpdateAsync(edited, cancellationToken: TestContext.Current.CancellationToken);

            return true;
        });
        var saved = (await kit.FindAgreementAsync(agreement.ItemId)).TryGet<AgreementBillingTerms>(out var terms) ? terms.CollectionMode : null;
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Activate);
        await kit.TellAsync();

        // Assert
        Assert.Equal(expected ? AgreementCollectionMode.AutoPay : AgreementCollectionMode.Manual, saved);
        Assert.Equal(expected ? ["card-2"] : [], kit.Harness.ChargedCards);
    }

    // A change that takes effect earlier bills the past, which charges the customer of an agreement collected automatically.
    [Theory]
    [InlineData(false, true, "2026-11-01", false)]
    [InlineData(true, true, "2026-11-01", true)]
    [InlineData(false, false, "2026-11-01", true)]
    [InlineData(false, true, null, true)]
    [InlineData(false, true, "2026-11-13", true)]
    public async Task AChangeThatTakesEffectEarlier_NeedsPermissionToIssueInvoices_WhileTheAgreementIsCharged(bool mayIssue, bool isAutomatic, string from, bool expected)
    {
        // Arrange (today is 13 November)
        await using var kit = await CreateAsync(configure: services =>
        {
            services.AddSingleton(Allowing(mayIssue ? InvoicingPermissions.IssueInvoices.Name : AgreementsPermissions.ManageAgreements.Name));
            services.AddSingleton(Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == new DefaultHttpContext()));
        });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Entitlements = [new() { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
            item.Put(new AgreementBillingTerms { CollectionMode = isAutomatic ? AgreementCollectionMode.AutoPay : AgreementCollectionMode.Manual });
        });

        // Act
        var result = await kit.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().AmendAsync(
            agreement.ItemId,
            item => item.Entitlements[0].OverageRate = 120m,
            "Agreed",
            from is null ? null : DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture),
            TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(expected, result.Succeeded);
        Assert.Equal(expected ? 120m : null, Assert.Single((await kit.FindAgreementAsync(agreement.ItemId)).Entitlements).OverageRate);
    }

    [Fact]
    public async Task TheCard_ListsWhatIsCollectedByHand_AndWhatWaits()
    {
        // Arrange (the first account owes November; December's invoice of the second is disputed; the agreement ended, and
        // three hours were logged while its renewal waits for a signature)
        await using var kit = await CreateAsync(configure: services =>
        {
            AddPage(services, new RecordingNotifier());
            services.AddSingleton(Allowing(InvoicingPermissions.ViewInvoices.Name));
            services.AddSingleton(Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == new DefaultHttpContext()));
        });
        kit.SetCard(true, account: "account-2");
        AgreementEntitlement[] hours = [new() { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 12, 5);
            item.Additions = [Line()];
            item.Entitlements = [.. hours];
        });
        await kit.ChangeAsync(agreement.ItemId, item => item.AccountId = "account-2");
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);
        var (first, second) = (await kit.InvoicesAsync()) is [var one, var two] ? (one, two) : default;
        await kit.Harness.OnLedgerAsync(ledger => ledger.SetRemindersPausedAsync(second.TransactionId, true, TestContext.Current.CancellationToken));
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        var renewal = await kit.CreateAgreementAsync(item =>
        {
            item.AccountId = "account-2";
            item.StartDate = new DateOnly(2026, 12, 6);
            item.Status = AgreementStatus.PendingSignature;
            item.ParentAgreementId = agreement.ItemId;
            item.Entitlements = [.. hours];
        });
        await kit.ChangeAsync(agreement.ItemId, item => item.RenewedById = renewal.ItemId);
        kit.Usage.Add((renewal.ItemId, new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc), 180));
        kit.Now = new DateTime(2026, 12, 8, 9, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        await kit.SyncAsync(agreement.ItemId);

        // Act
        var model = new AgreementBillingStatusViewModel();
        await kit.RunAsync(async services =>
        {
            await ActivatorUtilities.CreateInstance<AgreementBillingDisplayDriver>(services).FillAsync(model, await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken), await services.GetRequiredService<IAgreementBillingService>().FindAsync(agreement.ItemId, TestContext.Current.CancellationToken));

            return true;
        });

        // Assert
        Assert.Equal([first.ItemId], model.OtherAccountInvoices.Select(invoice => invoice.ItemId));
        Assert.Equal([second.ItemId], model.PausedInvoices.Select(invoice => invoice.ItemId));
        Assert.Equal((renewal.ItemId, 3m), (model.PendingRenewal?.ItemId, model.WaitingHours));
        Assert.Empty(kit.Harness.ChargedCards);
    }

    // The copy made by the list's action never opens the editor, so the editor's permission can't guard it.
    [Fact]
    public async Task ACopy_StartsOnTheSitesDefault_AndARenewalGoesOnAsItWas()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay });
        });

        // Act
        var parts = await kit.RunAsync(services => Task.FromResult(services.GetServices<IAgreementPartDescriber>().Where(part => !part.IsCopied).Select(part => part.PartName).ToList()));
        var renewed = await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal([nameof(AgreementBillingTerms)], parts);
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
        Assert.True((await kit.FindAgreementAsync(renewed.Created.ItemId)).TryGet<AgreementBillingTerms>(out var terms));
        Assert.Equal(AgreementCollectionMode.AutoPay, terms.CollectionMode);
    }

    private static void AddPage(IServiceCollection services, INotifier notifier)
    {
        services.AddSingleton(notifier);
        services.AddSingleton(typeof(IHtmlLocalizer<>), typeof(PassThroughHtmlLocalizer<>));
    }

    private static IAuthorizationService Allowing(string permission)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                requirements.OfType<PermissionRequirement>().Any(requirement => requirement.Permission.Name == permission)
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        return authorization.Object;
    }
}
