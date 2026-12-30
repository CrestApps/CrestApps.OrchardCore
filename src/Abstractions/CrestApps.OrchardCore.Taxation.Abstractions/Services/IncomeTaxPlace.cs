using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Taxation.Models;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// A place a period's work was done.
/// </summary>
public sealed class IncomeTaxPlace
{
    /// <summary>
    /// Gets or sets the jurisdictions of the place, from the country down.
    /// </summary>
    public IList<string> Jurisdictions { get; set; } = [];

    /// <summary>
    /// Gets or sets the part of the period's pay earned there, from 0 to 1.
    /// </summary>
    public decimal Share { get; set; }

    /// <summary>
    /// Gets or sets the hours worked there, or <see langword="null"/>.
    /// </summary>
    public decimal? Hours { get; set; }
}
