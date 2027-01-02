using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Infrastructure;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.OutboundRules.Core.Texts;

/// <summary>
/// Stands in front of one SMS provider: a text that comes with a permit uses it, and a text that comes through Orchard
/// Core's own contract, which has no place for one, is decided here.
/// </summary>
public sealed class GuardedSmsProvider : IGuardedSmsProvider
{
    private readonly ISmsProvider _provider;
    private readonly IOutboundLegGuard _guard;
    private readonly OutboundTexts _texts;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GuardedSmsProvider"/> class.
    /// </summary>
    /// <param name="provider">The provider that sends.</param>
    /// <param name="guard">Uses the permits.</param>
    /// <param name="texts">Asks for texts without a permit.</param>
    /// <param name="logger">The logger.</param>
    public GuardedSmsProvider(
        ISmsProvider provider,
        IOutboundLegGuard guard,
        OutboundTexts texts,
        ILogger<GuardedSmsProvider> logger)
    {
        ArgumentNullException.ThrowIfNull(provider);

        _provider = provider;
        _guard = guard;
        _texts = texts;
        _logger = logger;
    }

    /// <inheritdoc/>
    public LocalizedString Name => _provider.Name;

    /// <inheritdoc/>
    public async Task<ISmsProvider> OpenAsync(
        SmsMessage message,
        OutboundPermit permit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(permit);

        if (!permit.Destination.HasValue || _texts.ReadNumber(message.To) != permit.Destination)
        {
            throw new OutboundPermitException(OutboundPermitProblem.OtherDestination, "The permit is for another number.");
        }

        await _guard.UseAsync(OutboundLeg.ToNumber(permit), ConsentChannels.Sms, _texts.ReadNumber(message.From), cancellationToken);

        return _provider;
    }

    /// <inheritdoc/>
    public async Task<Result> SendAsync(SmsMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var purpose = OutboundPurposeScope.CurrentPurpose;

        if (string.IsNullOrEmpty(purpose))
        {
            _logger.LogInformation("A text through Orchard Core's SMS service doesn't say what it is for, so the rules for marketing decide.");
        }

        var permission = await _texts.AuthorizeAsync(
            new OutboundContactRequest
            {
                SourceKey = OutboundPurposeScope.CurrentSourceKey ?? OrchardTextSources.Service,
                Purpose = purpose,
                // Orchard Core's contract carries nothing that names the text, so each call is an attempt of its own.
                AttemptKey = $"orchard-sms:{IdGenerator.GenerateId()}",
            },
            message,
            cancellationToken);

        if (!permission.IsAllowed)
        {
            _logger.LogWarning("A text isn't sent, because the outbound rules refuse it: {Reason}.", permission.Decision.ReasonCode);

            return Result.Failed(new LocalizedString(nameof(OutboundTexts), permission.Reason ?? permission.Decision.ReasonCode));
        }

        ISmsProvider provider;

        try
        {
            provider = await OpenAsync(permission.Message, permission.Permit, cancellationToken);
        }
        catch (OutboundPermitException exception)
        {
            _logger.LogError(exception, "A text isn't sent, because its permit can't be used: {Problem}.", exception.Problem);

            return Result.Failed(new LocalizedString(nameof(OutboundPermitException), "The permission to send this text can't be used any more."));
        }

        var result = await provider.SendAsync(permission.Message, cancellationToken);

        await _texts.ReportAsync(permission, result.Succeeded, cancellationToken: CancellationToken.None);

        return result;
    }
}
