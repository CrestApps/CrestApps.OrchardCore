using CrestApps.Core.Support;
using CrestApps.OrchardCore.ContactCenter.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Looks after the person an agent sent on to a number outside. The agent has left the call by then, so when nobody answers
/// there is nobody on the line: the person is told so and the call is ended, instead of leaving them in silence.
/// </summary>
public sealed class AgentExternalTransferOutcomeSink : IExternalTransferOutcomeSink
{
    private readonly IInteractionManager _interactionManager;
    private readonly IQueueTreatmentProvider _treatmentProvider;
    private readonly ISession _session;
    private readonly ILogger _logger;

    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentExternalTransferOutcomeSink"/> class.
    /// </summary>
    /// <param name="interactionManager">The interaction manager.</param>
    /// <param name="treatmentProvider">What speaks on a call.</param>
    /// <param name="session">The session.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AgentExternalTransferOutcomeSink(
        IInteractionManager interactionManager,
        IQueueTreatmentProvider treatmentProvider,
        ISession session,
        ILogger<AgentExternalTransferOutcomeSink> logger,
        IStringLocalizer<AgentExternalTransferOutcomeSink> stringLocalizer)
    {
        _interactionManager = interactionManager;
        _treatmentProvider = treatmentProvider;
        _session = session;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<bool> HandleAsync(ExternalTransferOutcome outcome, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        if (string.IsNullOrEmpty(outcome.InteractionId) ||
            await _interactionManager.FindByIdAsync(outcome.InteractionId, cancellationToken) is not { } interaction)
        {
            return false;
        }

        // The second report about a transfer, such as the end of one that was answered, finds the first one's result.
        if (interaction.TransferHistory?.LastOrDefault() is not { Result: InteractionTransferHistory.SentToExternalNumber } entry ||
            string.IsNullOrEmpty(entry.FromParticipantId))
        {
            return false;
        }

        if (outcome.Answered)
        {
            entry.Result = InteractionTransferHistory.Answered;
        }
        else
        {
            entry.Result = outcome.CallerLeft ? InteractionTransferHistory.CallerHungUp : InteractionTransferHistory.ExternalNumberNotReached;
            entry.CompletedUtc = null;
        }

        await _interactionManager.UpdateAsync(interaction, cancellationToken: cancellationToken);

        // Committed first: a repeated report must find the result, and not speak to the person twice.
        await _session.SaveChangesAsync(cancellationToken);

        if (outcome.Answered || outcome.CallerLeft)
        {
            return true;
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "Nobody answered the external transfer of interaction '{InteractionId}' ({Cause}), so the person is told and the call is ended.",
                interaction.ItemId.SanitizeLogValue(),
                outcome.HangupCause.SanitizeLogValue());
        }

        await _treatmentProvider.EndWithMessageAsync(
            interaction.ProviderInteractionId,
            S["We could not reach the person your call was sent to. Please call us again. Goodbye."].Value,
            cancellationToken);

        return true;
    }
}
