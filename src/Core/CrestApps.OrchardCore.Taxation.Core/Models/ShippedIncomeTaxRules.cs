using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.Taxation.Core.Models;

/// <summary>
/// The rules of a jurisdiction and year, or a list of records, that ship with the product, compared with the site's.
/// </summary>
public sealed class ShippedIncomeTaxRules
{
    /// <summary>Gets or sets the name it is chosen by, such as <c>us-mi-2027</c>.</summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets what a list of records is called, such as Tax agencies (United States). Rules have none: they are
    /// called by their jurisdiction and year.
    /// </summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the jurisdiction, such as US or US-MI.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the year.</summary>
    public int Year { get; set; }

    /// <summary>Gets or sets what ships, in the order it is added: tables, then rules.</summary>
    public IReadOnlyList<ShippedIncomeTaxEntry> Entries { get; set; } = [];

    /// <summary>Gets how many entries the site doesn't have.</summary>
    public int New
        => Entries.Count(entry => entry.State == ShippedIncomeTaxState.New);

    /// <summary>Gets how many entries the site has with other figures.</summary>
    public int Different
        => Entries.Count(entry => entry.State == ShippedIncomeTaxState.Different);
}
