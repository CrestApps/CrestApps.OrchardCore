using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Taxation.AI;

/// <summary>
/// Describes an income tax rule for the record tools and the income tax tools: every value of the rule, the payer's own
/// value (<see cref="IncomeTaxRule.PayerValue"/>), and whether it was checked against the agency's publications.
/// </summary>
internal static class IncomeTaxRuleProjection
{
    /// <summary>
    /// Describes a rule.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The description.</returns>
    public static object Describe(IncomeTaxRule rule)
        => new
        {
            id = rule.ItemId,
            name = rule.Name,
            taxCode = rule.TaxCode,
            jurisdiction = rule.Jurisdiction,
            collectedBy = rule.CollectedBy,
            byPlaceOfWork = rule.ByPlaceOfWork,
            exceptJurisdictions = rule.ExceptJurisdictions,
            residency = rule.Residency.ToString(),
            exclusiveGroup = rule.ExclusiveGroup,
            groupPriority = rule.GroupPriority,
            electionsFrom = rule.ElectionsFrom,
            category = rule.Category,
            incomeKinds = rule.IncomeKinds.Select(kind => kind.ToString()),
            payer = rule.Payer.ToString(),
            source = rule.Source,
            method = rule.Method,
            rate = rule.Rate,
            payerValue = rule.PayerValue,
            fixedAmount = rule.FixedAmount,
            taxTableId = rule.TaxTableId,
            wageBase = rule.WageBase,
            wageThreshold = rule.WageThreshold,
            yearlyExemption = rule.YearlyExemption,
            yearlyMaximum = rule.YearlyMaximum,
            exemptionAllowance = rule.ExemptionAllowance,
            shareOfTaxCode = rule.ShareOfTaxCode,
            shareMultiplier = rule.ShareMultiplier,
            tables = rule.Tables is { Count: > 0 } ? rule.Tables : null,
            parameters = rule.Parameters is { Count: > 0 } ? rule.Parameters : null,
            annualize = rule.Annualize,
            usesElections = rule.UsesElections,
            allowanceAmount = rule.AllowanceAmount,
            deductedTaxCodes = rule.DeductedTaxCodes is { Count: > 0 } ? rule.DeductedTaxCodes : null,
            supplementalRate = rule.SupplementalRate,
            supplementalExcessRate = rule.SupplementalExcessRate,
            supplementalExcessThreshold = rule.SupplementalExcessThreshold,

            // Effective dates are pure dates, shown as entered.
            effectiveFrom = rule.EffectiveFrom == default ? null : rule.EffectiveFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            effectiveTo = rule.EffectiveTo?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            enabled = rule.Enabled,
            verified = rule.IsVerified,
            verifiedBy = rule.VerifiedBy,
            verificationSource = rule.VerificationSource,
        };
}

