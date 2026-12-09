using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Taxation.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Taxation.AI;

/// <summary>
/// Adds or changes a sales tax rule, as the Tax Rules page's editor does: a rule is created for one calculation method (its
/// source, fixed afterwards) and its name is set at creation; the fields go through <see cref="TaxRuleEditorRules"/>, as
/// the editor's drivers write them, and the rule's handler checks them, with <c>ManageTaxation</c>.
/// </summary>
/// <remarks>
/// An exception to "no dedicated save tools for setup records": a rule's calculation method is chosen when it is created
/// (<c>taxation/rules/create/{source}</c>), which the record tools cannot pass, so the <c>taxRule</c> kind is read-only and
/// names this tool.
/// </remarks>
internal sealed class SaveTaxRuleTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveTaxRule";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "id": { "type": "string", "description": "The id of the rule to change, from listRecords with the kind taxRule. Left out, a new rule is added." },
        "method": { "type": "string", "description": "For a new rule: its calculation method, such as Percentage, FixedAmount, PerUnit, PerWeight, PerVolume, Progressive, Threshold or TaxTable. It can't change afterwards." },
        "name": { "type": "string", "description": "For a new rule: its name, unique among the rules. It can't change afterwards." },
        "enabled": { "type": "boolean", "description": "Whether the rule applies." },
        "priority": { "type": "integer", "description": "The order rules apply in, lowest first." },
        "taxType": { "type": "string", "description": "The tax type's name, such as Sales Tax or VAT (listRecords with the kind taxType). Needed for a new rule." },
        "taxName": { "type": "string", "description": "The name the tax line shows, such as 'State tax'." },
        "taxCode": { "type": "string", "description": "The tax's code, for reports and filings." },
        "jurisdictionId": { "type": "string", "description": "The id of the jurisdiction it applies in (listRecords with the kind taxJurisdiction); an empty text for any." },
        "categoryCode": { "type": "string", "description": "The tax category code it applies to (listRecords with the kind taxCategory); an empty text for any." },
        "customerType": { "type": "string", "enum": ["any", "B2C", "B2B"], "description": "The customers it applies to." },
        "includedInPrice": { "type": "boolean", "description": "Whether prices already include the tax." },
        "isCompound": { "type": "boolean", "description": "Whether it is worked out on the price plus the taxes before it." },
        "reverseCharge": { "type": "boolean", "description": "Whether the buyer accounts for the tax (reverse charge)." },
        "appliesToShipping": { "type": "boolean", "description": "Whether it applies to shipping too." },
        "minimumAmount": { "type": ["number", "null"], "description": "The amount it starts to apply from; null for none." },
        "maximumAmount": { "type": ["number", "null"], "description": "The amount it applies up to; null for none." },
        "thresholdBasis": { "type": "string", "enum": ["Item", "Order"], "description": "Whether the minimum and maximum are of each item or the whole order." },
        "rate": { "type": ["number", "null"], "description": "The rate in percent, for a method that takes one (Percentage, Progressive...)." },
        "fixedAmount": { "type": ["number", "null"], "description": "The amount, for a method that takes one (FixedAmount, PerUnit, PerWeight, PerVolume)." },
        "taxTableId": { "type": ["string", "null"], "description": "The tax table's id, for a method that looks its rate up in one (TaxTable, Progressive, Threshold): listRecords with the kind taxTable." },
        "effectiveFrom": { "type": ["string", "null"], "description": "The first day it applies, as yyyy-MM-dd; null for always." },
        "effectiveTo": { "type": ["string", "null"], "description": "The last day it applies, as yyyy-MM-dd; null for no end." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds a sales tax rule for a calculation method (percentage, fixed amount, per unit, per weight or volume, progressive, threshold or tax table), or changes one: tax type, jurisdiction, category, customer type, rate, amount or table, priority, included in price, compound, reverse charge, shipping, limits and dates. Only the fields given change.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.ManageTaxation;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<INamedSourceCatalogManager<TaxRule>>();
        var id = Read(arguments, "id");
        TaxRule rule;
        var isNew = id is null;

        if (isNew)
        {
            var methods = services.GetRequiredService<IOptions<TaxCalculationMethodOptions>>().Value.Methods;

            if (Read(arguments, "method") is not { } methodName || !methods.TryGetValue(methodName, out var entry))
            {
                return $"Nothing was saved: give the new rule's calculation method, one of {string.Join(", ", methods.Keys.Order(StringComparer.Ordinal))}.";
            }

            rule = await manager.NewAsync(entry.Name, cancellationToken: cancellationToken);

            // The tool requires an explicit tax type. Let the handler report a missing choice instead of
            // silently applying the model's sales tax default to a new rule.
            rule.TaxType = null;
        }
        else
        {
            rule = await manager.FindByIdAsync(id, cancellationToken);

            if (rule is null)
            {
                return $"Nothing was saved: no tax rule has the id '{id}'. List them with listRecords and the kind taxRule.";
            }

            if (Read(arguments, "method") is { } givenMethod && !string.Equals(givenMethod, rule.Source, StringComparison.OrdinalIgnoreCase))
            {
                return $"Nothing was saved: a rule's calculation method is chosen when it is created; this one is {rule.Source}. Add a new rule for another method.";
            }

            if (Read(arguments, "name") is { } name && !string.Equals(name, rule.Name, StringComparison.Ordinal))
            {
                return "Nothing was saved: a rule's name is set when it is created and can't change.";
            }
        }

        var calculation = services.GetRequiredService<ITaxCalculationMethodProvider>().GetMethod(rule.Source);
        var inputs = calculation?.Inputs ?? TaxCalculationMethodInputs.None;
        var model = new TaxRuleViewModel();

        TaxRuleEditorRules.Read(model, rule, isNew);

        if (Apply(arguments, model) is { } error)
        {
            return $"Nothing was saved: {error}";
        }

        var method = new TaxRuleMethodViewModel { Rate = rule.Rate, FixedAmount = rule.FixedAmount, TaxTableId = rule.TaxTableId };

        foreach (var (field, input) in new[] { ("rate", TaxCalculationMethodInputs.Rate), ("fixedAmount", TaxCalculationMethodInputs.FixedAmount), ("taxTableId", TaxCalculationMethodInputs.TaxTable) })
        {
            if (arguments.ContainsKey(field) && !inputs.HasFlag(input))
            {
                return $"Nothing was saved: the {rule.Source} method takes no {field}.";
            }
        }

        if (!TryReadNullableDecimal(arguments, "rate", out var rate, out var hasRate) || !TryReadNullableDecimal(arguments, "fixedAmount", out var amount, out var hasAmount))
        {
            return "Nothing was saved: give rate and fixedAmount as numbers.";
        }

        method.Rate = hasRate ? rate : method.Rate;
        method.FixedAmount = hasAmount ? amount : method.FixedAmount;

        if (arguments.ContainsKey("taxTableId"))
        {
            method.TaxTableId = Read(arguments, "taxTableId");

            if (method.TaxTableId is not null && await services.GetRequiredService<INamedCatalog<TaxTable>>().FindByIdAsync(method.TaxTableId, cancellationToken) is null)
            {
                return $"Nothing was saved: no tax table has the id '{method.TaxTableId}'. List them with listRecords and the kind taxTable.";
            }
        }

        TaxRuleEditorRules.Apply(rule, model, isNew);

        if (calculation is not null)
        {
            TaxRuleEditorRules.ApplyMethod(rule, method, inputs);
        }

        var validation = await manager.ValidateAsync(rule, cancellationToken);

        if (!validation.Succeeded)
        {
            return "Nothing was saved: " + string.Join(" ", validation.Errors.Select(problem => problem.ErrorMessage));
        }

        if (isNew)
        {
            await manager.CreateAsync(rule, cancellationToken);
        }
        else
        {
            await manager.UpdateAsync(rule, cancellationToken: cancellationToken);
        }

        return Json(new
        {
            saved = true,
            created = isNew,
            id = rule.ItemId,
            name = rule.Name,
            method = rule.Source,
            taxType = rule.TaxType,
            rate = rule.Rate,
            fixedAmount = rule.FixedAmount,
            taxTableId = rule.TaxTableId,
            enabled = rule.Enabled,
            message = isNew ? "The tax rule has been added." : "The tax rule has been changed.",
            note = "Read the whole rule with getRecord and the kind taxRule.",
        });
    }

    // Writes the general fields given onto the editor's fields; a field left out keeps its value.
    private static string Apply(AIFunctionArguments arguments, TaxRuleViewModel model)
    {
        if (arguments.ContainsKey("name"))
        {
            model.Name = Read(arguments, "name");
        }

        if (ReadBool(arguments, "enabled") is { } enabled)
        {
            model.Enabled = enabled;
        }

        if (!TryReadInt(arguments, "priority", out var priority))
        {
            return "give the priority as a whole number.";
        }

        model.Priority = priority ?? model.Priority;

        foreach (var (field, set) in new (string, Action<string>)[]
        {
            ("taxType", value => model.TaxType = value),
            ("taxName", value => model.TaxName = value),
            ("taxCode", value => model.TaxCode = value),
            ("jurisdictionId", value => model.JurisdictionId = value),
            ("categoryCode", value => model.CategoryCode = value),
        })
        {
            if (arguments.ContainsKey(field))
            {
                set(Read(arguments, field) ?? string.Empty);
            }
        }

        if (Read(arguments, "customerType") is { } customerType)
        {
            if (string.Equals(customerType, "any", StringComparison.OrdinalIgnoreCase))
            {
                model.CustomerType = null;
            }
            else if (Enum.TryParse<CustomerTaxType>(customerType, ignoreCase: true, out var parsed))
            {
                model.CustomerType = parsed;
            }
            else
            {
                return "give customerType as any, B2C or B2B.";
            }
        }

        model.IncludedInPrice = ReadBool(arguments, "includedInPrice") ?? model.IncludedInPrice;
        model.IsCompound = ReadBool(arguments, "isCompound") ?? model.IsCompound;
        model.ReverseCharge = ReadBool(arguments, "reverseCharge") ?? model.ReverseCharge;
        model.AppliesToShipping = ReadBool(arguments, "appliesToShipping") ?? model.AppliesToShipping;

        if (!TryReadNullableDecimal(arguments, "minimumAmount", out var minimum, out var hasMinimum) || !TryReadNullableDecimal(arguments, "maximumAmount", out var maximum, out var hasMaximum))
        {
            return "give minimumAmount and maximumAmount as numbers, or null for none.";
        }

        model.MinimumAmount = hasMinimum ? minimum : model.MinimumAmount;
        model.MaximumAmount = hasMaximum ? maximum : model.MaximumAmount;

        if (Read(arguments, "thresholdBasis") is { } basis)
        {
            if (!Enum.TryParse<TaxThresholdBasis>(basis, ignoreCase: true, out var parsed))
            {
                return "give thresholdBasis as Item or Order.";
            }

            model.ThresholdBasis = parsed;
        }

        foreach (var (field, set) in new (string, Action<DateTime?>)[]
        {
            ("effectiveFrom", value => model.EffectiveFromUtc = value),
            ("effectiveTo", value => model.EffectiveToUtc = value),
        })
        {
            if (!arguments.ContainsKey(field))
            {
                continue;
            }

            if (!TryReadDate(arguments, field, out var date))
            {
                return $"give {field} as yyyy-MM-dd, or null for none.";
            }

            // Effective dates are pure dates, stored at midnight as the editor's date field posts them.
            set(date?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        }

        return null;
    }

    // A number, or null to clear it; whether the argument was given at all.
    private static bool TryReadNullableDecimal(AIFunctionArguments arguments, string name, out decimal? value, out bool given)
    {
        given = arguments.ContainsKey(name);

        return TryReadDecimal(arguments, name, out value);
    }
}

