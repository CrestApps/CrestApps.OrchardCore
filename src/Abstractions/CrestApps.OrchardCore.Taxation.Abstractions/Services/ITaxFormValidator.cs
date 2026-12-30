using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// Checks what the module of a tax form source keeps on a form, such as Payroll's due dates, so the editor, a recipe
/// and a deployment plan follow the same rules. Register one with <c>TryAddEnumerable</c> as a scoped service.
/// </summary>
public interface ITaxFormValidator
{
    /// <summary>
    /// Gets the source whose forms this checks, such as Payroll.
    /// </summary>
    string Source { get; }

    /// <summary>
    /// Finds what is wrong with a form.
    /// </summary>
    /// <param name="form">The form.</param>
    /// <returns>Each problem in words people read, with the name of the setting it is about.</returns>
    IEnumerable<(string Setting, string Message)> Validate(TaxForm form);
}
