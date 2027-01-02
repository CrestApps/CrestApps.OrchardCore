using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Models;

/// <summary>
/// How the business appears on the EFT files one of its accounts sends. What only one file format needs, such as
/// <see cref="Cpa005OriginatorSettings"/>, is kept in <c>Properties</c>.
/// </summary>
public sealed class EftOriginatorProfile : CatalogItem, INameAwareModel, IModifiedUtcAwareModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether files are sent with it.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the business's own account the money leaves from. Returned payments go back to it.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the name of the file format, such as <c>Cpa005</c>.
    /// </summary>
    public string Format { get; set; }

    /// <summary>
    /// Gets or sets the most one file may send, or <see langword="null"/> for no limit.
    /// </summary>
    public decimal? MaxFileCredits { get; set; }

    /// <summary>
    /// Gets or sets when it was added.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}
