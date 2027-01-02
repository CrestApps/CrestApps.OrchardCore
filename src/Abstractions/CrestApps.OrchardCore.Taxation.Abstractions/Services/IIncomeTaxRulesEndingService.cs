using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// Finds the income tax rules that run out, and tells the people who manage them, once for each tax and last day.
/// </summary>
public interface IIncomeTaxRulesEndingService
{
    /// <summary>
    /// Lists the taxes a payer needs whose rules end within the notice period, or have ended, and have no version for
    /// the next day. A rule marked as ended for good is never listed.
    /// </summary>
    /// <param name="cancellationToken">The token to cancel with.</param>
    /// <returns>The taxes, the first to end first.</returns>
    Task<IReadOnlyList<IncomeTaxRuleEnding>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends a notice about the taxes nobody was told about yet to everyone who may manage income tax rules.
    /// </summary>
    /// <param name="cancellationToken">The token to cancel with.</param>
    /// <returns>How many people were told.</returns>
    Task<int> NotifyAsync(CancellationToken cancellationToken = default);
}
