using System.Globalization;
using CrestApps.Core;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Telemetry;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ContactCenter.Services;

/// <summary>
/// Describes a record's next call to the outbound rules and gives their answer in the dialer's words. It holds no rule
/// of its own: the campaign's limits are rules like the law's.
/// </summary>
public sealed class DefaultDialerEligibilityService : IDialerEligibilityService
{
    private readonly IContactCenterWorkStateService _workStateService;
    private readonly IContentManager _contentManager;
    private readonly IPhoneNumberService _phoneNumberService;
    private readonly IContactMethodsAccessor _contactMethods;
    private readonly ActivityOutboundRequests _requests;
    private readonly IOutboundRulesGate _gate;
    private readonly IOutboundDecisionDescriber _describer;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultDialerEligibilityService"/> class.
    /// </summary>
    /// <param name="workStateService">Knows how often the record was dialed.</param>
    /// <param name="contentManager">Reads the contact.</param>
    /// <param name="phoneNumberService">Reads a phone number.</param>
    /// <param name="contactMethods">Reads the contact's numbers.</param>
    /// <param name="requests">Describes the contact an activity stands for.</param>
    /// <param name="gate">The outbound rules.</param>
    /// <param name="describer">Describes a refusal.</param>
    /// <param name="logger">The logger.</param>
    public DefaultDialerEligibilityService(
        IContactCenterWorkStateService workStateService,
        IContentManager contentManager,
        IPhoneNumberService phoneNumberService,
        IContactMethodsAccessor contactMethods,
        ActivityOutboundRequests requests,
        IOutboundRulesGate gate,
        IOutboundDecisionDescriber describer,
        ILogger<DefaultDialerEligibilityService> logger)
    {
        _workStateService = workStateService;
        _contentManager = contentManager;
        _phoneNumberService = phoneNumberService;
        _contactMethods = contactMethods;
        _requests = requests;
        _gate = gate;
        _describer = describer;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<DialerEligibilityResult> EvaluateAsync(DialerEligibilityContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.Profile);
        ArgumentNullException.ThrowIfNull(context.Activity);

        var result = await EvaluateCoreAsync(context, cancellationToken);

        ContactCenterDiagnostics.RecordDialerEligibility(result.IsEligible, result.IsEligible ? null : result.Reason.ToString());

        return result;
    }

    private async Task<DialerEligibilityResult> EvaluateCoreAsync(DialerEligibilityContext context, CancellationToken cancellationToken)
    {
        var profile = context.Profile;
        var activity = context.Activity;

        // The activity's number is copied from the contact when the activity is created, and nothing refreshes it. A
        // record loaded before its contact had a number -- or whose number was added or corrected since -- kept an empty
        // destination, and agents were told "The activity has no destination to dial" on a contact that plainly has one.
        // The contact is asked for its number now, before the record is given up as undialable.
        if (string.IsNullOrEmpty(activity.PreferredDestination))
        {
            activity.PreferredDestination = await FindContactPhoneNumberAsync(activity, cancellationToken);
        }

        if (string.IsNullOrEmpty(activity.PreferredDestination))
        {
            return DialerEligibilityResult.Suppressed(
                DialerSuppressionReason.NoDestination,
                "The activity has no destination to dial.");
        }

        // The destination is canonicalized once, here, and every rule works from the canonical value. A destination that
        // cannot be canonicalized suppresses the attempt instead of being repaired into a digits-only approximation: that
        // approximation could not be matched against a do-not-call registry, and the registry answering "not listed" for
        // a number it never compared is how a call reaches a number that is on the list.
        if (!_phoneNumberService.TryParse(activity.PreferredDestination, profile.DefaultRegionCode, out var destination))
        {
            return DialerEligibilityResult.Suppressed(
                DialerSuppressionReason.NoDestination,
                "The activity destination is not a valid phone number, so it cannot be checked for compliance.");
        }

        var request = await CreateRequestAsync(context, destination, cancellationToken);
        var decision = context.IsPreview
            ? await _gate.PreviewAsync(request, cancellationToken: cancellationToken)
            : await _gate.DecideAsync(request, cancellationToken);

        if (decision.IsAllowed)
        {
            return DialerEligibilityResult.Eligible();
        }

        return DialerEligibilityResult.Suppressed(
            DialerSuppressionReasons.FromCode(decision.ReasonCode),
            await _describer.DescribeAsync(decision, cancellationToken),
            decision.GetRetryUtc());
    }

