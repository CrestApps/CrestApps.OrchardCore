using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// Bills November for real, on a site of its own, and compares it with the answers.
/// </summary>
public sealed class RecurringBillingTests : IClassFixture<MoneyLayerSite>
{
    private readonly MoneyLayerSite _site;

    public RecurringBillingTests(MoneyLayerSite site)
    {
        _site = site;
    }

    [Fact]
    public async Task November_BillsTheExpectedInvoices_AndNothingTheSecondTime()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var answers = new ReferenceAnswers(_site.Tables).Money;
        var until = new DateOnly(2026, 11, 30);

        // The forecast says it before anything is billed.
        foreach (var agreement in _site.Tables["agreements"].Where(row => row["status"] == "Active"))
        {
            var charges = await _site.InTenantAsync(async services =>
            {
                var stored = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(ReferenceId.For("agreement", agreement.Key), cancellationToken);

                return (await services.GetRequiredService<IAgreementBillingForecaster>().ForecastAsync(stored, until, cancellationToken)).Charges.Where(charge => charge.DueDate > new DateOnly(2026, 10, 31)).Sum(charge => charge.Total);
            });

            Assert.Equal((agreement.Key, answers.ExpectedInvoices.Where(invoice => invoice.Source == agreement.Key).Sum(invoice => invoice.Total)), (agreement.Key, charges));
        }

        // The preview says the same of an agreement as it stands, with what was billed of it, and a reason for the rest.
        foreach (var agreement in _site.Tables["agreements"])
        {
            var preview = await _site.InTenantAsync(services => services.GetRequiredService<IAgreementBillingForecaster>().PreviewAsync(ReferenceId.For("agreement", agreement.Key), until, cancellationToken));

            Assert.Equal((agreement.Key, answers.ExpectedInvoices.Where(invoice => invoice.Source == agreement.Key).Sum(invoice => invoice.Total)), (agreement.Key, preview.Invoices.Sum(invoice => invoice.Total)));
            Assert.Equal((agreement.Key, agreement["status"] is not ("Active" or "Ended")), (agreement.Key, preview.Problems.Count > 0));
        }

        var before = await ListAsync();

        await BillAsync();

        var made = (await ListAsync()).Except(before).ToList();

        Assert.Equal(
            answers.ExpectedInvoices.Select(invoice => $"{_site.Tables.Find("accounts", invoice.Account)["name"]} {invoice.Date:yyyy-MM-dd} {invoice.Total:0.00} {invoice.Currency} {(invoice.NeedsApproval ? InvoiceStatus.PendingApproval : invoice.Source == "plan-safety-inspection" ? InvoiceStatus.Draft : InvoiceStatus.Open)}").Order(StringComparer.Ordinal),
            made.Order(StringComparer.Ordinal));

        await BillAsync();

        Assert.Equal(before.Count + made.Count, (await ListAsync()).Count);

        async Task BillAsync()
        {
            await _site.InTenantAsync(async services => await services.GetRequiredService<IRecurringPlanService>().RunDueAsync(until, cancellationToken));
            await _site.InTenantAsync(async services => await services.GetRequiredService<IAgreementBillingService>().SyncDueAsync(cancellationToken));
        }

        // A draft has no date yet; the days it bills start with the run's.
        Task<List<string>> ListAsync()
            => _site.InTenantAsync(async services => (await services.GetRequiredService<IInvoiceManager>().PageAsync(1, 1000, new InvoiceQuery(), cancellationToken)).Entries
                .Select(invoice => $"{invoice.BillTo.Contact?.Name} {invoice.IssueDate ?? invoice.ServiceStart:yyyy-MM-dd} {invoice.Totals.Total:0.00} {invoice.Currency} {invoice.Status}").ToList());
    }
}
