using CrestApps.Core.Support;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Proposals.Models;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Drafts the renewal proposal of an agreement whose term ends soon, and takes it back when the agreement is renewed another
/// way or canceled.
/// </summary>
internal sealed class ProposalAgreementObserver : IAgreementObserver
{
    private readonly ProposalRenewalService _renewals;
    private readonly ILogger _logger;
    internal readonly IStringLocalizer S;

    public ProposalAgreementObserver(
        ProposalRenewalService renewals,
        ILogger<ProposalAgreementObserver> logger,
        IStringLocalizer<ProposalAgreementObserver> stringLocalizer)
    {
        _renewals = renewals;
        _logger = logger;
        S = stringLocalizer;
    }

    public async Task OnExpiringAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        if (agreement.RenewalPolicy is not { ByProposal: true } || !string.IsNullOrEmpty(agreement.RenewedById))
        {
            return;
        }

        var result = await _renewals.CreateAsync(agreement.ItemId, isMadeByPolicy: true, cancellationToken);

        if (!result.Succeeded)
        {
            _logger.LogWarning("The renewal proposal of the agreement '{AgreementId}' could not be made: {Errors}", agreement.ItemId.SanitizeLogValue(), string.Join(" ", result.Errors).SanitizeLogValue());
        }
    }

    public Task OnHoursUsedAsync(Agreement agreement, int percent, AgreementBalance balance, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task OnRenewedAsync(Agreement agreement, Agreement renewal, CancellationToken cancellationToken = default)
        => _renewals.CloseAsync(agreement.ItemId, renewal.ItemId, S["The agreement was renewed another way."], cancellationToken);

    public Task OnStatusChangedAsync(Agreement agreement, AgreementStatus from, AgreementStatus to, CancellationToken cancellationToken = default)
        => to == AgreementStatus.Canceled
            ? _renewals.CloseAsync(agreement.ItemId, renewalId: null, S["The agreement was canceled."], cancellationToken)
            : Task.CompletedTask;
}
