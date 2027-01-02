using System.Globalization;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// Finds the invoices of the reference company in a site by the keys its answers use.
/// </summary>
public static class ReferenceInvoices
{
    /// <summary>
    /// Finds an invoice.
    /// </summary>
    /// <param name="services">The services of the site.</param>
    /// <param name="key">Its key: one of the tables, <c>plan@date</c>, <c>agreement@date</c> or <c>fee@invoice</c>.</param>
    /// <returns>The invoice.</returns>
    public static async Task<Invoice> FindAsync(IServiceProvider services, string key)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(key);

        var invoices = services.GetRequiredService<IInvoiceManager>();
        var parts = key.Split('@', 2);

        if (parts.Length == 1)
        {
            return await invoices.FindByIdAsync(ReferenceId.For("invoice", key)) ?? throw Missing();
        }

        if (key.StartsWith(MoneyAnswers.LateFeePrefix, StringComparison.Ordinal))
        {
            var late = await FindAsync(services, parts[1]);
            var fees = await services.GetRequiredService<ILateFeeService>().ListDebitNotesAsync(late.ItemId);

            return fees.Count > 0 ? fees[0] : throw Missing();
        }

        // A recurring plan names its invoice after itself and the day. An agreement bills through plans of its own.
        var day = DateOnly.ParseExact(parts[1], "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var billing = await services.GetRequiredService<IAgreementBillingService>().FindAsync(ReferenceId.For("agreement", parts[0]));

        if (billing is not null)
        {
            foreach (var invoiceId in billing.Invoices.Select(entry => entry.InvoiceId))
            {
                if (await invoices.FindByIdAsync(invoiceId) is { } found && found.IssueDate == day)
                {
                    return found;
                }
            }

            throw Missing();
        }

        var page = await invoices.PageAsync(1, 1, new InvoiceQuery
        {
            SourceType = InvoicingConstants.RecurringPlanReferenceType,
            SourceId = $"{ReferenceId.For("recurring-plan", parts[0])}:{parts[1]}",
        });

        return page.Entries.FirstOrDefault() ?? throw Missing();

        InvalidOperationException Missing()
            => new($"The site has no invoice '{key}'.");
    }
}
