using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing.Drivers;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.ViewModels;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Security;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// The Billing card of the agreement editor: how an agreement is collected and from when are changed only by those who may
/// issue invoices, whatever is posted.
/// </summary>
public sealed class AgreementBillingEditorTests
{
    [Theory]
    [InlineData(false, AgreementCollectionMode.AutoPay, "2026-11-13", 1)]
    [InlineData(false, AgreementCollectionMode.Manual, "2020-01-01", 1)]
    [InlineData(false, AgreementCollectionMode.Manual, "2026-11-13", 0)]
    [InlineData(true, AgreementCollectionMode.AutoPay, "2020-01-01", 0)]
    public async Task TheCollectionAndTheFirstDay_AreChangedOnlyByWhoMayIssueInvoices(bool mayIssue, AgreementCollectionMode mode, string from, int errors)
    {
        // Arrange (billed from 13 November, by hand; nothing is billed yet)
        await using var kit = await CreateAsync(configure: services =>
        {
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
        Assert.Equal(errors, updater.ModelState.ErrorCount);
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
