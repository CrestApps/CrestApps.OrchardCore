using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Agreements.ViewModels;

/// <summary>
/// Tells the agreement editor's cards whether a folded row (a new entitlement, rule, recurring line or milestone, or the
/// fields of an existing one) opens when the page comes back: when the form was refused and the row has an error or,
/// for a new row, something typed into one of its fields, so nothing typed is hidden.
/// </summary>
public static class AgreementEditorSections
{
    /// <summary>
    /// Gets whether the row whose fields are named <paramref name="prefix"/><c>.Field</c> opens.
    /// </summary>
    /// <param name="modelState">The page's model state.</param>
    /// <param name="prefix">The row's name, such as <c>Agreement.Rows[2]</c>.</param>
    /// <param name="fields">The fields of a new row whose posted value means it was filled in; empty for an existing
    /// row, which opens only on an error.</param>
    /// <returns>Whether the row opens.</returns>
    public static bool IsOpen(ModelStateDictionary modelState, string prefix, params string[] fields)
    {
        if (modelState is null || modelState.IsValid || string.IsNullOrEmpty(prefix))
        {
            return false;
        }

        foreach (var (key, entry) in modelState)
        {
            if (!key.StartsWith(prefix + ".", StringComparison.Ordinal))
            {
                continue;
            }

            if (entry.Errors.Count > 0)
            {
                return true;
            }

            var field = key[(prefix.Length + 1)..];

            if (fields.Any(name => field.Equals(name, StringComparison.Ordinal) || field.StartsWith(name + "[", StringComparison.Ordinal))
                && !string.IsNullOrWhiteSpace(entry.AttemptedValue)
                && !string.Equals(entry.AttemptedValue, "false", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