/// <summary>
/// Adds or changes an income tax rule, as the Income Tax Rules page's editor does: a rule is created for one kind (its
/// source, fixed afterwards, as "Add income tax rule" offers them), and only the values its kind owns are taken; the
/// rule's handler checks them, and any change clears the rule's verification, with <c>ManageIncomeTaxRules</c>.
/// </summary>
/// <remarks>
/// An exception to "no dedicated save tools for setup records": a rule's kind is chosen when it is created
/// (<c>?source=</c>), which the record tools cannot pass, and its withholding tables and parameters are keyed lists the
/// editor replay does not post, so the <c>incomeTaxRule</c> kind is read-only and names this tool.
/// </remarks>
internal sealed class SaveIncomeTaxRuleTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveIncomeTaxRule";

    private const int MaxListLength = 50;

    // The values a rule's kind owns (IncomeTaxRuleSource.Fields), by argument name.
    private static readonly (string Argument, string Field)[] _calculationFields =
    [
        ("rate", nameof(IncomeTaxRule.Rate)),
        ("payerValue", nameof(IncomeTaxRule.PayerValue)),
        ("fixedAmount", nameof(IncomeTaxRule.FixedAmount)),
        ("taxTableId", nameof(IncomeTaxRule.TaxTableId)),
        ("wageBase", nameof(IncomeTaxRule.WageBase)),
        ("wageThreshold", nameof(IncomeTaxRule.WageThreshold)),
        ("yearlyExemption", nameof(IncomeTaxRule.YearlyExemption)),
        ("yearlyMaximum", nameof(IncomeTaxRule.YearlyMaximum)),
        ("exemptionAllowance", nameof(IncomeTaxRule.ExemptionAllowance)),
        ("shareOfTaxCode", nameof(IncomeTaxRule.ShareOfTaxCode)),
        ("shareMultiplier", nameof(IncomeTaxRule.ShareMultiplier)),
        ("annualize", nameof(IncomeTaxRule.Annualize)),
        ("usesElections", nameof(IncomeTaxRule.UsesElections)),
        ("allowanceAmount", nameof(IncomeTaxRule.AllowanceAmount)),
        ("supplementalRate", nameof(IncomeTaxRule.SupplementalRate)),
        ("supplementalExcessRate", nameof(IncomeTaxRule.SupplementalExcessRate)),
        ("supplementalExcessThreshold", nameof(IncomeTaxRule.SupplementalExcessThreshold)),
        ("deductedTaxCodes", nameof(IncomeTaxRule.DeductedTaxCodes)),
        ("tables", nameof(IncomeTaxRule.Tables)),
        ("parameters", nameof(IncomeTaxRule.Parameters)),
    ];

    private static readonly string[] _tableMethods = [TaxCalculationMethodNames.TaxTable, TaxCalculationMethodNames.Progressive, TaxCalculationMethodNames.Threshold];

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "id": { "type": "string", "description": "The id of the rule to change, from listRecords with the kind incomeTaxRule. Left out, a new rule is added." },
        "source": { "type": "string", "description": "For a new rule: its kind, such as FlatRate, ShareOfTax, TaxTable, FixedAmount or a country's withholding method. It can't change afterwards." },
        "name": { "type": "string", "description": "The rule's name." },
        "taxCode": { "type": "string", "description": "The tax's code, such as US-MI-SIT. Versions of a tax share it and may not overlap in time." },
        "jurisdiction": { "type": "string", "description": "Where the tax applies, such as US-MI." },
        "collectedBy": { "type": ["string", "null"], "description": "The agency that collects it, when not the jurisdiction's." },
        "byPlaceOfWork": { "type": "boolean", "description": "true when it applies by where the person works, not where they live." },
        "exceptJurisdictions": { "type": "array", "items": { "type": "string" }, "description": "Jurisdictions it doesn't apply in." },
        "residency": { "type": "string", "enum": ["Any", "Resident", "Nonresident"], "description": "Whom it applies to." },
        "exclusiveGroup": { "type": ["string", "null"], "description": "A group of rules of which only the one with the lowest priority applies." },
        "groupPriority": { "type": "integer", "description": "The rule's priority in its group." },
        "electionsFrom": { "type": ["string", "null"], "description": "The jurisdiction whose certificate elections the rule reads." },
        "category": { "type": "string", "description": "The tax category, such as IncomeTax." },
        "incomeKinds": { "type": "array", "items": { "type": "string", "enum": ["Employment", "Contractor", "Pension", "Other"] }, "description": "The kinds of income it taxes." },
        "payer": { "type": "string", "enum": ["Employee", "Employer"], "description": "Who pays it." },
        "effectiveFrom": { "type": "string", "description": "The first day it applies, as yyyy-MM-dd. Needed for a new rule." },
        "effectiveTo": { "type": ["string", "null"], "description": "The last day it applies, as yyyy-MM-dd; null for no end." },
        "enabled": { "type": "boolean", "description": "Whether it applies." },
        "tableMethod": { "type": "string", "enum": ["TaxTable", "Progressive", "Threshold"], "description": "For a TaxTable kind: how the table is read." },
        "rate": { "type": ["number", "null"], "description": "The rate in percent (FlatRate)." },
        "payerValue": { "type": ["string", "null"], "enum": ["Rate", "Multiplier", null], "description": "Rate: each payer's own rate from their registration (FlatRate); Multiplier: each payer's own multiplier (ShareOfTax); null: the rule's own." },
        "fixedAmount": { "type": ["number", "null"], "description": "The amount each pay (FixedAmount)." },
        "taxTableId": { "type": ["string", "null"], "description": "The tax table's id (TaxTable): listRecords with the kind taxTable." },
        "wageBase": { "type": ["number", "null"], "description": "The most income taxed in a year." },
        "wageThreshold": { "type": ["number", "null"], "description": "The income in a year it starts at." },
        "yearlyExemption": { "type": ["number", "null"], "description": "The income in a year it never taxes." },
        "yearlyMaximum": { "type": ["number", "null"], "description": "The most tax in a year." },
        "exemptionAllowance": { "type": ["number", "null"], "description": "The amount of each exemption claimed." },
        "shareOfTaxCode": { "type": ["string", "null"], "description": "The code of the tax this is a share of (ShareOfTax)." },
        "shareMultiplier": { "type": ["number", "null"], "description": "The share of that tax, such as 0.5 (ShareOfTax)." },
        "annualize": { "type": "boolean", "description": "Whether pay is worked out on a yearly basis through the table." },
        "usesElections": { "type": "boolean", "description": "Whether the person's certificate elections apply." },
        "allowanceAmount": { "type": ["number", "null"], "description": "The amount of each allowance claimed." },
        "supplementalRate": { "type": ["number", "null"], "description": "The flat rate on bonuses and commissions." },
        "supplementalExcessRate": { "type": ["number", "null"], "description": "The rate on bonuses and commissions above the threshold." },
        "supplementalExcessThreshold": { "type": ["number", "null"], "description": "The yearly amount of bonuses and commissions the excess rate starts at." },
        "deductedTaxCodes": { "type": "array", "items": { "type": "string" }, "description": "The codes of the taxes deducted first (a state certificate's)." },
        "tables": { "type": "object", "additionalProperties": { "type": "string" }, "description": "For a withholding method: the tax table id of each table the method names." },
        "parameters": { "type": "object", "additionalProperties": { "type": "number" }, "description": "For a withholding method: the value of each parameter the method names." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds an income tax withholding or contribution rule of a kind (flat rate, share of another tax, tax table, fixed amount or a country's withholding method), or changes one: the tax, where and to whom it applies, the dates, and the values its kind takes, such as the rate, the payer's own rate (payerValue), the table, the wage base or the method's tables and parameters. Only the fields given change; a change clears the rule's verification.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.ManageIncomeTaxRules;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<IIncomeTaxRuleManager>();
        var sources = services.GetRequiredService<IOptions<IncomeTaxRuleSourceOptions>>().Value.Sources;
        var id = Read(arguments, "id");
        var isNew = id is null;
        IncomeTaxRule rule;

        if (isNew)
        {
            if (Read(arguments, "source") is not { } sourceName || !sources.TryGetValue(sourceName, out var chosen))
            {
                return $"Nothing was saved: give the new rule's kind (source), one of {string.Join(", ", sources.Keys.Order(StringComparer.Ordinal))}.";
            }

            rule = await manager.NewAsync(cancellationToken: cancellationToken);

            // As "Add income tax rule" does: the kind and its method are set from the start.
            rule.Source = chosen.Name;
            rule.Method = chosen.Method ?? TaxCalculationMethodNames.TaxTable;
        }
        else
        {
            rule = await manager.FindByIdAsync(id, cancellationToken);

            if (rule is null)
            {
                return $"Nothing was saved: no income tax rule has the id '{id}'. List them with listRecords and the kind incomeTaxRule.";
            }

            if (Read(arguments, "source") is { } sourceName && !string.Equals(sourceName, rule.Source, StringComparison.OrdinalIgnoreCase))
            {
                return $"Nothing was saved: a rule's kind is chosen when it is created; this one is {rule.Source}. Add a new rule of the other kind.";
            }
        }

        if (rule.Source is null || !sources.TryGetValue(rule.Source, out var source))
        {
            return $"Nothing was saved: the feature that adds the rule's kind ({rule.Source}) is off, so how the tax is worked out can't be changed here.";
        }

        if (_calculationFields.FirstOrDefault(field => arguments.ContainsKey(field.Argument) && !source.Fields.Contains(field.Field)) is { Argument: { } notOwned })
        {
            return $"Nothing was saved: a {source.Name} rule takes no {notOwned}. It takes {string.Join(", ", _calculationFields.Where(field => source.Fields.Contains(field.Field)).Select(field => field.Argument))}.";
        }

        // A refused change is forgotten, so a later change in the same chat message reads the rule as stored.
        string Refuse(string problem)
        {
            if (!isNew)
            {
                services.GetService<YesSqlSession>()?.Detach(rule, TaxationConstants.IncomeTaxCollectionName);
            }

            return $"Nothing was saved: {problem}";
        }

        if ((ApplyGeneral(arguments, rule) ?? ApplyCalculation(arguments, rule)) is { } error)
        {
            return Refuse(error);
        }

        if (Read(arguments, "tableMethod") is { } tableMethod)
        {
            if (!string.Equals(source.Name, IncomeTaxRuleSources.TaxTable, StringComparison.OrdinalIgnoreCase))
            {
                return Refuse("only a TaxTable rule takes a tableMethod.");
            }

            if (_tableMethods.FirstOrDefault(method => string.Equals(method, tableMethod, StringComparison.OrdinalIgnoreCase)) is not { } known)
            {
                return Refuse($"give tableMethod as {string.Join(", ", _tableMethods)}.");
            }

            rule.Method = known;
        }

        if (source.UsesWithholdingEditor && source.Method is { } methodName &&
            services.GetServices<IIncomeTaxWithholdingMethod>().FirstOrDefault(method => string.Equals(method.Name, methodName, StringComparison.OrdinalIgnoreCase)) is { } withholding)
        {
            if (rule.Tables.Keys.FirstOrDefault(key => withholding.Tables.All(table => table.Key != key)) is { } table)
            {
                return Refuse($"the {withholding.Name} method has no table '{table}'. It reads {string.Join(", ", withholding.Tables.Select(entry => entry.Key))}.");
            }

            if (rule.Parameters.Keys.FirstOrDefault(key => withholding.Parameters.All(parameter => parameter.Key != key)) is { } parameter)
            {
                return Refuse($"the {withholding.Name} method has no parameter '{parameter}'. It reads {string.Join(", ", withholding.Parameters.Select(entry => entry.Key))}.");
            }
        }

        // Values left from another kind of rule would still apply unseen, so the editor drops them; so does the chat.
        IncomeTaxRuleSources.ClearNotOwned(rule, source.Fields);

        var validation = await manager.ValidateAsync(rule, cancellationToken);

        if (!validation.Succeeded)
        {
            return Refuse(string.Join(" ", validation.Errors.Select(problem => problem.ErrorMessage)));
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
            rule = IncomeTaxRuleProjection.Describe(rule),
            message = isNew
                ? "The income tax rule has been added. Mark it checked against the agency's publications with verifyIncomeTaxRule."
                : "The income tax rule has been changed, so its verification was cleared. Check it again with verifyIncomeTaxRule.",
        });
    }

    private static string ApplyGeneral(AIFunctionArguments arguments, IncomeTaxRule rule)
    {
        foreach (var (field, set) in new (string, Action<string>)[]
        {
            ("name", value => rule.Name = value),
            ("taxCode", value => rule.TaxCode = value),
            ("jurisdiction", value => rule.Jurisdiction = value),
            ("collectedBy", value => rule.CollectedBy = value),
            ("exclusiveGroup", value => rule.ExclusiveGroup = value),
            ("electionsFrom", value => rule.ElectionsFrom = value),
            ("category", value => rule.Category = value),
        })
        {
            if (arguments.ContainsKey(field))
            {
                var value = Read(arguments, field);

                if (value?.Length > MaxTextLength)
                {
                    return $"{field} is at most {MaxTextLength} characters.";
                }

                set(value);
            }
        }

        rule.ByPlaceOfWork = ReadBool(arguments, "byPlaceOfWork") ?? rule.ByPlaceOfWork;
        rule.Enabled = ReadBool(arguments, "enabled") ?? rule.Enabled;

        if (!TryReadInt(arguments, "groupPriority", out var priority))
        {
            return "give groupPriority as a whole number.";
        }

        rule.GroupPriority = priority ?? rule.GroupPriority;

        if (arguments.ContainsKey("exceptJurisdictions"))
        {
            if (ReadList(arguments, "exceptJurisdictions") is not { } jurisdictions)
            {
                return $"give exceptJurisdictions as a list of at most {MaxListLength} texts.";
            }

            rule.ExceptJurisdictions = jurisdictions;
        }

        if (Read(arguments, "residency") is { } residency)
        {
            if (!Enum.TryParse<IncomeTaxResidency>(residency, ignoreCase: true, out var parsed))
            {
                return "give residency as Any, Resident or Nonresident.";
            }

            rule.Residency = parsed;
        }

        if (Read(arguments, "payer") is { } payer)
        {
            if (!Enum.TryParse<IncomeTaxPayer>(payer, ignoreCase: true, out var parsed))
            {
                return "give payer as Employee or Employer.";
            }

            rule.Payer = parsed;
        }

        if (arguments.ContainsKey("incomeKinds"))
        {
            var kinds = ReadList(arguments, "incomeKinds");
            var parsed = new List<IncomeKind>();

            foreach (var kind in kinds ?? [])
            {
                if (!Enum.TryParse<IncomeKind>(kind, ignoreCase: true, out var value))
                {
                    return "give incomeKinds as a list of Employment, Contractor, Pension or Other.";
                }

                parsed.Add(value);
            }

            rule.IncomeKinds = [.. parsed.Distinct()];
        }

        if (!TryReadDate(arguments, "effectiveFrom", out var from) || !TryReadDate(arguments, "effectiveTo", out var to))
        {
            return "give effectiveFrom and effectiveTo as yyyy-MM-dd.";
        }

        rule.EffectiveFrom = from ?? rule.EffectiveFrom;

        if (arguments.ContainsKey("effectiveTo"))
        {
            rule.EffectiveTo = to;
        }

        return null;
    }

    private static string ApplyCalculation(AIFunctionArguments arguments, IncomeTaxRule rule)
    {
        foreach (var (field, set) in new (string, Action<decimal?>)[]
        {
            ("rate", value => rule.Rate = value),
            ("fixedAmount", value => rule.FixedAmount = value),
            ("wageBase", value => rule.WageBase = value),
            ("wageThreshold", value => rule.WageThreshold = value),
            ("yearlyExemption", value => rule.YearlyExemption = value),
            ("yearlyMaximum", value => rule.YearlyMaximum = value),
            ("exemptionAllowance", value => rule.ExemptionAllowance = value),
            ("shareMultiplier", value => rule.ShareMultiplier = value),
            ("allowanceAmount", value => rule.AllowanceAmount = value),
            ("supplementalRate", value => rule.SupplementalRate = value),
            ("supplementalExcessRate", value => rule.SupplementalExcessRate = value),
            ("supplementalExcessThreshold", value => rule.SupplementalExcessThreshold = value),
        })
        {
            if (!arguments.ContainsKey(field))
            {
                continue;
            }

            if (!TryReadDecimal(arguments, field, out var value))
            {
                return $"give {field} as a number, or null to clear it.";
            }

            set(value);
        }

        if (arguments.ContainsKey("payerValue"))
        {
            var kind = Read(arguments, "payerValue");

            if (kind is not null && IncomeTaxPayerValueKinds.Find(kind) is null)
            {
                return "give payerValue as Rate, Multiplier or null.";
            }

            rule.PayerValue = IncomeTaxPayerValueKinds.Find(kind);
        }

        if (arguments.ContainsKey("taxTableId"))
        {
            rule.TaxTableId = Read(arguments, "taxTableId");
        }

        if (arguments.ContainsKey("shareOfTaxCode"))
        {
            rule.ShareOfTaxCode = Read(arguments, "shareOfTaxCode");
        }

        rule.Annualize = ReadBool(arguments, "annualize") ?? rule.Annualize;
        rule.UsesElections = ReadBool(arguments, "usesElections") ?? rule.UsesElections;

        if (arguments.ContainsKey("deductedTaxCodes"))
        {
            if (ReadList(arguments, "deductedTaxCodes") is not { } codes)
            {
                return $"give deductedTaxCodes as a list of at most {MaxListLength} codes.";
            }

            rule.DeductedTaxCodes = codes;
        }

        if (ReadJson(arguments, "tables") is { } tables)
        {
            if (tables.ValueKind != JsonValueKind.Object)
            {
                return "give tables as an object of table names and tax table ids.";
            }

            foreach (var table in tables.EnumerateObject())
            {
                if (table.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(table.Value.GetString()))
                {
                    rule.Tables[table.Name] = table.Value.GetString().Trim();
                }
                else if (table.Value.ValueKind is JsonValueKind.Null or JsonValueKind.String)
                {
                    rule.Tables.Remove(table.Name);
                }
                else
                {
                    return "give each table of tables as a tax table id.";
                }
            }
        }

        if (ReadJson(arguments, "parameters") is { } parameters)
        {
            if (parameters.ValueKind != JsonValueKind.Object)
            {
                return "give parameters as an object of parameter names and numbers.";
            }

            foreach (var parameter in parameters.EnumerateObject())
            {
                if (parameter.Value.ValueKind == JsonValueKind.Number && parameter.Value.TryGetDecimal(out var amount))
                {
                    rule.Parameters[parameter.Name] = amount;
                }
                else if (parameter.Value.ValueKind == JsonValueKind.Null)
                {
                    rule.Parameters.Remove(parameter.Name);
                }
                else
                {
                    return "give each parameter of parameters as a number, or null to remove it.";
                }
            }
        }

        return null;
    }

    private static List<string> ReadList(AIFunctionArguments arguments, string name)
    {
        if (ReadJson(arguments, name) is not { } element)
        {
            return [];
        }

        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() > MaxListLength || element.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
        {
            return null;
        }

        return [.. element.EnumerateArray().Select(item => item.GetString()?.Trim()).Where(item => !string.IsNullOrEmpty(item)).Distinct(StringComparer.Ordinal)];
    }
}

