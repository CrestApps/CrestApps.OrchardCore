using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Taxation.Controllers;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Taxation.AI;

/// <summary>
/// Describes a tax form for the read-only <c>taxForm</c> record kind: its period, source, values, checks and fields with
/// their formulas. Forms are changed on their page, because their formulas are complex.
/// </summary>
internal static class TaxFormProjection
{
    /// <summary>
    /// Describes a form.
    /// </summary>
    /// <param name="form">The form.</param>
    /// <returns>The description.</returns>
    public static object Describe(TaxForm form)
        => new
        {
            id = form.ItemId,
            name = form.Name,
            displayName = form.DisplayName,
            description = form.Description,
            source = form.Source,
            jurisdiction = form.Jurisdiction,
            period = form.Period.ToString(),
            enabled = form.Enabled,
            hasRecipientStatements = form.HasRecipientStatements,
            recipientCondition = form.RecipientCondition,
            values = form.Values.Select(value => new { name = value.Name, year = value.Year, amount = value.Amount }),
            checks = form.Checks.Select(check => new { condition = check.Condition, note = check.Note }),
            fields = form.Fields.Select(field => new
            {
                number = field.Number,
                label = field.Label,
                level = field.Level.ToString(),
                formula = field.Formula,
                addToFiling = field.AddToFiling,
                acceptsReportedAmounts = field.AcceptsReportedAmounts,
                print = field.Print.ToString(),
            }),
        };
}

/// <summary>
/// Checks a tax form field's formula against the numbers of the form's other fields and the functions of its source, as
/// the Check button of the tax form editor does (<see cref="TaxFormFormulaChecker"/>), with <c>ManageTaxForms</c>. It only
/// reads: a formula is changed on the form's page.
/// </summary>
internal sealed class CheckTaxFormFormulaTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "checkTaxFormFormula";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "form": { "type": "string", "description": "The tax form's id or name, from listRecords with the kind taxForm." },
        "field": { "type": "string", "description": "The field's box or line number on the form." },
        "level": { "type": "string", "enum": ["Recipient", "Filing"], "description": "Whether it is a recipient field or a filing field, when the form has both with that number." },
        "formula": { "type": "string", "description": "A formula to try instead of the field's own. Left out, the field's stored formula is checked." }
      },
      "required": ["form", "field"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Checks a tax form field's formula, or a formula to try for it, against the form's other fields and its source's functions, and says what is wrong with it. It changes nothing: a formula is changed on the form's page.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.ManageTaxForms;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var forms = services.GetRequiredService<ITaxFormManager>();
        var key = Read(arguments, "form");
        var form = key is null ? null : await forms.FindByIdAsync(key, cancellationToken) ?? await forms.FindByNameAsync(key, cancellationToken);

        if (form is null)
        {
            return $"Nothing was checked: no tax form has the id or name '{key}'. List them with listRecords and the kind taxForm.";
        }

        var number = Read(arguments, "field");
        var level = Read(arguments, "level");
        var matches = form.Fields
            .Where(field => string.Equals(field.Number, number, StringComparison.Ordinal))
            .Where(field => level is null || string.Equals(field.Level.ToString(), level, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matches.Count != 1)
        {
            return matches.Count == 0
                ? $"Nothing was checked: the form {form.Name} has no field numbered '{number}'{(level is null ? string.Empty : $" at the {level} level")}."
                : $"Nothing was checked: the form {form.Name} has a recipient field and a filing field numbered '{number}': give the level.";
        }

        var target = matches[0];
        var formula = arguments.ContainsKey("formula") ? Read(arguments, "formula") : target.Formula;
        var request = new TaxFormFormulaCheck
        {
            Source = form.Source,
            Number = target.Number,
            Level = target.Level.ToString(),
            Formula = formula,
            RecipientNumbers = [.. form.Fields.Where(field => field.Level == TaxFormFieldLevel.Recipient).Select(field => field.Number)],
            TotaledNumbers = [.. form.Fields.Where(field => field.Level == TaxFormFieldLevel.Recipient && field.AddToFiling).Select(field => field.Number)],
            FilingNumbers = [.. form.Fields.Where(field => field.Level == TaxFormFieldLevel.Filing).Select(field => field.Number)],
        };

        var localizer = services.GetRequiredService<IStringLocalizer<CheckTaxFormFormulaTool>>();
        var (ok, message) = TaxFormFormulaChecker.Check(request, services.GetRequiredService<TaxFormFunctionCatalog>(), localizer);

        return Json(new
        {
            form = form.Name,
            field = target.Number,
            level = target.Level.ToString(),
            formula,
            stored = !arguments.ContainsKey("formula"),
            works = ok,
            message,
            note = "A formula is changed on the tax form's page; this only checks it.",
        });
    }
}
