using CrestApps.OrchardCore.Omnichannel.Core.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// The outcome of creating or logging an activity.
/// </summary>
internal sealed class ActivityCreateResult
{
    /// <summary>
    /// Gets the activity, when it was stored.
    /// </summary>
    public OmnichannelActivity Activity { get; private init; }

    /// <summary>
    /// Gets the follow-up activities the disposition created.
    /// </summary>
    public IReadOnlyList<OmnichannelActivity> FollowUps { get; private init; } = [];

    /// <summary>
    /// Gets the refused fields.
    /// </summary>
    public IReadOnlyList<ActivityFieldError> Errors { get; private init; } = [];

    /// <summary>
    /// Gets why the activity was refused as a whole.
    /// </summary>
    public LocalizedString Refusal { get; private init; }

    /// <summary>
    /// Gets a value indicating whether the activity was created and, for an inbound one, completed.
    /// </summary>
    public bool Succeeded => Refusal is null && Errors.Count == 0 && Activity is not null;

    internal static ActivityCreateResult Created(OmnichannelActivity activity, IReadOnlyList<OmnichannelActivity> followUps = null)
        => new() { Activity = activity, FollowUps = followUps ?? [] };

    internal static ActivityCreateResult Refused(LocalizedString refusal, OmnichannelActivity activity = null)
        => new() { Refusal = refusal, Activity = activity };

    internal static ActivityCreateResult Invalid(IReadOnlyList<ActivityFieldError> errors)
        => new() { Errors = errors };
}
