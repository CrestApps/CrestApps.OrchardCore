using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// How the payments of an agreement, or of all agreements of its account, stand.
/// </summary>
internal enum AgreementPaymentStanding
{
    /// <summary>The agreement doesn't exist.</summary>
    Unknown,

    /// <summary>Nothing stands open.</summary>
    Clear,

    /// <summary>An agreement is suspended, and none is overdue.</summary>
    Suspended,

    /// <summary>What is overdue has a payment on its way.</summary>
    PaymentOnItsWay,

    /// <summary>An invoice is overdue, and nothing is on its way for all of it.</summary>
    Overdue,

    /// <summary>An agreement is charged automatically, and its account has nothing to charge.</summary>
    PaymentMethodMissing,
}

/// <summary>
/// Tells how the payments of agreements stand now, by the same rules as their page and their record, so a workflow that waited
/// can ask before it acts.
/// </summary>
internal sealed class AgreementPaymentStandingReader
{
    private readonly IServiceProvider _services;

    public AgreementPaymentStandingReader(IServiceProvider services)
    {
        _services = services;
    }

    /// <summary>
    /// Tells whether anything is overdue or suspended.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="ofAccount">Whether every agreement of its account counts.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The most pressing of what stands open.</returns>
    public async Task<AgreementPaymentStanding> ReadOverdueAsync(string agreementId, bool ofAccount, CancellationToken cancellationToken = default)
    {
        var agreements = await ListAsync(agreementId, ofAccount, cancellationToken);

        if (agreements.Count == 0)
        {
            return AgreementPaymentStanding.Unknown;
        }

        var records = _services.GetRequiredService<AgreementBillingStore>();
        var invoices = _services.GetRequiredService<IInvoiceManager>();
        var today = await AgreementBillingWork.TodayAsync(_services);
        var standing = agreements.Exists(agreement => agreement.Status == AgreementStatus.Paused) ? AgreementPaymentStanding.Suspended : AgreementPaymentStanding.Clear;

        foreach (var agreement in agreements)
        {
            foreach (var entry in (await records.FindByIdAsync(agreement.ItemId, cancellationToken))?.Invoices.Where(entry => !entry.IsClosed) ?? [])
            {
                var invoice = await invoices.FindByIdAsync(entry.InvoiceId, cancellationToken);

                if (!await AgreementBillingPayments.IsOverdueAsync(_services, entry, invoice, today, cancellationToken))
                {
                    continue;
                }

                if (!await AgreementBillingPayments.IsRestInFlightAsync(_services, invoice, cancellationToken, dueBefore: today))
                {
                    return AgreementPaymentStanding.Overdue;
                }

                standing = AgreementPaymentStanding.PaymentOnItsWay;
            }
        }

        return standing;
    }

    /// <summary>
    /// Tells whether an agreement in force is charged automatically while its account has nothing to charge.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="ofAccount">Whether every agreement of its account counts.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether a payment method is missing.</returns>
    public async Task<AgreementPaymentStanding> ReadPaymentMethodAsync(string agreementId, bool ofAccount, CancellationToken cancellationToken = default)
    {
        var agreements = await ListAsync(agreementId, ofAccount, cancellationToken);

        if (agreements.Count == 0)
        {
            return AgreementPaymentStanding.Unknown;
        }

        var records = _services.GetRequiredService<AgreementBillingStore>();
        var setup = _services.GetRequiredService<AgreementPaymentSetup>();

        foreach (var agreement in agreements.Where(agreement => agreement.Status is AgreementStatus.Active or AgreementStatus.Paused))
        {
            if (await records.FindByIdAsync(agreement.ItemId, cancellationToken) is { } record
                && AgreementBillingReader.CollectionModeOf(agreement, record) == AgreementCollectionMode.AutoPay
                && !await setup.CanChargeAsync(agreement, cancellationToken))
            {
                return AgreementPaymentStanding.PaymentMethodMissing;
            }
        }

        return AgreementPaymentStanding.Clear;
    }

    private async Task<List<Agreement>> ListAsync(string agreementId, bool ofAccount, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(agreementId) || await _services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, cancellationToken) is not { } agreement)
        {
            return [];
        }

        if (!ofAccount || string.IsNullOrEmpty(agreement.AccountId))
        {
            return [agreement];
        }

        var accountId = agreement.AccountId;

        return [.. await _services.GetRequiredService<ISession>().Query<Agreement, AgreementIndex>(index => index.AccountId == accountId, collection: AgreementsConstants.CollectionName).ListAsync(cancellationToken)];
    }
}
