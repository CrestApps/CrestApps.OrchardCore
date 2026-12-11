using System.Globalization;
using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Marketplace.Services;

/// <summary>
/// The rules of a vendor that the vendor editor checks, for the admin page and the AI record tools alike: a name, a
/// commission from 0 to 100 percent or none (the store's), and managing users that exist.
/// </summary>
internal sealed class VendorRules
{
    private readonly IUserService _userService;

    internal readonly IStringLocalizer S;

    public VendorRules(
        IUserService userService,
        IStringLocalizer<VendorRules> stringLocalizer)
    {
        _userService = userService;
        S = stringLocalizer;
    }

    /// <summary>
    /// Checks the values of a vendor's editor and, when they are valid, copies them onto the vendor.
    /// </summary>
    /// <param name="model">The values.</param>
    /// <param name="vendor">The vendor.</param>
    /// <returns>The field names and messages of the values that are not valid; none when the vendor was changed.</returns>
    public async Task<IReadOnlyList<(string Field, string Message)>> ApplyAsync(VendorEditViewModel model, Vendor vendor)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(vendor);

        var errors = new List<(string, string)>();

        if (string.IsNullOrWhiteSpace(model.Name))
        {
            errors.Add((nameof(model.Name), S["Enter the vendor's name."]));
        }

        decimal? commission = null;

        if (!string.IsNullOrWhiteSpace(model.CommissionPercent))
        {
            if (!decimal.TryParse(model.CommissionPercent.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) || parsed is < 0m or > 100m)
            {
                errors.Add((nameof(model.CommissionPercent), S["Enter the commission as a percent from 0 to 100, or leave it empty for the store's."]));
            }
            else
            {
                commission = parsed;
            }
        }

        var userIds = new List<string>();
        var userNames = new List<string>();

        foreach (var name in (model.UserNames ?? string.Empty).Split([',', '\n', '\r', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (await _userService.GetUserAsync(name) is User known)
            {
                userIds.Add(known.UserId);
                userNames.Add(known.UserName);
            }
            else
            {
                errors.Add((nameof(model.UserNames), S["There's no user named {0}.", name]));
            }
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        vendor.Name = model.Name.Trim();
        vendor.Email = string.IsNullOrWhiteSpace(model.Email) ? null : model.Email.Trim();
        vendor.UserIds = userIds;
        vendor.UserNames = userNames;
        vendor.CommissionPercent = commission;
        vendor.Country = CountryCodeUtility.IsCountryCode(model.Country) ? CountryCodeUtility.Normalize(model.Country) : null;
        vendor.Status = Enum.IsDefined(model.Status) ? model.Status : VendorStatus.Active;

        return errors;
    }
}
