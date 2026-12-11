using CrestApps.OrchardCore.Taxation.Controllers;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// Checks a tax form field's formula against the numbers of the form's other fields and the functions of the form's source,
/// as the tax form editor's Check button does (<see cref="TaxFormsController.CheckFormula"/>) and the
/// <c>checkTaxFormFormula</c> AI tool does for a stored form.
/// </summary>
internal static class TaxFormFormulaChecker
{
    /// <summary>
    /// Checks a formula.
    /// </summary>
    /// <param name="request">The field, its formula, the form's source and the numbers of the form's other fields.</param>
    /// <param name="functions">The formula functions of the tax forms.</param>
    /// <param name="S">The localizer of the messages.</param>
    /// <returns>Whether the formula works, and what is wrong with it.</returns>
    public static (bool Ok, string Message) Check(TaxFormFormulaCheck request, TaxFormFunctionCatalog functions, IStringLocalizer S)
    {
        ArgumentNullException.ThrowIfNull(functions);
        ArgumentNullException.ThrowIfNull(S);

        if (string.IsNullOrWhiteSpace(request?.Formula))
        {
            return (true, S["No formula: the field is zero, plus what the source's records report to it."].Value);
        }

        var level = string.Equals(request.Level, nameof(TaxFormFieldLevel.Filing), StringComparison.Ordinal) ? TaxFormFieldLevel.Filing : TaxFormFieldLevel.Recipient;
        var form = new TaxForm { Name = "CHECK", DisplayName = "Check", Source = request.Source, Jurisdiction = "XX" };

        foreach (var number in (request.RecipientNumbers ?? []).Where(number => !string.IsNullOrWhiteSpace(number)).Distinct(StringComparer.Ordinal))
        {
            form.Fields.Add(new TaxFormField { Number = number.Trim(), Level = TaxFormFieldLevel.Recipient, AddToFiling = request.TotaledNumbers?.Contains(number) == true });
        }

        foreach (var number in (request.FilingNumbers ?? []).Where(number => !string.IsNullOrWhiteSpace(number)).Distinct(StringComparer.Ordinal))
        {
            form.Fields.Add(new TaxFormField { Number = number.Trim(), Level = TaxFormFieldLevel.Filing });
        }

        // The field itself, so a formula that reads it through others is caught too.
        var self = string.IsNullOrWhiteSpace(request.Number) ? "__field" : request.Number.Trim();

        form.Fields = [.. form.Fields.Where(field => !(field.Level == level && field.Number == self))];
        form.Fields.Add(new TaxFormField { Number = self, Level = level, Formula = request.Formula });

        return TaxFormFormulas.Compile(form, functions.For(request.Source), S, out var errors) is null
            ? (false, string.Join(" ", errors.Select(error => error.Message).Distinct(StringComparer.Ordinal)))
            : (true, S["The formula works."].Value);
    }
}
