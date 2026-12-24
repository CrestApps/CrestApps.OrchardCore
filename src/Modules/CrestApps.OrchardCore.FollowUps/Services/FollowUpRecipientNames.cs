using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// The names of the people and organizations follow-ups are sent to, for the list and the timeline.
/// </summary>
/// <remarks>
/// The feature that names a kind of party may be off, and a party may be gone. The follow-up still goes to that recipient,
/// so the pages always say who it is for, by its reference when it has no name.
/// </remarks>
public sealed class FollowUpRecipientNames
{
    private readonly IPartyDirectory _parties;
    private readonly FollowUpUserNames _userNames;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpRecipientNames"/> class.
    /// </summary>
    /// <param name="parties">The party directory.</param>
    /// <param name="userNames">The user names, for a user when no feature registers a source of users.</param>
    public FollowUpRecipientNames(IPartyDirectory parties, FollowUpUserNames userNames)
    {
        _parties = parties;
        _userNames = userNames;
    }

    /// <summary>
    /// Gets a recipient's name.
    /// </summary>
    /// <param name="recipient">The recipient.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The name, the reference as <c>Kind:Id</c> when nothing names it, or <see langword="null"/> for no recipient.</returns>
    public async Task<string> GetAsync(PartyRef recipient, CancellationToken cancellationToken = default)
    {
        if (recipient.IsEmpty)
        {
            return null;
        }

        var name = await _parties.GetNameAsync(recipient, cancellationToken);

        if (string.IsNullOrWhiteSpace(name) && string.Equals(recipient.Kind, PartyKinds.User, StringComparison.OrdinalIgnoreCase))
        {
            name = await _userNames.GetAsync(recipient.Id, cancellationToken);
        }

        return string.IsNullOrWhiteSpace(name) ? recipient.ToString() : name;
    }
}
