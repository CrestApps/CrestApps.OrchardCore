using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Runs each step of a billing in a unit of work of its own, and gives the steps what they all read and save.
/// </summary>
internal sealed class AgreementBillingWork
{
    private readonly IServiceProvider _services;

    public AgreementBillingWork(IServiceProvider services)
    {
        _services = services;
    }

    public static async Task<(Agreement Agreement, AgreementBillingRecord Record)> LoadAsync(IServiceProvider services, string agreementId, CancellationToken cancellationToken)
    {
        var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, cancellationToken);
        var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);

        return agreement is null || record is null
            ? throw new InvalidOperationException($"The agreement '{agreementId}' or its billing was deleted while it was billed.")
            : (agreement, record);
    }

    public static async Task SaveAsync(IServiceProvider services, AgreementBillingRecord record, CancellationToken cancellationToken)
    {
        record.ModifiedUtc = services.GetRequiredService<IClock>().UtcNow;
        await services.GetRequiredService<AgreementBillingStore>().UpdateAsync(record, cancellationToken);
        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
    }

    // The site's day, whoever is signed in: what is due doesn't depend on who asks.
    public static Task<DateOnly> TodayAsync(IServiceProvider services)
        => SiteDates.GetTodayAsync(services.GetRequiredService<ISiteService>(), services.GetRequiredService<IClock>());

    public static async Task<AgreementBillingSettings> SettingsAsync(IServiceProvider services)
        => await services.GetRequiredService<ISiteService>().GetSettingsAsync<AgreementBillingSettings>();

    // The agreement's own, never the site's default: an older agreement may have prices and not say in which currency, and
    // a guess would be on an invoice.
    public static string CurrencyOf(Agreement agreement)
        => string.IsNullOrWhiteSpace(agreement.Currency) ? null : agreement.Currency.Trim().ToUpperInvariant();

    // The invoice that stands for one that was billed: the one that replaced it when it was revised.
    public static Task<Invoice> StandingInvoiceAsync(IServiceProvider services, string invoiceId, CancellationToken cancellationToken)
        => StandingInvoiceAsync(services.GetRequiredService<IInvoiceManager>(), invoiceId, cancellationToken);

    public static async Task<Invoice> StandingInvoiceAsync(IInvoiceManager invoices, string invoiceId, CancellationToken cancellationToken)
    {
        var invoice = await invoices.FindByIdAsync(invoiceId, cancellationToken);

        for (var i = 0; i < 20 && !string.IsNullOrEmpty(invoice?.ReplacedById); i++)
        {
            invoice = await invoices.FindByIdAsync(invoice.ReplacedById, cancellationToken);
        }

        return invoice;
    }

    // A scope of its own, whose session holds only this step. A tenant's scope also runs what the step leaves for after
    // its save.
    public async Task RunAsync(Func<IServiceProvider, Task> work)
    {
        if (ShellScope.Current is not null)
        {
            await ShellScope.UsingChildScopeAsync(scope => work(scope.ServiceProvider));

            return;
        }

        await using var scope = _services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        await work(scope.ServiceProvider);
        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync();
    }
}
