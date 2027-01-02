using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;

/// <summary>
/// Writes the question the dialer asks the outbound rules about a record, so that a check ahead of time asks the same.
/// </summary>
public sealed class DialerContactRequests
{
    private readonly IContactCenterWorkStateService _workStateService;
    private readonly ActivityOutboundRequests _activities;
    private readonly IPhoneNumberService _phoneNumberService;

    /// <summary>
    /// Initializes a new instance of the <see cref="DialerContactRequests"/> class.
    /// </summary>
    /// <param name="workStateService">Knows how often a record was dialed.</param>
    /// <param name="activities">Writes the part that every activity has.</param>
    /// <param name="phoneNumberService">Reads phone numbers.</param>
    public DialerContactRequests(
        IContactCenterWorkStateService workStateService,
        ActivityOutboundRequests activities,
        IPhoneNumberService phoneNumberService)
    {
        _workStateService = workStateService;
        _activities = activities;
        _phoneNumberService = phoneNumberService;
    }

    /// <summary>
    /// Returns the question about a record.
    /// </summary>
    /// <param name="context">The record and the profile it is dialed with.</param>
    /// <param name="destination">The number.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task<OutboundContactRequest> CreateAsync(
        DialerEligibilityContext context,
        PhoneNumber destination,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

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

        var request = await _activities.CreateAsync(activity, GetSourceKey(profile), destination, cancellationToken);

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
}
