namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// An entry of usage under an agreement, as a usage provider reports it: minutes of work by default, or an amount of
/// money or a number of incidents (<see cref="Unit"/>).
/// </summary>
public sealed class AgreementUsage
{
    /// <summary>
    /// Gets or sets the provider that reported it.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the entry's own id at its provider, such as a time entry's: the same when the entry is moved, changed
    /// or finished again, and the same for every piece of an entry that was split. A closed period keeps what it counted by
    /// it, so later periods count only what the entry gained since. Without it an entry is known by <see cref="SourceRef"/>
    /// and <see cref="StartUtc"/>, and one that starts at another time is another entry.
    /// </summary>
    public string EntryId { get; set; }

    /// <summary>
    /// Gets or sets what the usage was spent on, in the provider's terms, such as <c>Ticket:4k...</c>.
    /// </summary>
    public string SourceRef { get; set; }

    /// <summary>
    /// Gets or sets a short description, such as the ticket's number and subject.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the person who did the work, if any. Time that person deleted and logged again, for the same
    /// <see cref="SourceRef"/> and day, isn't counted twice; without a person it is.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets that person's name.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets when the usage started, in UTC. It decides the period the usage counts in.
    /// </summary>
    public DateTime StartUtc { get; set; }

    /// <summary>
    /// Gets or sets the minutes of work, before the agreement's rounding, when <see cref="Unit"/> is
    /// <see cref="AgreementUsageUnit.Minutes"/>.
    /// </summary>
    public double Minutes { get; set; }

    /// <summary>
    /// Gets or sets what the entry counts. Providers that report time leave it at
    /// <see cref="AgreementUsageUnit.Minutes"/>.
    /// </summary>
    public AgreementUsageUnit Unit { get; set; }

    /// <summary>
    /// Gets or sets the amount of money or the number of incidents, when <see cref="Unit"/> is
    /// <see cref="AgreementUsageUnit.Money"/> or <see cref="AgreementUsageUnit.Incidents"/>.
    /// </summary>
    public decimal Quantity { get; set; }

    /// <summary>
    /// Gets or sets the currency of a <see cref="AgreementUsageUnit.Money"/> entry.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the entitlement the usage draws, when the provider knows it; otherwise it draws the agreement's first
    /// entitlement of its unit.
    /// </summary>
    public string EntitlementId { get; set; }

    /// <summary>
    /// Gets the amount the entry counts in its unit: the minutes for time, otherwise <see cref="Quantity"/>.
    /// </summary>
    public decimal Amount
        => Unit == AgreementUsageUnit.Minutes ? (decimal)Math.Round(Minutes, 6) : Quantity;
}