/// <summary>
/// Deletes an income tax rule, as the Income Tax Rules page's delete button does, with <c>ManageIncomeTaxRules</c>. Pay
/// already worked out keeps its taxes; it cannot be undone, so it asks for approval.
/// </summary>
internal sealed class DeleteIncomeTaxRuleTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteIncomeTaxRule";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "id": { "type": "string", "description": "The rule's id, from listRecords with the kind incomeTaxRule." }
      },
      "required": ["id"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes an income tax rule. Pay already worked out keeps its taxes; to stop a tax from a day on, give the rule a last day (effectiveTo) with saveIncomeTaxRule instead.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.ManageIncomeTaxRules;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<IIncomeTaxRuleManager>();
        var id = Read(arguments, "id");

        if (id is null || await manager.FindByIdAsync(id, cancellationToken) is not { } rule)
        {
            return $"Nothing was deleted: no income tax rule has the id '{id}'. List them with listRecords and the kind incomeTaxRule.";
        }

        return await manager.DeleteAsync(rule, cancellationToken)
            ? Json(new { deleted = true, id = rule.ItemId, name = rule.Name, message = "The income tax rule has been deleted." })
            : "Nothing was deleted: the income tax rule could not be deleted.";
    }
}

/// <summary>
/// Marks an income tax rule as checked against a source, such as "Michigan Form 446 (2026)", by the caller, now, or clears
/// the mark, as the Verify action of the Income Tax Rules page does, with <c>VerifyIncomeTaxRules</c>. The mark only
/// informs (an unchecked rule is still worked out) and can be changed again, so it asks for no approval.
/// </summary>
internal sealed class VerifyIncomeTaxRuleTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "verifyIncomeTaxRule";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "id": { "type": "string", "description": "The rule's id, from listRecords with the kind incomeTaxRule." },
        "source": { "type": "string", "description": "What the rule was checked against, such as Michigan Form 446 (2026)." },
        "clear": { "type": "boolean", "description": "true clears the mark instead." }
      },
      "required": ["id"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Marks an income tax rule as checked against the agency's publications, such as 'Michigan Form 446 (2026)', by you, now; or clears the mark. Any later change to the rule clears it too.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.VerifyIncomeTaxRules;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<IIncomeTaxRuleManager>();
        var id = Read(arguments, "id");

        if (id is null || await manager.FindByIdAsync(id, cancellationToken) is not { } rule)
        {
            return $"Nothing was marked: no income tax rule has the id '{id}'. List them with listRecords and the kind incomeTaxRule.";
        }

        var source = Read(arguments, "source");

        if (source?.Length > MaxTextLength)
        {
            return $"Nothing was marked: the source is at most {MaxTextLength} characters.";
        }

        var clear = ReadBool(arguments, "clear") == true;

        // The values are handed in, so the rule's handler keeps them rather than clearing the check as for an edit.
        await manager.UpdateAsync(rule, new JsonObject
        {
            [nameof(IncomeTaxRule.VerifiedBy)] = clear ? null : caller.Identity?.Name,
            [nameof(IncomeTaxRule.VerifiedUtc)] = clear ? null : services.GetRequiredService<IClock>().UtcNow,
            [nameof(IncomeTaxRule.VerificationSource)] = clear ? null : source,
        }, cancellationToken);

        return Json(new
        {
            verified = !clear,
            id = rule.ItemId,
            name = rule.Name,
            verifiedBy = rule.VerifiedBy,
            verificationSource = rule.VerificationSource,
            message = clear ? "The rule's verification has been cleared." : "The rule is marked as verified.",
        });
    }
}
