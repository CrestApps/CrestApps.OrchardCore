using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Proposals.Models;

/// <summary>
/// The person a proposal is sent to.
/// </summary>
public sealed class ProposalSigner
{
    /// <summary>
    /// The person's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// The person's e-mail address.
    /// </summary>
    public string Email { get; set; }

    /// <summary>
    /// The person as a record.
    /// </summary>
    public PartyRef Party { get; set; }
}
