using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Invoicing;

/// <summary>
/// Reports what is billable under agreements as money usage, so a retainer's Money entitlement is drawn by it, and says
/// so, which lets agreements have one (plan M09 C; WP06-T06).
/// </summary>
[RequireFeatures(InvoicingConstants.Features.Billing, AgreementsConstants.Features.Agreements)]
public sealed class AgreementsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementUsageProvider, BillingAgreementUsageProvider>());
        services.AddAgreementBilling(options => options.MoneyEntitlements = true);
    }
}

/// <summary>
/// Reports the billable items charged to an agreement (<see cref="AgreementCharge"/>) as money: their quantity times
/// their unit price, on their day, in their currency. Agreements without a Money entitlement get nothing.
/// </summary>
internal sealed class BillingAgreementUsageProvider : IAgreementUsageProvider
{
    private readonly ISession _session;

    public BillingAgreementUsageProvider(ISession session)
    {
        _session = session;
    }

    public string Name => "Billing";

    public async Task<IReadOnlyList<AgreementUsage>> ListAsync(Agreement agreement, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (string.IsNullOrEmpty(agreement.AccountId) || agreement.Entitlements?.Any(entitlement => entitlement.Kind == EntitlementKind.Money) != true)
        {
            return [];
        }

        // The index keeps the day as a date; a day either side of the range covers every time zone.
        var accountId = agreement.AccountId;
        var from = fromUtc.Date.AddDays(-1);
        var to = toUtc.Date.AddDays(1);
        var items = await _session.Query<BillableItem, BillableItemIndex>(index => index.PartyId == accountId && index.Date >= from && index.Date <= to, collection: InvoicingConstants.CollectionName)
            .ListAsync(cancellationToken);
        var usage = new List<AgreementUsage>();

        foreach (var item in items)
        {
            if (!item.TryGet<AgreementCharge>(out var charge) || !string.Equals(charge.AgreementId, agreement.ItemId, StringComparison.Ordinal))
            {
                continue;
            }

            var startUtc = StartOfDayUtc(agreement.TimeZoneId, item.Date);

            if (startUtc < fromUtc || startUtc >= toUtc)
            {
                continue;
            }

            usage.Add(new AgreementUsage
            {
                Source = Name,
                SourceRef = "BillableItem:" + item.ItemId,
                Description = item.Description,
                StartUtc = startUtc,
                Unit = AgreementUsageUnit.Money,
                Quantity = item.Amount,
                Currency = item.Currency,
                EntitlementId = charge.EntitlementId,
            });
        }

        return usage;
    }

    // The moment a day starts in the agreement's time zone, in UTC (UTC when the zone is unknown).
    private static DateTime StartOfDayUtc(string timeZoneId, DateOnly date)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);

        return !string.IsNullOrEmpty(timeZoneId) && CrestApps.OrchardCore.Calendars.CalendarTime.IsValidZone(timeZoneId)
            ? CrestApps.OrchardCore.Calendars.CalendarTime.ToUtc(local, timeZoneId)
            : DateTime.SpecifyKind(local, DateTimeKind.Utc);
    }
}
