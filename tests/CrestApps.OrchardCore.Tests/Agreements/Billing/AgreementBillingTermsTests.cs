using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// The billing terms of an agreement: checked, carried by its recipe step, and found from an invoice.
/// </summary>
public sealed class AgreementBillingTermsTests
{
    [Fact]
    public async Task Terms_OutsideWhatIsPossible_AreRefused()
    {
        // Arrange
        var validator = new AgreementBillingTermsValidator(new ServiceCollection().BuildServiceProvider(), new PassThroughStringLocalizer<AgreementBillingTermsValidator>());
        var good = Of(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay, BillFrom = new DateOnly(2026, 11, 1) });
        var bad = Of(new AgreementBillingTerms { CollectionMode = (AgreementCollectionMode)9, BillFrom = new DateOnly(2027, 11, 1) });

        // Act
        var none = await validator.ValidateAsync(good, TestContext.Current.CancellationToken);
        var errors = await validator.ValidateAsync(bad, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(none);
        Assert.Equal(2, errors.Count);
    }

    [Fact]
    public void HowAnAgreementIsCollected_TravelsWithIt()
    {
        // Arrange
        var exported = CatalogDeploymentSerializer.Export(Of(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay, BillFrom = new DateOnly(2026, 11, 1) }));

        // Act
        var imported = new Agreement();
        CatalogDeploymentSerializer.Populate(imported, JsonSerializer.SerializeToNode(exported));

        // Assert
        Assert.True(imported.TryGet<AgreementBillingTerms>(out var terms));
        Assert.Equal((AgreementCollectionMode.AutoPay, new DateOnly(2026, 11, 1)), (terms.CollectionMode, terms.BillFrom));
    }

    // As a person writes them in a recipe: by name.
    [Fact]
    public void TheSettings_AreReadByName()
    {
        // Arrange
        var site = new SiteSettings();
        site.Properties[nameof(AgreementBillingSettings)] = new JsonObject { ["DefaultCollectionMode"] = "AutoPay", ["SendInvoices"] = true };

        // Act
        var settings = site.As<AgreementBillingSettings>();

        // Assert
        Assert.Equal((AgreementCollectionMode.AutoPay, true, true), (settings.DefaultCollectionMode, settings.SendInvoices, settings.CreditUnusedDays));
    }

    [Fact]
    public void AnInvoice_NamesTheAgreementsItBills()
    {
        // Arrange
        var invoice = new Invoice();
        invoice.Lines.Add(new DocumentLine { SourceType = AgreementsConstants.RecordKind, SourceId = "a|line:x|Month|Advance|2026-11-01" });
        invoice.Lines.Add(new DocumentLine { SourceType = AgreementsConstants.RecordKind, SourceId = "a|milestone:m" });
        invoice.Lines.Add(new DocumentLine { SourceType = "Charge", SourceId = "c|1" });

        // Act and assert
        Assert.Equal(["a"], AgreementInvoicesObserver.AgreementsOf(invoice));
    }

    private static Agreement Of(AgreementBillingTerms terms)
    {
        var agreement = new Agreement { ItemId = "agreement-1", EndDate = new DateOnly(2027, 10, 31) };
        agreement.Put(terms);

        return agreement;
    }
}