/// <summary>
/// Deletes a sales tax rule, as the Tax Rules page's delete button does, with <c>ManageTaxation</c>. Nothing refers to a
/// rule, so nothing is checked first; it cannot be undone, so it asks for approval.
/// </summary>
internal sealed class DeleteTaxRuleTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteTaxRule";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "id": { "type": "string", "description": "The rule's id, from listRecords with the kind taxRule." }
      },
      "required": ["id"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes a sales tax rule. Orders and invoices already taxed keep their tax.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.ManageTaxation;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<INamedSourceCatalogManager<TaxRule>>();
        var id = Read(arguments, "id");

        if (id is null || await manager.FindByIdAsync(id, cancellationToken) is not { } rule)
        {
            return $"Nothing was deleted: no tax rule has the id '{id}'. List them with listRecords and the kind taxRule.";
        }

        return await manager.DeleteAsync(rule, cancellationToken)
            ? Json(new { deleted = true, id = rule.ItemId, name = rule.Name, message = "The tax rule has been deleted." })
            : "Nothing was deleted: the tax rule could not be deleted.";
    }
}

/// <summary>
/// Adds or changes a tax table that table-based tax rules look their rate up in, as the Tax Tables page's editor does: its
/// name is set at creation, its rows replace the old ones in order of their minimum (<see cref="TaxRuleEditorRules.ApplyTable"/>),
/// and its handler checks them, with <c>ManageTaxation</c>.
/// </summary>
/// <remarks>
/// An exception to "no dedicated save tools for setup records", decided for issue #1412 with the tax rules: the
/// <c>taxTable</c> kind is read-only and names this tool.
/// </remarks>
internal sealed class SaveTaxTableTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveTaxTable";

    private const int MaxRows = 200;

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "id": { "type": "string", "description": "The id of the table to change, from listRecords with the kind taxTable. Left out, a new table is added." },
        "name": { "type": "string", "description": "For a new table: its name, unique among the tables. It can't change afterwards." },
        "effectiveFrom": { "type": ["string", "null"], "description": "The first day it applies, as yyyy-MM-dd; null for always." },
        "effectiveTo": { "type": ["string", "null"], "description": "The last day it applies, as yyyy-MM-dd; null for no end." },
        "rows": {
          "type": "array",
          "description": "Every row of the table, replacing the rows it had. Left out, the rows are kept.",
          "items": {
            "type": "object",
            "properties": {
              "minimum": { "type": "number", "description": "The amount the row starts at." },
              "maximum": { "type": ["number", "null"], "description": "The amount the row ends at; null for the one open-ended row." },
              "rate": { "type": "number", "description": "The rate in percent." },
              "fixedAmount": { "type": "number", "description": "A fixed amount of tax for the row." },
              "baseAmount": { "type": "number", "description": "The tax of the rows below, for progressive tables." }
            },
            "required": ["minimum"],
            "additionalProperties": false
          }
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds a tax table, or changes one: its effective dates and its rows (minimum, maximum, rate, fixed amount, base amount). Rows given replace the table's rows; only one row may be open-ended.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.ManageTaxation;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<INamedCatalogManager<TaxTable>>();
        var id = Read(arguments, "id");
        var isNew = id is null;
        TaxTable table;

        if (isNew)
        {
            table = await manager.NewAsync(cancellationToken: cancellationToken);
        }
        else
        {
            table = await manager.FindByIdAsync(id, cancellationToken);

            if (table is null)
            {
                return $"Nothing was saved: no tax table has the id '{id}'. List them with listRecords and the kind taxTable.";
            }

            if (Read(arguments, "name") is { } name && !string.Equals(name, table.Name, StringComparison.Ordinal))
            {
                return "Nothing was saved: a table's name is set when it is created and can't change.";
            }
        }

        var model = new TaxTableViewModel
        {
            Name = isNew ? Read(arguments, "name") : table.Name,
            EffectiveFromUtc = table.EffectiveFromUtc,
            EffectiveToUtc = table.EffectiveToUtc,
            Rows = [.. table.Rows.Select(row => new TaxTableRowViewModel
            {
                Minimum = row.Minimum,
                Maximum = row.Maximum,
                Rate = row.Rate,
                FixedAmount = row.FixedAmount,
                BaseAmount = row.BaseAmount,
            })],
        };

        foreach (var (field, set) in new (string, Action<DateTime?>)[]
        {
            ("effectiveFrom", value => model.EffectiveFromUtc = value),
            ("effectiveTo", value => model.EffectiveToUtc = value),
        })
        {
            if (!arguments.ContainsKey(field))
            {
                continue;
            }

            if (!TryReadDate(arguments, field, out var date))
            {
                return $"Nothing was saved: give {field} as yyyy-MM-dd, or null for none.";
            }

            set(date?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        }

        if (ReadJson(arguments, "rows") is { } rows)
        {
            if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > MaxRows)
            {
                return $"Nothing was saved: give rows as a list of at most {MaxRows} rows.";
            }

            model.Rows = [];

            foreach (var row in rows.EnumerateArray())
            {
                if (ReadRow(row) is not { } parsed)
                {
                    return "Nothing was saved: each row needs a minimum, and its maximum, rate, fixed amount and base amount are numbers.";
                }

                model.Rows.Add(parsed);
            }
        }

        TaxRuleEditorRules.ApplyTable(table, model, isNew);

        var validation = await manager.ValidateAsync(table, cancellationToken);

        if (!validation.Succeeded)
        {
            return "Nothing was saved: " + string.Join(" ", validation.Errors.Select(problem => problem.ErrorMessage));
        }

        if (isNew)
        {
            await manager.CreateAsync(table, cancellationToken);
        }
        else
        {
            await manager.UpdateAsync(table, cancellationToken: cancellationToken);
        }

        return Json(new
        {
            saved = true,
            created = isNew,
            id = table.ItemId,
            name = table.Name,
            effectiveFrom = table.EffectiveFromUtc?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            effectiveTo = table.EffectiveToUtc?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            rows = table.Rows.Select(row => new
            {
                minimum = row.Minimum,
                maximum = row.Maximum,
                rate = row.Rate,
                fixedAmount = row.FixedAmount,
                baseAmount = row.BaseAmount,
            }),
            message = isNew ? "The tax table has been added." : "The tax table has been changed.",
        });
    }

    private static TaxTableRowViewModel ReadRow(JsonElement row)
    {
        if (row.ValueKind != JsonValueKind.Object || !TryNumber(row, "minimum", required: true, out var minimum))
        {
            return null;
        }

        if (!TryNumber(row, "maximum", required: false, out var maximum) ||
            !TryNumber(row, "rate", required: false, out var rate) ||
            !TryNumber(row, "fixedAmount", required: false, out var fixedAmount) ||
            !TryNumber(row, "baseAmount", required: false, out var baseAmount))
        {
            return null;
        }

        return new TaxTableRowViewModel
        {
            Minimum = minimum ?? 0,
            Maximum = maximum,
            Rate = rate ?? 0,
            FixedAmount = fixedAmount ?? 0,
            BaseAmount = baseAmount ?? 0,
        };
    }

    private static bool TryNumber(JsonElement row, string name, bool required, out decimal? value)
    {
        value = null;

        if (!row.TryGetProperty(name, out var property) || property.ValueKind == JsonValueKind.Null)
        {
            return !required;
        }

        if (property.ValueKind == JsonValueKind.Number && property.TryGetDecimal(out var number))
        {
            value = number;

            return true;
        }

        return false;
    }
}

