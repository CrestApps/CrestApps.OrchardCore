using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Says which activity is scheduled or logged for whom, or which ones change, before a person approves it.
/// </summary>
internal sealed class ActivityCallDescriber : IAIToolCallDescriber
{
    private readonly IContentManager _contentManager;
    private readonly IOmnichannelActivityManager _activities;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActivityCallDescriber"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="activities">The activities.</param>
    /// <param name="localClock">The user's or the site's time zone.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ActivityCallDescriber(
        IContentManager contentManager,
        IOmnichannelActivityManager activities,
        ILocalClock localClock,
        IStringLocalizer<ActivityCallDescriber> stringLocalizer)
    {
        _contentManager = contentManager;
        _activities = activities;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
        // The access rule let the caller edit the activities of the contact, or each activity the call names.
        => toolName == CreateOmnichannelActivityTool.TheName
            ? await DescribeCreateAsync(arguments, cancellationToken)
            : await DescribeUpdateAsync(arguments, cancellationToken);

    private async Task<string> DescribeCreateAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var contactId = AIModuleTools.ReadString(arguments, "contactId");
        var contact = contactId is null ? null : await _contentManager.GetAsync(contactId, VersionOptions.Published);

        if (contact is null)
        {
            return S["This will be refused: the contact or lead was not found."];
        }

        if (string.Equals(AIModuleTools.ReadString(arguments, "mode"), "logInbound", StringComparison.OrdinalIgnoreCase))
        {
            return AIModuleTools.ReadString(arguments, "disposition") is { } disposition
                ? S["Log a call or message that came in from {0}, with the outcome '{1}'. What the outcome sets off, such as a follow-up, happens too.", contact.DisplayText, disposition]
                : S["Log a call or message that came in from {0}.", contact.DisplayText];
        }

        var (due, problem) = await ActivityToolArguments.ReadDueAsync(arguments.Services, arguments, "scheduledAt");

        if (due is null || problem is not null)
        {
            return null;
        }

        var (assignee, unknown) = await FindAssigneeAsync(arguments, cancellationToken);

        return (assignee, unknown) switch
        {
            (_, true) => S["This will be refused: the person to assign it to was not found."],
            (null, _) => S["Schedule an activity for {0} on {1}, for you to do.", contact.DisplayText, await AIToolCallText.LocalTimeAsync(_localClock, due.Value)],
            _ => S["Schedule an activity for {0} on {1}, for '{2}' to do.", contact.DisplayText, await AIToolCallText.LocalTimeAsync(_localClock, due.Value), assignee],
        };
    }

    private async Task<string> DescribeUpdateAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        if (!AIModuleTools.TryReadStrings(arguments, "ids", out var ids))
        {
            return null;
        }

        var found = new List<OmnichannelActivity>();

        foreach (var id in ids.Distinct(StringComparer.Ordinal))
        {
            if (await _activities.FindByIdAsync(id, cancellationToken) is { } activity)
            {
                found.Add(activity);
            }
        }

        if (found.Count == 0)
        {
            return S["This will be refused: none of the activities was found."];
        }

        var contacts = await ActivityToolSupport.GetContactsAsync(arguments.Services, found);
        var names = AIToolCallText.Names(found.Select(activity => contacts.TryGetValue(activity.ContactContentItemId ?? string.Empty, out var contact) ? contact.DisplayText : null));
        var changes = new List<string>();
        var (due, _) = await ActivityToolArguments.ReadDueAsync(arguments.Services, arguments, "scheduledAt");

        if (due is { } dueUtc)
        {
            changes.Add(S["move to {0}", await AIToolCallText.LocalTimeAsync(_localClock, dueUtc)]);
        }

        if (AIModuleTools.ReadString(arguments, "assignedTo") is not null)
        {
            var (assignee, unknown) = await FindAssigneeAsync(arguments, cancellationToken);

            if (unknown)
            {
                return S["This will be refused: the person to assign them to was not found."];
            }

            changes.Add(assignee is null ? S["assign to you"] : S["assign to '{0}'", assignee]);
        }

        if (AIModuleTools.ReadString(arguments, "urgencyLevel") is { } urgency)
        {
            changes.Add(S["set the urgency to {0}", urgency]);
        }

        if (AIModuleTools.ReadString(arguments, "instructions") is not null || AIModuleTools.ReadString(arguments, "subject") is not null)
        {
            changes.Add(S["change the instructions or the subject"]);
        }

        if (AIModuleTools.ReadString(arguments, "disposition") is not null || AIModuleTools.ReadString(arguments, "notes") is not null)
        {
            changes.Add(S["correct the outcome or the notes"]);
        }

        if (changes.Count == 0)
        {
            return null;
        }

        return names.Length == 0
            ? S.Plural(found.Count, "Change 1 activity: {1}.", "Change {0} activities: {1}.", string.Join(", ", changes)).Value
            : S.Plural(found.Count, "Change 1 activity of {1}: {2}.", "Change {0} activities of {1}: {2}.", names, string.Join(", ", changes)).Value;
    }

    // Null for the signed-in user.
    private static async Task<(string UserName, bool IsUnknown)> FindAssigneeAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        if (AIModuleTools.ReadString(arguments, "assignedTo") is not { } reference)
        {
            return (null, false);
        }

        var caller = AIToolCallerPrincipal.GetSignedIn(arguments.Services);
        var (userId, problem) = await ActivityToolArguments.FindAssigneeAsync(arguments.Services, reference, caller, cancellationToken);

        return problem is not null || userId is null ? (null, true) : (reference, false);
    }
}
