using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.PointOfSale.Models;
using CrestApps.OrchardCore.PointOfSale.ViewModels;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.PointOfSale.Services;

/// <summary>
/// The department editor's rules, for the admin page and the AI record tools alike: the amounts it types, and the
/// department's own rules (<see cref="PosDepartments.Validate"/>) against the other departments.
/// </summary>
public sealed class PosDepartmentEditorRules
{
    private readonly IPosDepartmentStore _departments;
    private readonly IEnumerable<INamedCatalog<TaxCategory>> _taxCategories;

    internal readonly IStringLocalizer S;

    public PosDepartmentEditorRules(
        IPosDepartmentStore departments,
        IEnumerable<INamedCatalog<TaxCategory>> taxCategories,
        IStringLocalizer<PosDepartmentEditorRules> stringLocalizer)
    {
        _departments = departments;
        _taxCategories = taxCategories;
        S = stringLocalizer;
    }

    /// <summary>
    /// Checks the values of a department's editor.
    /// </summary>
    /// <param name="model">The values.</param>
    /// <param name="itemId">The department's id, so its own number is not counted as taken; <see langword="null"/> for a new one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The field names and messages of the values that are not valid.</returns>
    public async Task<IReadOnlyList<(string Field, string Message)>> ValidateAsync(PosDepartmentEditViewModel model, string itemId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);

        var errors = new List<(string, string)>();

        if (!TryParseAmount(model.MinimumAmount, out _))
        {
            errors.Add((nameof(model.MinimumAmount), S["Enter an amount more than zero, such as 50.00, or leave it blank."]));
        }

        if (!TryParseAmount(model.MaximumAmount, out _))
        {
            errors.Add((nameof(model.MaximumAmount), S["Enter an amount more than zero, such as 50.00, or leave it blank."]));
        }

        var candidate = ToDepartment(model, itemId);

        foreach (var problem in PosDepartments.Validate(candidate, await _departments.GetAllAsync(cancellationToken), S))
        {
            errors.Add((string.Empty, problem));
        }

        return errors;
    }

    /// <summary>
    /// Copies the values of a department's editor onto the department, tidied as they are stored
    /// (<see cref="PosDepartments.Normalize"/>). An amount that is not a number is left out.
    /// </summary>
    /// <param name="model">The values.</param>
    /// <param name="department">The department.</param>
    public static void Apply(PosDepartmentEditViewModel model, PosDepartment department)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(department);

        var candidate = ToDepartment(model, department.ItemId);

        department.Name = candidate.Name;
        department.Number = candidate.Number;
        department.TaxCategoryCode = candidate.TaxCategoryCode;
        department.Color = candidate.Color;
        department.MinimumAmount = candidate.MinimumAmount;
        department.MaximumAmount = candidate.MaximumAmount;
        department.Position = candidate.Position;
        department.IsEnabled = candidate.IsEnabled;
    }

    /// <summary>
    /// Copies a department onto the values of its editor, with the tax categories to pick from.
    /// </summary>
    /// <param name="department">The department.</param>
    /// <param name="model">The values.</param>
    public async ValueTask PopulateAsync(PosDepartment department, PosDepartmentEditViewModel model)
    {
        ArgumentNullException.ThrowIfNull(department);
        ArgumentNullException.ThrowIfNull(model);

        model.ItemId = department.ItemId;
        model.Name = department.Name;
        model.Number = department.Number;
        model.TaxCategoryCode = department.TaxCategoryCode;
        model.Color = department.Color;
        model.MinimumAmount = department.MinimumAmount?.ToString(CultureInfo.InvariantCulture);
        model.MaximumAmount = department.MaximumAmount?.ToString(CultureInfo.InvariantCulture);
        model.Position = department.Position;
        model.IsEnabled = department.IsEnabled;

        var catalog = _taxCategories.FirstOrDefault();

        if (catalog is null)
        {
            return;
        }

        model.HasTaxCategories = true;
        model.TaxCategories =
        [
            new SelectListItem(S["The store's default rate"], string.Empty, string.IsNullOrEmpty(model.TaxCategoryCode)),
            .. (await catalog.GetAllAsync())
                .Where(category => !string.IsNullOrEmpty(category.Code))
                .OrderBy(category => category.Name, StringComparer.OrdinalIgnoreCase)
                .Select(category => new SelectListItem($"{category.Name} ({category.Code})", category.Code, string.Equals(category.Code, model.TaxCategoryCode, StringComparison.OrdinalIgnoreCase))),
        ];

        // A code no category has any more still shows, so saving doesn't quietly drop it.
        if (!string.IsNullOrEmpty(model.TaxCategoryCode) && !model.TaxCategories.Any(item => item.Selected))
        {
            model.TaxCategories.Add(new SelectListItem(model.TaxCategoryCode, model.TaxCategoryCode, true));
        }
    }

    /// <summary>
    /// Returns the position a new department takes: after every other one, as the page's Add does.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<int> GetNextPositionAsync(CancellationToken cancellationToken = default)
        => (await _departments.GetAllAsync(cancellationToken)).Select(department => department.Position).DefaultIfEmpty(0).Max() + 1;

    private static PosDepartment ToDepartment(PosDepartmentEditViewModel model, string itemId)
    {
        _ = TryParseAmount(model.MinimumAmount, out var minimum);
        _ = TryParseAmount(model.MaximumAmount, out var maximum);

        var department = new PosDepartment
        {
            ItemId = itemId,
            Name = model.Name,
            Number = model.Number,
            TaxCategoryCode = model.TaxCategoryCode,
            Color = model.Color,
            MinimumAmount = minimum,
            MaximumAmount = maximum,
            Position = model.Position,
            IsEnabled = model.IsEnabled,
        };

        PosDepartments.Normalize(department);

        return department;
    }

    // Amounts are typed in the invariant culture, as the number field sends them, so "2,50" is never read as 250.
    private static bool TryParseAmount(string value, out decimal? amount)
    {
        amount = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (decimal.TryParse(value.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) && parsed > 0m)
        {
            amount = parsed;

            return true;
        }

        return false;
    }
}
