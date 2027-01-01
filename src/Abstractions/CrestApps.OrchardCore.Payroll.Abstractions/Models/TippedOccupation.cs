using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// An occupation of the Treasury's list, whose code a W-2's box 14b and a 1099-NEC's box 1c report with the cash tips of a
/// person. The code 000 is for an occupation that is not on the list, whose tips don't qualify.
/// </summary>
public sealed class TippedOccupation : CatalogItem
{
    /// <summary>
    /// Gets or sets the code: three digits, such as 102.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets what the occupation is called.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the id of the official document the occupation comes from, in the source register.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets where in the document it is.
    /// </summary>
    public string SourcePage { get; set; }

    /// <summary>
    /// Gets or sets when the record was added.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the record was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}
