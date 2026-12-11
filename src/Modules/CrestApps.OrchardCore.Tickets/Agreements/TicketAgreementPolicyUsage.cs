using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Agreements;

/// <summary>
/// Keeps a service level policy from being deleted while an agreement's ticket terms run its tickets on it: the
/// agreement's tickets would quietly fall back to the account's, the category's or the desk's policy.
/// </summary>
internal sealed class TicketAgreementPolicyUsage : IServiceLevelPolicyUsageProvider
{
    private readonly IAgreementManager _agreements;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketAgreementPolicyUsage"/> class.
    /// </summary>
    /// <param name="agreements">The agreements.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketAgreementPolicyUsage(IAgreementManager agreements, IStringLocalizer<TicketAgreementPolicyUsage> stringLocalizer)
    {
        _agreements = agreements;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetUsagesAsync(ServiceLevelPolicy policy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(policy);

        if (string.IsNullOrEmpty(policy.ItemId))
        {
            return [];
        }

        return [.. (await _agreements.GetAllAsync(cancellationToken))
            .Where(agreement => agreement.TryGet<TicketAgreementTerms>(out var terms)
                && terms is not null
                && string.Equals(terms.ServiceLevelPolicyId, policy.ItemId, StringComparison.Ordinal))
            .OrderBy(agreement => agreement.Number, StringComparer.OrdinalIgnoreCase)
            .Select(agreement => S["Agreement: {0}", string.IsNullOrEmpty(agreement.Name) ? agreement.Number : $"{agreement.Number} {agreement.Name}"].Value)];
    }
}
