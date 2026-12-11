using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.ViewModels;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// How the tax rule and tax table editors read their fields into a record: the Taxation drivers and the
/// <c>saveTaxRule</c> and <c>saveTaxTable</c> AI tools call these, so a value typed on the page and one given in the chat
/// are trimmed, cleared and ordered the same way. Checks stay in the records' handlers.
/// </summary>
internal static class TaxRuleEditorRules
{
    /// <summary>
    /// Fills the editor's fields of a tax rule from the record.
    /// </summary>
    /// <param name="model">The editor's fields.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="isNew">Whether the rule is being created.</param>
    public static void Read(TaxRuleViewModel model, TaxRule rule, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(rule);

        model.IsNew = isNew;
        model.Name = rule.Name;
        model.Enabled = rule.Enabled;
        model.Priority = rule.Priority;
        model.TaxType = rule.TaxType;
        model.TaxName = rule.TaxName;
        model.TaxCode = rule.TaxCode;
        model.JurisdictionId = rule.JurisdictionId;
        model.CategoryCode = rule.CategoryCode;
        model.CustomerType = rule.CustomerType;
        model.IncludedInPrice = rule.IncludedInPrice;
        model.IsCompound = rule.IsCompound;
        model.ReverseCharge = rule.ReverseCharge;
        model.AppliesToShipping = rule.AppliesToShipping;
        model.MinimumAmount = rule.MinimumAmount;
        model.ThresholdBasis = rule.ThresholdBasis;
        model.MaximumAmount = rule.MaximumAmount;
        model.EffectiveFromUtc = rule.EffectiveFromUtc;
        model.EffectiveToUtc = rule.EffectiveToUtc;
    }

    /// <summary>
    /// Writes the editor's general fields into a tax rule. The name is set only when the rule is created.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="model">The editor's fields.</param>
    /// <param name="isNew">Whether the rule is being created.</param>
    public static void Apply(TaxRule rule, TaxRuleViewModel model, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(model);

        if (isNew)
        {
            rule.Name = model.Name?.Trim();
        }

        rule.Enabled = model.Enabled;
        rule.Priority = model.Priority;
        rule.TaxType = model.TaxType?.Trim();
        rule.TaxName = string.IsNullOrWhiteSpace(model.TaxName) ? null : model.TaxName.Trim();
        rule.TaxCode = model.TaxCode?.Trim();
        rule.JurisdictionId = string.IsNullOrEmpty(model.JurisdictionId) ? null : model.JurisdictionId;
        rule.CategoryCode = string.IsNullOrEmpty(model.CategoryCode) ? null : model.CategoryCode.Trim();
        rule.CustomerType = model.CustomerType;
        rule.IncludedInPrice = model.IncludedInPrice;
        rule.IsCompound = model.IsCompound;
        rule.ReverseCharge = model.ReverseCharge;
        rule.AppliesToShipping = model.AppliesToShipping;
        rule.MinimumAmount = model.MinimumAmount;
        rule.ThresholdBasis = model.ThresholdBasis;
        rule.MaximumAmount = model.MaximumAmount;
        rule.EffectiveFromUtc = model.EffectiveFromUtc;
        rule.EffectiveToUtc = model.EffectiveToUtc;
    }

    /// <summary>
    /// Writes the calculation fields of a rule's method: only the inputs the method takes are kept, the others are cleared.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="model">The calculation fields.</param>
    /// <param name="inputs">The inputs the rule's calculation method takes.</param>
    public static void ApplyMethod(TaxRule rule, TaxRuleMethodViewModel model, TaxCalculationMethodInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(model);

        rule.Rate = inputs.HasFlag(TaxCalculationMethodInputs.Rate) ? model.Rate : null;
        rule.FixedAmount = inputs.HasFlag(TaxCalculationMethodInputs.FixedAmount) ? model.FixedAmount : null;

        // The rule that a table-driven method needs a table is the handler's, so a recipe enforces it too.
        rule.TaxTableId = inputs.HasFlag(TaxCalculationMethodInputs.TaxTable) && !string.IsNullOrEmpty(model.TaxTableId)
            ? model.TaxTableId
            : null;
    }

    /// <summary>
    /// Writes the editor's fields into a tax table: the name only when the table is created, and the rows in order of
    /// their minimum.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="model">The editor's fields.</param>
    /// <param name="isNew">Whether the table is being created.</param>
    public static void ApplyTable(TaxTable table, TaxTableViewModel model, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(model);

        if (isNew)
        {
            table.Name = model.Name?.Trim();
        }

        table.EffectiveFromUtc = model.EffectiveFromUtc;
        table.EffectiveToUtc = model.EffectiveToUtc;
        table.Rows = model.Rows?
            .Where(row => row is not null)
            .OrderBy(row => row.Minimum)
            .Select(row => new TaxTableRow
            {
                Minimum = row.Minimum,
                Maximum = row.Maximum,
                Rate = row.Rate,
                FixedAmount = row.FixedAmount,
                BaseAmount = row.BaseAmount,
            })
            .ToList() ?? [];
    }

    /// <summary>
    /// Writes a product's taxation fields as the Taxation part's editor does: the external code only when the type shows
    /// it, the category and classification only when the type lets a product override them (the type's defaults
    /// otherwise), and the classification only when the type shows it.
    /// </summary>
    /// <param name="part">The product's Taxation part.</param>
    /// <param name="settings">The part's settings on the product's type.</param>
    /// <param name="taxable">Whether the product is taxed.</param>
    /// <param name="categoryCode">The tax category code.</param>
    /// <param name="classificationCode">The tax classification code.</param>
    /// <param name="externalTaxCode">The external tax code.</param>
    public static void ApplyPart(TaxationPart part, TaxationPartSettings settings, bool taxable, string categoryCode, string classificationCode, string externalTaxCode)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(settings);

        part.Taxable = taxable;

        if (settings.ShowExternalTaxCode)
        {
            part.ExternalTaxCode = externalTaxCode;
        }

        if (settings.AllowClassificationOverride)
        {
            part.TaxCategoryCode = categoryCode;

            if (settings.ShowClassification)
            {
                part.TaxClassificationCode = classificationCode;
            }
        }
        else
        {
            part.TaxCategoryCode = settings.DefaultTaxCategoryCode;
            part.TaxClassificationCode = settings.DefaultTaxClassificationCode;
        }
    }
}
