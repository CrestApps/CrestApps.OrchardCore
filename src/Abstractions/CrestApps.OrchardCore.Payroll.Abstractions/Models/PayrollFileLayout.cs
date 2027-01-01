using System.Text.Json.Nodes;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// The layout of a file an agency takes, from its own document: which records it has, and what is in each position or
/// column. A year's layout is a record of its own when the agency publishes one each year.
/// </summary>
public sealed class PayrollFileLayout : CatalogItem
{
    /// <summary>
    /// Gets or sets the kind of file.
    /// </summary>
    public PayrollFileLayoutFormat Format { get; set; }

    /// <summary>
    /// Gets or sets whose file it is: a state, such as US-OH, a program of it with a file of its own, such as US-WA-PFML,
    /// or US.
    /// </summary>
    public string File { get; set; }

    /// <summary>
    /// Gets or sets the name, such as Ohio.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the first year the layout is for, or <see langword="null"/> when it has none.
    /// </summary>
    public int? FirstYear { get; set; }

    /// <summary>
    /// Gets or sets the last year the layout is for, or <see langword="null"/>.
    /// </summary>
    public int? LastYear { get; set; }

    /// <summary>
    /// Gets or sets the layout itself, whose members depend on <see cref="Format"/>.
    /// </summary>
    public JsonObject Layout { get; set; }

    /// <summary>
    /// Gets or sets the title and edition of the agency's document.
    /// </summary>
    public string SourceTitle { get; set; }

    /// <summary>
    /// Gets or sets the address of the agency's document.
    /// </summary>
    public string SourceUrl { get; set; }

    /// <summary>
    /// Gets or sets when the record was added.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the record was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets whether the layout is for a year.
    /// </summary>
    /// <param name="year">The year.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool AppliesTo(int year)
        => (FirstYear is null || FirstYear <= year) && (LastYear is null || LastYear >= year);
}
