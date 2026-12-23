using CrestApps.OrchardCore.Agreements.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Agreements.ViewModels;

/// <summary>
/// The General card of the agreement type editor.
/// </summary>
public class AgreementTypeViewModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the agreement kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets how many months an agreement made from it runs.
    /// </summary>
    public int? TermMonths { get; set; }

    /// <summary>
    /// Gets or sets the currency of its amounts.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets whether the currency can't be changed here, because the person may not view the prices it is of.
    /// </summary>
    [BindNever]
    public bool CurrencyIsKept { get; set; }

    /// <summary>
    /// Gets or sets whether it is offered.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the kinds to pick from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Kinds { get; set; } = [];
}

/// <summary>
/// The kind of an agreement type in its list row.
/// </summary>
public class AgreementTypeKindViewModel
{
    /// <summary>
    /// Gets or sets the type.
    /// </summary>
    public AgreementType Type { get; set; }

    /// <summary>
    /// Gets or sets the kind's name.
    /// </summary>
    public string KindName { get; set; }
}