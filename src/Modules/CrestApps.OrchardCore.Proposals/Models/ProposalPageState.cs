namespace CrestApps.OrchardCore.Proposals.Models;

/// <summary>
/// What a client finds behind the link of a proposal.
/// </summary>
public enum ProposalPageState
{
    /// <summary>
    /// The link opens nothing.
    /// </summary>
    Invalid = 0,

    /// <summary>
    /// Something waits for a signature.
    /// </summary>
    Open = 1,

    /// <summary>
    /// Everything is signed.
    /// </summary>
    Signed = 2,

    /// <summary>
    /// The client declined it.
    /// </summary>
    Declined = 3,

    /// <summary>
    /// Its last day passed.
    /// </summary>
    Expired = 4,

    /// <summary>
    /// It was taken back.
    /// </summary>
    Withdrawn = 5,

    /// <summary>
    /// It was revised, so another one takes its place.
    /// </summary>
    Replaced = 6,

    /// <summary>
    /// The visitor is signed in as someone other than the signer.
    /// </summary>
    WrongPerson = 7,

    /// <summary>
    /// It can't be opened for signing now.
    /// </summary>
    Unavailable = 8,

    /// <summary>
    /// It was signed and then closed without an agreement.
    /// </summary>
    Closed = 9,
}
