using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Extensions;

namespace CrestApps.OrchardCore.Taxation.Core.TaxForms;

/// <summary>
/// What a form a site already has gets from a newer version of the recipe that added it: a migration names each new
/// thing, so what a site removed or changed on purpose is not put back.
/// </summary>
public sealed class TaxFormUpgrade
{
    /// <summary>Gets the form's stored name, such as US-W2.</summary>
    public required string Form { get; init; }

    /// <summary>Gets whether the recipe did not have the form before, so a site without it gets it.</summary>
    public bool IsNew { get; init; }

    /// <summary>Gets the numbers of the fields the recipe did not have before.</summary>
    public IReadOnlyList<string> Fields { get; init; } = [];

    /// <summary>
    /// Gets the fields whose formula the recipe changed, each with the formula shipped before: a site's own formula is
    /// kept.
    /// </summary>
    public IReadOnlyDictionary<string, string> Formulas { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Gets the fields whose label the recipe changed, each with the label shipped before: a site's own label is kept.
    /// </summary>
    public IReadOnlyDictionary<string, string> Labels { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets the names of the yearly values the recipe has years for it did not have before.</summary>
    public IReadOnlyList<string> Values { get; init; } = [];

    /// <summary>Gets whether every check of the recipe is new to the form.</summary>
    public bool Checks { get; init; }

    /// <summary>Gets whether the form gets the recipe's text on how it is filed, when it has none.</summary>
    public bool FilingInstructions { get; init; }

    /// <summary>
    /// Gets what else the form gets, such as a setting of its source, or <see langword="null"/>: it says whether it
    /// changed the form.
    /// </summary>
    public Func<TaxForm, bool> Configure { get; init; }

    /// <summary>Gets the description shipped before, replaced by the recipe's while the form still has it.</summary>
    public string Description { get; init; }
}
