using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;

/// <summary>
/// What a list of quarantined emails is narrowed to.
/// </summary>
public sealed class EmailQuarantineQuery
{
    /// <summary>
    /// Gets or sets part of the sender or the subject.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the cause, or <see langword="null"/> for every cause.
    /// </summary>
    public string Cause { get; set; }

    /// <summary>
    /// Gets or sets the status, or <see langword="null"/> for every status.
    /// </summary>
    public EmailQuarantineStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the address, or <see langword="null"/> for every address.
    /// </summary>
    public string AddressId { get; set; }
}
