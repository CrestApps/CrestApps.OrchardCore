using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.Taxation.Core.Models;

/// <summary>
/// A tax table or a rule that ships.
/// </summary>
/// <param name="Id">Its id, or <see langword="null"/> when it is matched another way.</param>
/// <param name="Name">What it is called.</param>
/// <param name="IsTable">Whether it is a tax table.</param>
/// <param name="State">How it compares with the site's.</param>
/// <param name="Differences">The fields that differ.</param>
/// <param name="Data">It, as a recipe writes it.</param>
public sealed record ShippedIncomeTaxEntry(string Id, string Name, bool IsTable, ShippedIncomeTaxState State, IReadOnlyList<ShippedIncomeTaxDifference> Differences, JsonObject Data)
{
    /// <summary>
    /// Says whether it is added, or replaces the site's.
    /// </summary>
    /// <param name="replace">The ids of the entries whose shipped values replace the site's.</param>
    /// <returns><see langword="true"/> when the site doesn't have it, or has it with other values and it is named.</returns>
    public bool IsChosen(ICollection<string> replace)
        => State == ShippedIncomeTaxState.New || (State == ShippedIncomeTaxState.Different && replace?.Contains(Id) == true);
}