    private async Task<OutboundContactRequest> CreateRequestAsync(
        DialerEligibilityContext context,
        PhoneNumber destination,
        CancellationToken cancellationToken)
    {
        var profile = context.Profile;
        var activity = context.Activity;
        var isCallback = QueueCallbackDialerProfile.IsCallbackProfile(profile.ItemId);
        var workState = await _workStateService.GetAsync(activity.ItemId, cancellationToken);

        // The pre-attempt check looks at the attempt about to be made: the activity's own attempt number on its first
        // call, the one after it on a further call. The dispatch re-validation runs after that attempt was recorded,
        // so it checks the recorded attempt itself, or a single-attempt profile would suppress its only call.
        var attemptNumber = context.AttemptAlreadyCounted
            ? Math.Max(1, workState?.Attempts ?? activity.Attempts)
            : ContactCenterWorkState.NextAttemptNumber(workState, activity.Attempts);
        var dialNumber = (workState?.DialCount ?? 0) + (context.AttemptAlreadyCounted ? 0 : 1);

        var request = await _requests.CreateAsync(activity, GetSourceKey(profile), destination, cancellationToken);

        request = request with
        {
            CallerId = PhoneNumber.TryFromE164(context.CallerId?.Trim(), out var callerId) ? callerId : default,
            DialerProfileId = profile.ItemId,
            AttemptKey = DialerAttemptKeys.Get(activity.ItemId, dialNumber),
            Properties = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [ContactCenterOutboundProperties.AttemptNumber] = attemptNumber.ToString(CultureInfo.InvariantCulture),
                [ContactCenterOutboundProperties.AgentIsWaiting] = context.AgentIsWaiting ? bool.TrueString : bool.FalseString,
            },
        };

        if (profile.EnforceCallingWindow)
        {
            request = request with
            {
                HoursScheduleId = ResolveCallingCalendarId(profile, _phoneNumberService.GetRegionCode(destination)),
                HoursScheduleAtPersonsPlace = true,
            };
        }

        if (!isCallback)
        {
            return request;
        }

        // The campaign a callback belongs to says nothing about it: the person asked for this call.
        request = request with
        {
            Purpose = null,
            PurposeClaimedBy = null,
        };

        return activity.TryGet<RequestedCallback>(out var callback)
            ? request with
            {
                CallbackRequest = new OutboundCallbackRequest
                {
                    RequestedUtc = callback.RequestedUtc,
                    Number = _phoneNumberService.TryParse(callback.Number, profile.DefaultRegionCode, out var requested) ? requested : default,
                    AskedIn = callback.AskedIn,
                    RecordId = callback.CallbackRequestId,
                },
            }
            : request;
    }

    private static string GetSourceKey(DialerProfile profile)
        => QueueCallbackDialerProfile.IsCallbackProfile(profile.ItemId)
            ? ContactCenterOutboundSources.Callback
            : profile.Mode.IsAutomated() ? ContactCenterOutboundSources.PacedDial : ContactCenterOutboundSources.PreviewDial;

    private static string ResolveCallingCalendarId(DialerProfile profile, string regionCode)
    {
        if (!string.IsNullOrWhiteSpace(regionCode) &&
            profile.RegionalCallingCalendarIds.TryGetValue(regionCode, out var regionalCalendarId) &&
            !string.IsNullOrWhiteSpace(regionalCalendarId))
        {
            return regionalCalendarId;
        }

        return profile.CallingCalendarId;
    }

    private async Task<string> FindContactPhoneNumberAsync(OmnichannelActivity activity, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(activity.ContactContentItemId))
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var contact = await _contentManager.GetAsync(activity.ContactContentItemId, VersionOptions.Published);

        if (contact is null)
        {
            return null;
        }

        var phoneNumber = _contactMethods.Get(contact).GetPreferredPhoneNumber()?.PhoneNumber;

        if (!string.IsNullOrEmpty(phoneNumber) && _logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "Activity '{ActivityItemId}' had no number to dial; using its contact's current number instead.",
                activity.ItemId.SanitizeLogValue());
        }

        return phoneNumber;
    }
}
