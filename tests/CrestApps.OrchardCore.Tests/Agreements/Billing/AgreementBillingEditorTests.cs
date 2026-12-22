using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing.Drivers;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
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
