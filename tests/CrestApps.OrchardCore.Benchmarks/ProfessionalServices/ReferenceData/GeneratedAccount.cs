namespace CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;

/// <summary>
/// A generated customer account. A benchmark maps it onto the Accounts module's account record. Accounts with a low
/// index own more tickets and projects than the others, as large customers do.
/// </summary>
public sealed record GeneratedAccount
{
    /// <summary>
    /// Gets the zero-based position of the record within its kind.
    /// </summary>
    public int Index { get; init; }

    /// <summary>
    /// Gets the stable identifier, such as <c>acc-00001</c>.
    /// </summary>
    public string Id { get; init; }

    /// <summary>
    /// Gets the account name.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// Gets the service tier, one of <see cref="ProfessionalServicesReferenceVocabulary.AccountTiers"/>.
    /// </summary>
    public string Tier { get; init; }

    /// <summary>
    /// Gets the identifier of the staff member who owns the account.
    /// </summary>
    public string OwnerStaffId { get; init; }

    /// <summary>
    /// Gets the IANA time zone of the account.
    /// </summary>
    public string TimeZoneId { get; init; }

    /// <summary>
    /// Gets when the account was created, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; init; }
}
