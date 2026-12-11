using System.Globalization;
using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.PointOfSale.Models;
using CrestApps.OrchardCore.PointOfSale.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.PointOfSale.Services;

/// <summary>
/// The register editor's rules, for the admin page and the <c>saveRegister</c> AI tool alike: a name, one of the store's
/// inventory locations, the store's street address, city and two-letter country (its sales are taxed by it), a
/// three-letter currency or none, roles that exist, and department keys whose department exists and whose preset amount
/// the department can ring up.
/// </summary>
public sealed class RegisterEditorRules
{
    private readonly IInventoryLocationService _locations;
    private readonly IPosDepartmentStore _departments;
    private readonly IRoleService _roleService;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public RegisterEditorRules(
        IInventoryLocationService locations,
        IPosDepartmentStore departments,
        IRoleService roleService,
        IClock clock,
        IStringLocalizer<RegisterEditorRules> stringLocalizer)
    {
        _locations = locations;
        _departments = departments;
        _roleService = roleService;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Checks the values of a register's editor.
    /// </summary>
    /// <param name="model">The values.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The field names and messages of the values that are not valid.</returns>
    public async Task<IReadOnlyList<(string Field, string Message)>> ValidateAsync(RegisterEditViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);

        var errors = new List<(string, string)>();

        if (string.IsNullOrWhiteSpace(model.Name))
        {
            errors.Add((nameof(model.Name), S["Name the register, such as the store and till it's at."]));
        }

        var locations = await _locations.GetLocationsAsync();

        if (!locations.Any(location => location.LocationId == model.LocationId))
        {
            errors.Add((nameof(model.LocationId), S["Choose the store location the register sells from."]));
        }

        if (string.IsNullOrWhiteSpace(model.AddressLine1) || string.IsNullOrWhiteSpace(model.City) || !CountryCodeUtility.IsCountryCode(model.Country?.Trim()))
        {
            errors.Add((nameof(model.AddressLine1), S["Enter the store's street address, city and two-letter country code: its sales are taxed by it."]));
        }

        if (!string.IsNullOrWhiteSpace(model.Currency) && model.Currency.Trim().Length != 3)
        {
            errors.Add((nameof(model.Currency), S["Enter a three-letter currency code, such as USD, or leave it blank."]));
        }

        if (model.Roles is { Count: > 0 } roles)
        {
            // The roles the page offers: every role but the built-in Anonymous and Authenticated ones.
            var known = (await _roleService.GetRoleNamesAsync())
                .Where(role => !string.Equals(role, "Anonymous", StringComparison.OrdinalIgnoreCase) && !string.Equals(role, "Authenticated", StringComparison.OrdinalIgnoreCase))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var role in roles.Where(role => !string.IsNullOrWhiteSpace(role) && !known.Contains(role.Trim())))
            {
                errors.Add((nameof(model.Roles), S["There's no role named {0}.", role.Trim()]));
            }
        }

        var departments = (await _departments.GetAllAsync(cancellationToken)).ToDictionary(department => department.ItemId, StringComparer.Ordinal);

        foreach (var key in model.Keys ?? [])
        {
            if (string.IsNullOrEmpty(key?.DepartmentId))
            {
                continue;
            }

            if (!departments.TryGetValue(key.DepartmentId, out var department))
            {
                errors.Add((nameof(model.Keys), S["A key names a department that no longer exists. Choose another or remove the key."]));

                continue;
            }

            if (!string.IsNullOrWhiteSpace(key.PresetAmount) &&
                (ParseAmount(key.PresetAmount) is not { } preset || PosDepartments.CheckAmount(department, preset, null, S) is not null))
            {
                errors.Add((nameof(model.Keys), S["The preset amount of the {0} key isn't one {0} can ring up.", department.Name]));
            }
        }

        return errors;
    }

    /// <summary>
    /// Copies the values of a register's editor, checked by <see cref="ValidateAsync"/>, onto the register, trimmed as
    /// they are stored, and stamps it.
    /// </summary>
    /// <param name="model">The values.</param>
    /// <param name="register">The register.</param>
    public void Apply(RegisterEditViewModel model, Register register)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(register);

        register.Name = model.Name?.Trim();
        register.LocationId = model.LocationId;
        register.Currency = string.IsNullOrWhiteSpace(model.Currency) ? null : model.Currency.Trim().ToUpperInvariant();
        register.IsEnabled = model.IsEnabled;
        register.Roles = [.. (model.Roles ?? []).Where(role => !string.IsNullOrWhiteSpace(role)).Select(role => role.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)];
        register.Keys = [.. (model.Keys ?? [])
            .Where(key => !string.IsNullOrEmpty(key?.DepartmentId))
            .Select(key => new RegisterKey
            {
                DepartmentId = key.DepartmentId,
                Label = string.IsNullOrWhiteSpace(key.Label) ? null : key.Label.Trim(),
                PresetAmount = ParseAmount(key.PresetAmount),
            })];
        register.Address = new Address
        {
            Name = model.Name?.Trim(),
            AddressLine1 = model.AddressLine1?.Trim(),
            AddressLine2 = string.IsNullOrWhiteSpace(model.AddressLine2) ? null : model.AddressLine2.Trim(),
            City = model.City?.Trim(),
            Region = string.IsNullOrWhiteSpace(model.Region) ? null : model.Region.Trim(),
            PostalCode = string.IsNullOrWhiteSpace(model.PostalCode) ? null : model.PostalCode.Trim(),
            Country = model.Country?.Trim().ToUpperInvariant(),
        };
        register.ModifiedUtc = _clock.UtcNow;
    }

    /// <summary>
    /// Copies a register onto the values of its editor, the preset amounts written in the invariant culture.
    /// </summary>
    /// <param name="register">The register.</param>
    /// <returns>The values.</returns>
    public static RegisterEditViewModel ToModel(Register register)
    {
        ArgumentNullException.ThrowIfNull(register);

        return new RegisterEditViewModel
        {
            ItemId = register.ItemId,
            Name = register.Name,
            LocationId = register.LocationId,
            Currency = register.Currency,
            IsEnabled = register.IsEnabled,
            Roles = [.. register.Roles ?? []],
            Keys = [.. (register.Keys ?? []).Select(key => new RegisterKeyViewModel
            {
                DepartmentId = key.DepartmentId,
                Label = key.Label,
                PresetAmount = key.PresetAmount?.ToString(CultureInfo.InvariantCulture),
            })],
            AddressLine1 = register.Address?.AddressLine1,
            AddressLine2 = register.Address?.AddressLine2,
            City = register.Address?.City,
            Region = register.Address?.Region,
            PostalCode = register.Address?.PostalCode,
            Country = register.Address?.Country,
        };
    }

    // Amounts are typed in the invariant culture, as the number field sends them, so "2,50" is never read as 250.
    private static decimal? ParseAmount(string value)
        => decimal.TryParse(value?.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) && amount > 0m
            ? Math.Round(amount, 2, MidpointRounding.AwayFromZero)
            : null;
}
