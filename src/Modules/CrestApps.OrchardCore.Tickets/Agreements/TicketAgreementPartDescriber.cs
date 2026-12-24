using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Agreements;

/// <summary>
/// Says the service level of an agreement's tickets in words, for what a customer signs.
/// </summary>
internal sealed class TicketAgreementPartDescriber : IAgreementPartDescriber
{
    private readonly IServiceLevelPolicyManager _policies;
    internal readonly IStringLocalizer S;

    public TicketAgreementPartDescriber(IServiceLevelPolicyManager policies, IStringLocalizer<TicketAgreementPartDescriber> stringLocalizer)
    {
        _policies = policies;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string PartName
        => nameof(TicketAgreementTerms);

    /// <inheritdoc/>
    public Task<IReadOnlyList<AgreementPartChange>> DescribeAsync(Agreement before, Agreement after, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AgreementPartChange>>([]);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> DescribeTermsAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (!agreement.TryGet<TicketAgreementTerms>(out var terms)
            || string.IsNullOrEmpty(terms?.ServiceLevelPolicyId)
            || (await _policies.ListByScopeAsync(TicketsConstants.ServiceLevelScope, cancellationToken)).FirstOrDefault(policy => policy.ItemId == terms.ServiceLevelPolicyId) is not { } policy)
        {
            return [];
        }

        return [S["Service level of the tickets: {0}", policy.Name]];
    }
}
