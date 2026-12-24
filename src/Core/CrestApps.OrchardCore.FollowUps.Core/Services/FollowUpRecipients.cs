using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// The one spelling a follow-up's recipient is stored and looked up in. Kinds of party compare without case, and a database
/// may not.
/// </summary>
internal static class FollowUpRecipients
{
    /// <summary>
    /// Spells the kind of a recipient as its party source does. A kind no source knows stays as it is.
    /// </summary>
    public static PartyRef Normalize(IPartyDirectory parties, PartyRef recipient)
    {
        if (recipient.IsEmpty)
        {
            return recipient;
        }

        // Users have a source only while a feature adds one.
        return string.Equals(recipient.Kind, PartyKinds.User, StringComparison.OrdinalIgnoreCase)
            ? new PartyRef(PartyKinds.User, recipient.Id)
            : new PartyRef(parties.GetSource(recipient.Kind)?.Kind ?? recipient.Kind, recipient.Id);
    }
}
