using CrestApps.Core.Support;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.Telephony.Core.Services;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Telephony.Telemetry;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;

namespace CrestApps.OrchardCore.Telephony.Services;

/// <summary>
/// Default <see cref="ITelephonyService"/> implementation that resolves the configured default
/// provider and delegates each operation to it.
/// </summary>
public sealed class DefaultTelephonyService : ITelephonyService
{
    private const int MaximumRequestKeyLength = 64;

    private readonly ITelephonyProviderResolver _resolver;
    private readonly ITelephonyExtensionResolver _extensionResolver;
    private readonly IDialDestinationPolicy _destinationPolicy;
    private readonly IOutboundRulesGate _outboundRulesGate;
    private readonly IOutboundDecisionDescriber _decisionDescriber;
    private readonly ITelephonyVoicemailSendGuard _voicemailSendGuard;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultTelephonyService"/> class.
    /// </summary>
    /// <param name="resolver">The telephony provider resolver used to obtain the configured provider.</param>
    /// <param name="extensionResolver">The resolver that maps an internal extension to an on-platform user.</param>
    /// <param name="destinationPolicy">The policy that refuses emergency, premium, and non-dialable destinations.</param>
    /// <param name="outboundRulesGate">The gate every call to a number passes.</param>
    /// <param name="decisionDescriber">Says why a call isn't allowed.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="voicemailSendGuard">The guard that sends each call to voicemail once.</param>
    public DefaultTelephonyService(
        ITelephonyProviderResolver resolver,
        ITelephonyExtensionResolver extensionResolver,
        IDialDestinationPolicy destinationPolicy,
        IOutboundRulesGate outboundRulesGate,
        IOutboundDecisionDescriber decisionDescriber,
        IStringLocalizer<DefaultTelephonyService> stringLocalizer,
        ILogger<DefaultTelephonyService> logger,
        ITelephonyVoicemailSendGuard voicemailSendGuard = null)
    {
        _resolver = resolver;
        _extensionResolver = extensionResolver;
        _destinationPolicy = destinationPolicy;
        _outboundRulesGate = outboundRulesGate;
        _decisionDescriber = decisionDescriber;
        _voicemailSendGuard = voicemailSendGuard;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<TelephonyResult> DialAsync(DialRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (RefuseDestination(request.To) is { } refused)
        {
            return refused;
        }

        // The rules are asked once the provider is known, because they judge the number the person will see too.
        return await InvokeAsync<ITelephonyCallControlProvider>(
            TelephonyCapabilities.Dial,
            async (provider, token) =>
            {
                var refusal = await AuthorizeDialAsync(request, TelephonyOutboundSources.SoftPhone, provider, token);

                return refusal ?? await provider.DialAsync(request, token);
            },
            cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<TelephonyResult> DialAudioTestAsync(DialRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await InvokeAsync<ITelephonyCallControlProvider>(
            TelephonyCapabilities.Dial,
            async (provider, token) =>
            {
                request.To = provider is IAudioTestProvider audioTest
                    ? (await audioTest.GetAudioTestDestinationAsync(token))?.Trim()
                    : null;

                if (string.IsNullOrEmpty(request.To))
                {
                    return TelephonyResult.Failed(S["The provider's settings name no audio test destination."].Value);
                }

                var refusal = RefuseDestination(request.To) ??
                    await AuthorizeDialAsync(request, TelephonyOutboundSources.AudioTest, provider, token);

                return refusal ?? await provider.DialAsync(request, token);
            },
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task<TelephonyResult> HangupAsync(CallReference call, CancellationToken cancellationToken = default)
        => InvokeAsync<ITelephonyCallControlProvider>(
            TelephonyCapabilities.Hangup,
            (provider, token) => provider.HangupAsync(call, token),
            cancellationToken);

    /// <inheritdoc/>
    public Task<TelephonyResult> HoldAsync(CallReference call, CancellationToken cancellationToken = default)
        => InvokeAsync<ITelephonyHoldProvider>(
            TelephonyCapabilities.Hold,
            (provider, token) => provider.HoldAsync(call, token),
            cancellationToken);

    /// <inheritdoc/>
    public Task<TelephonyResult> ResumeAsync(CallReference call, CancellationToken cancellationToken = default)
        => InvokeAsync<ITelephonyHoldProvider>(
            TelephonyCapabilities.Resume,
            (provider, token) => provider.ResumeAsync(call, token),
            cancellationToken);

    /// <inheritdoc/>
    public Task<TelephonyResult> MuteAsync(CallReference call, CancellationToken cancellationToken = default)
        => InvokeAsync<ITelephonyMuteProvider>(
            TelephonyCapabilities.Mute,
            (provider, token) => provider.MuteAsync(call, token),
            cancellationToken);

    /// <inheritdoc/>
    public Task<TelephonyResult> UnmuteAsync(CallReference call, CancellationToken cancellationToken = default)
        => InvokeAsync<ITelephonyMuteProvider>(
            TelephonyCapabilities.Mute,
            (provider, token) => provider.UnmuteAsync(call, token),
            cancellationToken);

    /// <inheritdoc/>
    public async Task<TelephonyResult> TransferAsync(TransferRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // An extension is a colleague, not a phone number: it is resolved to the user it rings, so the provider can
        // reach that user's own endpoint the way an extension call does, and one nobody owns fails closed here.
        if (request.IsExtension)
        {
            var resolution = await _extensionResolver.ResolveAsync(request.GetExtension(), cancellationToken);

            if (!resolution.Found)
            {
                return TelephonyResult.Failed(S["Extension {0} was not found.", request.To].Value);
            }

            // Blind or warm, a transfer to one's own extension rings the phone already on the call.
            if (request.Metadata is not null &&
                request.Metadata.TryGetValue(TelephonyConstants.RequestMetadata.SoftPhoneUserId, out var transferringUserId) &&
                IsOwnExtension(resolution, transferringUserId))
            {
                return OwnExtension();
            }

            request.To = resolution.Number;
            request.TargetUserId = resolution.UserId;
        }

        return await TransferToDestinationAsync(request, cancellationToken);
    }

    private Task<TelephonyResult> TransferToDestinationAsync(TransferRequest request, CancellationToken cancellationToken)
    {
        // A transfer reaches the outside world exactly like a dial does, so it answers to the same policy. The
        // transfer field on the soft phone therefore cannot be used to reach a refused destination. A target the
        // policy cannot parse is left alone here, because a transfer target may also be an internal address the
        // provider resolves; the refused categories are what this guard exists for.
        var decision = _destinationPolicy.Evaluate(request.To, new DialDestinationContext
        {
            Operation = DialDestinationOperation.Transfer,
        });

        if (decision.Outcome is DialDestinationOutcome.Emergency
            or DialDestinationOutcome.Premium
            or DialDestinationOutcome.Blocked)
        {
            return Task.FromResult(TelephonyResult.Failed(decision.Reason));
        }

        // Consulting the destination before releasing the call is a different provider capability from simply
        // releasing it, so the two modes are gated separately instead of one contract answering for both.
        if (request.Mode == TransferMode.Warm)
        {
            return InvokeAsync<ITelephonyAttendedTransferProvider>(
                TelephonyCapabilities.AttendedTransfer,
                async (provider, token) =>
                {
                    var refusal = await AuthorizeTransferAsync(request, provider, token);

                    return refusal ?? await provider.StartAttendedTransferAsync(request, token);
                },
                cancellationToken);
        }

        return InvokeAsync<ITelephonyTransferProvider>(
            TelephonyCapabilities.Transfer,
            async (provider, token) =>
            {
                var refusal = await AuthorizeTransferAsync(request, provider, token);

                return refusal ?? await provider.TransferAsync(request, token);
            },
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task<TelephonyResult> MergeAsync(MergeRequest request, CancellationToken cancellationToken = default)
        => InvokeAsync<ITelephonyConferenceProvider>(
            TelephonyCapabilities.Merge,
            (provider, token) => provider.MergeAsync(request, token),
            cancellationToken);

    /// <inheritdoc/>
    public Task<TelephonyResult> GetConsultAsync(ConsultTransferRequest request, CancellationToken cancellationToken = default)
        => InvokeAsync<ITelephonyConsultTransferProvider>(
            TelephonyCapabilities.Transfer,
            (provider, token) => provider.GetConsultAsync(request, token),
            cancellationToken);

    /// <inheritdoc/>
    public Task<TelephonyResult> CompleteConsultAsync(ConsultTransferRequest request, CancellationToken cancellationToken = default)
        => InvokeAsync<ITelephonyConsultTransferProvider>(
            TelephonyCapabilities.AttendedTransfer,
            (provider, token) => provider.CompleteConsultAsync(request, token),
            cancellationToken);

    /// <inheritdoc/>
    public Task<TelephonyResult> CancelConsultAsync(ConsultTransferRequest request, CancellationToken cancellationToken = default)
        => InvokeAsync<ITelephonyConsultTransferProvider>(
            TelephonyCapabilities.Transfer,
            (provider, token) => provider.CancelConsultAsync(request, token),
            cancellationToken);

    /// <inheritdoc/>
    public Task<TelephonyResult> SendDigitsAsync(SendDigitsRequest request, CancellationToken cancellationToken = default)
        => InvokeAsync<ITelephonyDtmfProvider>(
            TelephonyCapabilities.SendDigits,
            (provider, token) => provider.SendDigitsAsync(request, token),
            cancellationToken);

    /// <inheritdoc/>
    public Task<TelephonyResult> AnswerAsync(CallReference call, CancellationToken cancellationToken = default)
        => InvokeAsync<ITelephonyInboundCallProvider>(
            TelephonyCapabilities.ReceiveCalls,
            (provider, token) => provider.AnswerAsync(call, token),
            cancellationToken);

    /// <inheritdoc/>
    public Task<TelephonyResult> RejectAsync(CallReference call, CancellationToken cancellationToken = default)
        => InvokeAsync<ITelephonyInboundCallProvider>(
            TelephonyCapabilities.ReceiveCalls,
            (provider, token) => provider.RejectAsync(call, token),
            cancellationToken);

    /// <inheritdoc/>
    public async Task<TelephonyResult> SendToVoicemailAsync(CallReference call, CancellationToken cancellationToken = default)
    {
        var callId = call?.CallId;

        if (_voicemailSendGuard is null || string.IsNullOrWhiteSpace(callId))
        {
            return await SendToVoicemailCoreAsync(call, cancellationToken);
        }

        // Sending a caller to voicemail answers their leg and plays the greeting. A second request for a call already
        // on its way to voicemail would answer and greet them again, so it is told the call is there instead.
        if (!await _voicemailSendGuard.TryClaimAsync(callId, cancellationToken))
        {
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "Call {CallId} is already being sent to voicemail; the repeated request was not sent to the provider.",
                    callId.SanitizeLogValue());
            }

            return TelephonyResult.Success(new TelephonyCall
            {
                CallId = callId,
                State = CallState.Connected,
                Direction = CallDirection.Inbound,
                Metadata = call.Metadata ?? new Dictionary<string, object>(),
            });
        }

        TelephonyResult result = null;

        try
        {
            result = await SendToVoicemailCoreAsync(call, cancellationToken);
        }
        finally
        {
            // Only a call that reached voicemail is held against a later request; a failed attempt may be retried.
            if (result?.Succeeded != true)
            {
                await _voicemailSendGuard.ReleaseAsync(callId, CancellationToken.None);
            }
        }

        return result;
    }

    private Task<TelephonyResult> SendToVoicemailCoreAsync(CallReference call, CancellationToken cancellationToken)
        => InvokeAsync<ITelephonyVoicemailProvider>(
            TelephonyCapabilities.Voicemail,
            (provider, token) => provider.SendToVoicemailAsync(call, token),
            cancellationToken);

    /// <inheritdoc/>
    public async Task<TelephonyResult> DialExtensionAsync(ExtensionDialRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Extension))
        {
            return TelephonyResult.Failed(S["An extension is required to place an internal call."].Value);
        }

        // An emergency or premium code typed into the extension field is refused with the reason that explains
        // why, rather than reported as an unknown extension.
        var decision = _destinationPolicy.Evaluate(request.Extension, new DialDestinationContext
        {
            Operation = DialDestinationOperation.Dial,
        });

        if (decision.Outcome is DialDestinationOutcome.Emergency
            or DialDestinationOutcome.Premium
            or DialDestinationOutcome.Blocked)
        {
            return TelephonyResult.Failed(decision.Reason);
        }

        // Internal extension calls are not consumer outreach, so they skip outbound compliance screening. The
        // extension must resolve to an enabled on-platform user, otherwise the call fails closed here rather
        // than reaching a provider with an unknown destination.
        var resolution = await _extensionResolver.ResolveAsync(request.Extension, cancellationToken);

        if (!resolution.Found)
        {
            return TelephonyResult.Failed(S["Extension {0} was not found.", request.Extension].Value);
        }

        // One's own extension only rings the phone doing the dialing.
        if (IsOwnExtension(resolution, request.CallerUserId))
        {
            return OwnExtension();
        }

        request.TargetUserId = resolution.UserId;
        request.TargetDisplayName = resolution.DisplayName;

        var result = await InvokeAsync<ITelephonyExtensionDialProvider>(
            TelephonyCapabilities.ExtensionDial,
            (provider, token) => provider.DialExtensionAsync(request, token),
            cancellationToken);

        // Carry the dialed extension number on the resulting call so it is recorded as an extension interaction
        // (the call's To holds the target's display name, not a dialable number) and can be redialed by extension
        // from the Recent tab.
        if (result?.Call is not null && !string.IsNullOrWhiteSpace(request.Extension))
        {
            result.Call.Metadata ??= new Dictionary<string, object>();
            result.Call.Metadata[TelephonyConstants.CallMetadata.ExtensionNumber] = request.Extension;
        }

        return result;
    }

    /// <inheritdoc/>
    public async Task<TelephonyResult> AddExtensionToConferenceAsync(ExtensionConferenceRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Extension))
        {
            return TelephonyResult.Failed(S["An extension is required to add to the conference."].Value);
        }

        if (request.ActiveCall is null || string.IsNullOrWhiteSpace(request.ActiveCall.CallId))
        {
            return TelephonyResult.Failed(S["An active call is required to add an extension to a conference."].Value);
        }

        var resolution = await _extensionResolver.ResolveAsync(request.Extension, cancellationToken);

        if (!resolution.Found)
        {
            return TelephonyResult.Failed(S["Extension {0} was not found.", request.Extension].Value);
        }

        request.TargetUserId = resolution.UserId;
        request.TargetDisplayName = resolution.DisplayName;

        return await InvokeAsync<ITelephonyExtensionDialProvider>(
            TelephonyCapabilities.ExtensionConference,
            (provider, token) => provider.AddExtensionToConferenceAsync(request, token),
            cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<TelephonyClientCredentials> GetClientCredentialsAsync(CancellationToken cancellationToken = default)
    {
        var provider = await _resolver.GetAsync();

        if (provider is not ITelephonySoftPhoneCredentialsProvider credentialsProvider)
        {
            return null;
        }

        var credentials = await credentialsProvider.GetClientCredentialsAsync(cancellationToken);

        if (credentials is null)
        {
            return null;
        }

        if (provider is ITelephonyAudioProvider audioProvider)
        {
            credentials.AudioCapabilities = audioProvider.AudioCapabilities;
            credentials.AudioMode = TelephonyAudioModeResolver.Resolve(
                audioProvider.AudioCapabilities,
                audioProvider.ConfiguredAudioMode,
                audioProvider.BrowserMediaAdapterName);
            credentials.BrowserMediaAdapterName = audioProvider.BrowserMediaAdapterName;
        }

        return credentials;
    }

    /// <inheritdoc/>
    public async Task<TelephonyDirectoryResult> GetDirectoryAsync(CancellationToken cancellationToken = default)
    {
        var provider = await _resolver.GetAsync();

        if (provider is null)
        {
            return new TelephonyDirectoryResult
            {
                Succeeded = false,
                Error = S["No telephony provider is configured."].Value,
            };
        }

        if (!provider.Capabilities.HasFlag(TelephonyCapabilities.Directory) ||
            provider is not ITelephonyDirectoryProvider directoryProvider)
        {
            return new TelephonyDirectoryResult
            {
                Succeeded = false,
                Error = S["The configured telephony provider does not support directory lookup."].Value,
            };
        }

        return await directoryProvider.GetDirectoryAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<TelephonyCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken = default)
    {
        var provider = await _resolver.GetAsync();

        return provider?.Capabilities ?? TelephonyCapabilities.None;
    }

    private async Task<TelephonyResult> InvokeAsync<TContract>(
        TelephonyCapabilities requiredCapability,
        Func<TContract, CancellationToken, Task<TelephonyResult>> operation,
        CancellationToken cancellationToken)
        where TContract : class
    {
        var provider = await _resolver.GetAsync();

        if (provider is null)
        {
            return TelephonyResult.Failed(S["No telephony provider is configured."].Value);
        }

        // Advertising a capability is a claim, not an implementation. Both must hold, so a provider that
        // advertises an operation it cannot execute is refused rather than dispatched to a missing contract.
        if (!provider.Capabilities.HasFlag(requiredCapability) || provider is not TContract contract)
        {
            return TelephonyResult.Failed(S["The configured telephony provider does not support this operation."].Value);
        }

        return await operation(contract, cancellationToken);
    }

    // The destination policy runs first and applies to every origination, including one typed on the soft phone keypad,
    // so emergency and premium destinations cannot be reached from the platform at all. Returns the refusal, or null.
    private TelephonyResult RefuseDestination(string to)
    {
        var decision = _destinationPolicy.Evaluate(to, new DialDestinationContext
        {
            Operation = DialDestinationOperation.Dial,
        });

        if (decision.IsAllowed)
        {
            return null;
        }

        TelephonyTelemetry.RecordDialScreening(TelephonyTelemetry.ScreeningStageDestinationPolicy, allowed: false, decision.Outcome.ToString());

        return TelephonyResult.Failed(decision.Reason);
    }

    // Asks the outbound rules for the call and puts the leg they allow on the request. Returns the refusal, or null.
    private Task<TelephonyResult> AuthorizeDialAsync(
        DialRequest request,
        string sourceKey,
        object provider,
        CancellationToken cancellationToken)
    {
        request.Leg = null;

        // A short code the site allows, such as the one for its voicemail, is a service of the site's own switch.
        if (!PhoneNumber.TryFromE164(request.To?.Trim(), out var destination))
        {
            return Task.FromResult(ReachInternally(request.To, leg => request.Leg = leg));
        }

        var userId = Read(request.Metadata, TelephonyConstants.RequestMetadata.SoftPhoneUserId);

        // The key of the phone's request makes a double click one attempt.
        var key = Read(request.Metadata, TelephonyConstants.RequestMetadata.IdempotencyKey);

        if (key is null || key.Length > MaximumRequestKeyLength)
        {
            key = IdGenerator.GenerateId();
        }

        return AuthorizeAsync(
            new OutboundContactRequest
            {
                SourceKey = sourceKey,
                Destination = destination,
                ActorUserId = userId,
                AttemptKey = $"soft-phone:{userId}:{key}",
            },
            request.From,
            OutboundLegRoles.Destination,
            provider,
            (leg, callerId) =>
            {
                request.Leg = leg;
                request.From = callerId;
            },
            cancellationToken);
    }

    private Task<TelephonyResult> AuthorizeTransferAsync(TransferRequest request, object provider, CancellationToken cancellationToken)
    {
        request.Leg = null;

        // The provider reaches a colleague on the phone they are signed in to.
        if (request.IsExtension)
        {
            return Task.FromResult<TelephonyResult>(null);
        }

        if (!PhoneNumber.TryFromE164(request.To?.Trim(), out var destination))
        {
            return Task.FromResult(ReachInternally(request.To, leg => request.Leg = leg));
        }

        return AuthorizeAsync(
            new OutboundContactRequest
            {
                SourceKey = TelephonyOutboundSources.SoftPhoneTransfer,
                Destination = destination,
                ConversationId = request.CallId,
                ActorUserId = Read(request.Metadata, TelephonyConstants.RequestMetadata.SoftPhoneUserId),
                AttemptKey = $"soft-phone-transfer:{IdGenerator.GenerateId()}",
            },
            callerId: null,
            OutboundLegRoles.Transfer,
            provider,
            (leg, _) => request.Leg = leg,
            cancellationToken);
    }

    private async Task<TelephonyResult> AuthorizeAsync(
        OutboundContactRequest request,
        string callerId,
        string role,
        object provider,
        Action<OutboundLeg, string> allowed,
        CancellationToken cancellationToken)
    {
        // The rules judge the number the person will see, which is the provider's own when the call names none.
        if (string.IsNullOrWhiteSpace(callerId) && provider is IDefaultCallerIdProvider defaults)
        {
            callerId = await defaults.GetDefaultCallerIdAsync(cancellationToken);
        }

        if (PhoneNumber.TryFromE164(callerId?.Trim(), out var shown))
        {
            request = request with { CallerId = shown };
        }

        var confirmation = await _outboundRulesGate.AuthorizeAsync(request, new OutboundConfirmOptions
        {
            LegRole = role,
        }, cancellationToken);

        TelephonyTelemetry.RecordDialScreening(
            TelephonyTelemetry.ScreeningStageOutboundRules,
            confirmation.IsAllowed,
            confirmation.Decision.ReasonCode);

        if (!confirmation.IsAllowed)
        {
            return new TelephonyResult
            {
                Error = await _decisionDescriber.DescribeAsync(confirmation.Decision, cancellationToken),
                ErrorCode = TelephonyConstants.ErrorCodes.NotAllowed,
                DecisionId = confirmation.Decision.DecisionId,
                OverridableReasons =
                [
                    .. confirmation.Decision.OverridableResults
                        .Select(result => _decisionDescriber.DescribeReason(result.ReasonCode))
                        .Distinct(StringComparer.Ordinal),
                ],
            };
        }

        allowed(confirmation.ToLeg(role), callerId);

        return null;
    }

    private TelephonyResult ReachInternally(string endpoint, Action<OutboundLeg> allowed)
    {
        if (string.IsNullOrWhiteSpace(endpoint) || OutboundLeg.ReachesTelephoneNumber(endpoint))
        {
            return TelephonyResult.Failed(
                S["Enter the number with its country code, for example +15551234567."].Value,
                TelephonyConstants.ErrorCodes.NotAllowed);
        }

        allowed(OutboundLeg.Internal(endpoint));

        return null;
    }

    private static string Read(IDictionary<string, string> metadata, string key)
        => metadata is not null && metadata.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    private static bool IsOwnExtension(ExtensionResolution resolution, string userId)
        => !string.IsNullOrWhiteSpace(userId) && string.Equals(resolution.UserId, userId.Trim(), StringComparison.Ordinal);

    private TelephonyResult OwnExtension()
        => TelephonyResult.Failed(S["That's your own extension."].Value);
}
