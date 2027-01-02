using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.Taxation.Core.Models;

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
