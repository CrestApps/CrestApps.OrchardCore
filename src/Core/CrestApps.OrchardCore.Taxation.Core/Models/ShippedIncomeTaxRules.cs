using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.Taxation.Core.Models;

/// <summary>
/// The rules of a jurisdiction and year that ship with the product, compared with the site's.
/// </summary>
public sealed class ShippedIncomeTaxRules
{
    /// <summary>Gets or sets the name it is chosen by, such as <c>us-mi-2027</c>.</summary>
    public string Id { get; set; }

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

/// <summary>
/// A tax table or a rule that ships.
/// </summary>
/// <param name="Id">Its id, or <see langword="null"/> when it is matched another way.</param>
/// <param name="Name">What it is called.</param>
/// <param name="IsTable">Whether it is a tax table.</param>
/// <param name="State">How it compares with the site's.</param>
/// <param name="Differences">The fields that differ.</param>
/// <param name="Data">It, as a recipe writes it.</param>
public sealed record ShippedIncomeTaxEntry(string Id, string Name, bool IsTable, ShippedIncomeTaxState State, IReadOnlyList<ShippedIncomeTaxDifference> Differences, JsonObject Data);

/// <summary>
/// A field whose value on the site isn't the shipped one.
/// </summary>
/// <param name="Field">The field.</param>
/// <param name="Site">The site's value, as text; empty when it has none.</param>
/// <param name="Shipped">The shipped value, as text; empty when it has none.</param>
public sealed record ShippedIncomeTaxDifference(string Field, string Site, string Shipped);

/// <summary>
/// How something that ships compares with what a site has.
/// </summary>
public enum ShippedIncomeTaxState
{
    /// <summary>The site doesn't have it.</summary>
    New,

    /// <summary>The site has it, the same.</summary>
    Same,

    /// <summary>The site has it with other figures: someone changed it there, or the shipped ones were corrected.</summary>
    Different,
}
