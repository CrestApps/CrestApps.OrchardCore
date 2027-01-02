using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.Taxation.Core.Models;

/// <summary>
/// A field whose value on the site isn't the shipped one.
/// </summary>
/// <param name="Field">The field.</param>
/// <param name="Site">The site's value, as text; empty when it has none.</param>
/// <param name="Shipped">The shipped value, as text; empty when it has none.</param>
public sealed record ShippedIncomeTaxDifference(string Field, string Site, string Shipped);
