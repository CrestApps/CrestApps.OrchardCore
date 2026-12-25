using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// The conversion of an accepted estimate's recurring section into an agreement on a real tenant (WP07-T04): Invoicing
/// calls the Agreement Billing target, and converting the same section twice, one after the other or at the same time,
/// makes one agreement.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class EstimateConversionTests
{
    private readonly PsaTestHost _host;

    public EstimateConversionTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task Convert_Twice_Once()
    {
        // Arrange: an accepted estimate whose recurring section names no target, so accepting converts nothing.
        var tenant = await _host.CreateTenantAsync(InvoicingConstants.Features.Estimates, AgreementInvoicingConstants.Features.Area);
        var estimateId = await AcceptedQuoteAsync(_host, tenant, conversionTarget: null);

        // Act: twice at the same time, then once more.
        var parallel = await Task.WhenAll(
            _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().ConvertSectionAsync(estimateId, "recurring", AgreementInvoicingConstants.DraftAgreementTarget, TestContext.Current.CancellationToken)),
            _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().ConvertSectionAsync(estimateId, "recurring", AgreementInvoicingConstants.DraftAgreementTarget, TestContext.Current.CancellationToken)));
        var again = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().ConvertSectionAsync(estimateId, "recurring", AgreementInvoicingConstants.DraftAgreementTarget, TestContext.Current.CancellationToken));
        var agreements = await AgreementsOfAsync(_host, tenant);

        // Assert
        var agreement = Assert.Single(agreements);
        Assert.All(parallel.Append(again), result => Assert.True(result.Succeeded || result.Errors.Count == 1, string.Join(" ", result.Errors)));
        Assert.Equal(AgreementsConstants.RecordKind + ":" + agreement.ItemId, again.Conversion.TargetRef);
        Assert.True(again.AlreadyDone);
        Assert.Equal((AgreementStatus.Draft, "acc-msp", 2), (agreement.Status, agreement.AccountId, agreement.Additions.Count));
        Assert.Equal((AdditionFrequency.Month, 10m, 75m, 40m), (agreement.Additions[0].Frequency, agreement.Additions[0].Quantity, agreement.Additions[0].UnitPrice, agreement.Additions[0].UnitCost));
        Assert.Equal(AdditionFrequency.Year, agreement.Additions[1].Frequency);
    }

    [Fact]
    public async Task Convert_KeepsTheQuotesDiscounts()
    {
        // Arrange: workstation support at 10% off the line, and 5% off the whole quote.
        var tenant = await _host.CreateTenantAsync(InvoicingConstants.Features.Estimates, AgreementInvoicingConstants.Features.Area);
        var estimateId = await AcceptedQuoteAsync(_host, tenant, conversionTarget: null, estimate =>
        {
            estimate.Lines.Single(line => line.Id == "ws").DiscountPercent = 10m;
            estimate.Charges = [new DocumentCharge { Id = "loyalty", Kind = DocumentChargeKind.Discount, Name = "Loyalty", Percent = 5m }];
        });

        // Act
        var converted = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().ConvertSectionAsync(estimateId, "recurring", AgreementInvoicingConstants.DraftAgreementTarget, TestContext.Current.CancellationToken));
        var agreement = Assert.Single(await AgreementsOfAsync(_host, tenant));

        // Assert: 75.00 less 10% is 67.50 a workstation, as the quote's monthly total showed it; the quote's discount
        // is taken off its one-time lines only, as its recurring totals are worked out without it.
        Assert.True(converted.Succeeded, string.Join(" ", converted.Errors));
        Assert.Equal(67.5m, agreement.Additions[0].UnitPrice);
        Assert.Equal(1200m, agreement.Additions[1].UnitPrice);
    }

    /// <summary>
    /// Creates, sends and accepts a quote for the account <c>acc-msp</c> with one-time hardware and a recurring section
    /// <c>recurring</c> of workstation support (10 x 75.00 a month, costing 40.00) and backup (1,200.00 a year).
    /// </summary>
    internal static async Task<string> AcceptedQuoteAsync(PsaTestHost host, PsaTenant tenant, string conversionTarget, Action<Estimate> configure = null)
    {
        var estimateId = await host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var estimate = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            estimate.Currency = "USD";
            estimate.BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, "acc-msp"), Contact = new() { Name = "Fabrikam Ltd." } };
            estimate.Lines =
            [
                new DocumentLine { Id = "fw", Kind = DocumentLineKind.Item, Name = "Firewall", Quantity = 1m, UnitPrice = 900m },
                new DocumentLine { Id = "recurring", Kind = DocumentLineKind.Section, Name = "Managed services", Quantity = 0m, EstimateOptions = conversionTarget is null ? null : new EstimateLineOptions { ConversionTarget = conversionTarget } },
                new DocumentLine { Id = "ws", Kind = DocumentLineKind.Recurring, Name = "Workstation support", Quantity = 10m, UnitPrice = 75m, EstimateOptions = new EstimateLineOptions { UnitCost = 40m, Recurrence = new EstimateRecurrence { Frequency = EstimateRecurringFrequency.Month, TermMonths = 12 } } },
                new DocumentLine { Id = "backup", Kind = DocumentLineKind.Recurring, Name = "Backup", Quantity = 1m, UnitPrice = 1200m, EstimateOptions = new EstimateLineOptions { Recurrence = new EstimateRecurrence { Frequency = EstimateRecurringFrequency.Year } } },
            ];
            configure?.Invoke(estimate);

            await manager.CreateAsync(estimate, TestContext.Current.CancellationToken);

            return estimate.ItemId;
        });

        var sent = await host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().SendAsync(estimateId, TestContext.Current.CancellationToken));
        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));

        var accepted = await host.InTenantAsync(tenant, async services => await services.GetRequiredService<IEstimateCommandService>().AcceptAsync(estimateId, new EstimateAcceptanceRequest
        {
            Name = "Pat Doe",
            IpAddress = "203.0.113.9",
            Today = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow),
        }, TestContext.Current.CancellationToken));
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));

        return estimateId;
    }

    internal static Task<List<Agreement>> AgreementsOfAsync(PsaTestHost host, PsaTenant tenant)
        => host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IAgreementManager>().GetAllAsync(TestContext.Current.CancellationToken))
            .Where(agreement => agreement.AccountId == "acc-msp")
            .ToList());
}