/// <summary>
/// Deletes a tax table nothing uses, as the Tax Tables page's delete button does, with the page's in-use check
/// (<see cref="TaxTableUses"/>: the tax rules and other modules' records such as income tax rules) and
/// <c>ManageTaxation</c>. It cannot be undone, so it asks for approval.
/// </summary>
internal sealed class DeleteTaxTableTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteTaxTable";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "id": { "type": "string", "description": "The table's id, from listRecords with the kind taxTable." }
      },
      "required": ["id"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes a tax table that no tax rule or income tax rule uses.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.ManageTaxation;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<INamedCatalogManager<TaxTable>>();
        var id = Read(arguments, "id");

        if (id is null || await manager.FindByIdAsync(id, cancellationToken) is not { } table)
        {
            return $"Nothing was deleted: no tax table has the id '{id}'. List them with listRecords and the kind taxTable.";
        }

        var uses = await TaxTableUses.FindAsync(table, services.GetRequiredService<INamedCatalog<TaxRule>>(), services.GetServices<ITaxTableUsage>(), cancellationToken);

        if (uses.RuleCount > 0)
        {
            return $"Nothing was deleted: {uses.RuleCount} tax rule(s) use the table. Change or delete those rules first.";
        }

        if (uses.Others.Count > 0)
        {
            return $"Nothing was deleted: the table is used by {string.Join(", ", uses.Others)}. Change or delete them first.";
        }

        return await manager.DeleteAsync(table, cancellationToken)
            ? Json(new { deleted = true, id = table.ItemId, name = table.Name, message = "The tax table has been deleted." })
            : "Nothing was deleted: the tax table could not be deleted.";
    }
}
