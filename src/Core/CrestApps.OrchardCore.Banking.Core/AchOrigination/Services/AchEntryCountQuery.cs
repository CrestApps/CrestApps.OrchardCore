using CrestApps.OrchardCore.SourceAccess;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// The entries of one originator to count. Test entries, entries of rejected files and entries sent before files were
/// recorded are left out: none of them says how many of the payments sent came back. Leave out the files that were not
/// sent yet with <see cref="ExcludedFileIds"/>.
/// </summary>
public sealed class AchEntryCountQuery
{
    /// <summary>
    /// Gets or sets the originator profile.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether debits are counted instead of credits.
    /// </summary>
    public bool IsDebit { get; set; }

    /// <summary>
    /// Gets or sets the first moment, or <see langword="null"/>.
    /// </summary>
    public DateTime? FromUtc { get; set; }

    /// <summary>
    /// Gets or sets the moment the period ends before, or <see langword="null"/>.
    /// </summary>
    public DateTime? ToUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether only returned entries are counted.
    /// </summary>
    public bool ReturnedOnly { get; set; }

    /// <summary>
    /// Gets or sets the return codes to count, or <see langword="null"/> for any.
    /// </summary>
    public IReadOnlyList<string> ReturnCodes { get; set; }

    /// <summary>
    /// Gets or sets the files whose entries are not counted, such as those not sent yet.
    /// </summary>
    public IReadOnlyList<string> ExcludedFileIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the sources the person may see.
    /// </summary>
    public SourceAccessFilter Access { get; set; } = SourceAccessFilter.Unrestricted;
}
