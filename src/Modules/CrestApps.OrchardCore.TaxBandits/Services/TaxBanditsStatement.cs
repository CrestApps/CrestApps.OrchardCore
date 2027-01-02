namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// One person's form at TaxBandits.
/// </summary>
/// <param name="ProfileId">The pay profile it is for, sent as the record's own number.</param>
/// <param name="RecordId">TaxBandits' id of it, or <see langword="null"/> when it didn't take it.</param>
/// <param name="Status">Where it stands, in capitals.</param>
/// <param name="Errors">What is wrong with it.</param>
/// <param name="Info">What a state still expects from the employer, as TaxBandits says it, or <see langword="null"/>.</param>
public sealed record TaxBanditsStatement(string ProfileId, string RecordId, string Status, IReadOnlyList<string> Errors, string Info = null)
{
    /// <summary>
    /// Gets a value indicating whether the agency took it.
    /// </summary>
    public bool IsAccepted
        => Status is "ACCEPTED" or "ACCEPTEDWITHERRORS";

    /// <summary>
    /// Gets a value indicating whether the agency refused it.
    /// </summary>
    public bool IsRejected
        => Status == "REJECTED";

    /// <summary>
    /// Gets a value indicating whether it can be sent: it never was, or it was refused. Any other one may be with the
    /// agency, which must not get it twice.
    /// </summary>
    public bool CanBeSent
        => IsRejected || Status is null or "CREATED" or "YET_TO_RETRANSMIT";
}
