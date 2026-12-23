using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Agreements.ViewModels;

/// <summary>
/// The Recurring Lines card of the agreement editor.
/// </summary>
public class AgreementAdditionsViewModel
{
    /// <summary>
    /// Gets or sets the lines; the editor adds new ones from a template row.
    /// </summary>
    public List<AdditionRowViewModel> Rows { get; set; } = [];

    /// <summary>
    /// Gets or sets the keys the rows were posted under, when the page comes back after a refused save, so each row is
    /// drawn under its own key (<see cref="AgreementRepeaterRows.KeyOf"/>).
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> RowKeys { get; set; } = [];

    /// <summary>
    /// Gets or sets the agreement's currency.
    /// </summary>
    [BindNever]
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the quantity sources to pick from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Sources { get; set; } = [];

    [BindNever]
    public string ProductSearchUrl { get; set; }

    [BindNever]
    public IReadOnlyDictionary<string, string> ProductNames { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets or sets the tax categories to pick from; empty without the Taxation feature.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> TaxCategories { get; set; } = [];
}

/// <summary>
/// A recurring line in the editor.
/// </summary>
public class AdditionRowViewModel
{
    /// <summary>Gets or sets the line's id; empty for a new one.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets whether the row adds a line.</summary>
    public bool IsNew { get; set; }

    /// <summary>Gets or sets what the line says on the invoice; empty leaves a new row out.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets the product billed.</summary>
    public string ProductId { get; set; }

    /// <summary>Gets or sets the fixed quantity.</summary>
    public decimal Quantity { get; set; } = 1;

    /// <summary>Gets or sets the quantity source.</summary>
    public string QuantitySource { get; set; }

    /// <summary>Gets or sets the unit price per period.</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>Gets or sets the unit cost per period.</summary>
    public decimal UnitCost { get; set; }

    /// <summary>Gets or sets how often it is billed.</summary>
    public AdditionFrequency Frequency { get; set; }

    /// <summary>Gets or sets whether it is billed in advance or in arrears.</summary>
    public AdditionTiming Timing { get; set; }

    /// <summary>Gets or sets how a part period is billed.</summary>
    public AdditionProRata ProRata { get; set; }

    /// <summary>Gets or sets the first day.</summary>
    public DateOnly? Start { get; set; }

    /// <summary>Gets or sets the last day.</summary>
    public DateOnly? End { get; set; }

    /// <summary>Gets or sets the tax category; empty for the product's.</summary>
    public string TaxCategoryCode { get; set; }

    /// <summary>Gets or sets how it is taxed whatever its category; empty as its category says.</summary>
    public TaxTreatment? TaxTreatment { get; set; }

    /// <summary>Gets or sets whether to remove the line.</summary>
    public bool Remove { get; set; }
}