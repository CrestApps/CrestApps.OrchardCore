using CrestApps.OrchardCore.Assets.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Assets.Services;

/// <summary>
/// The names people read for an asset's status, life cycle state, owner and its type's category and attribute kinds,
/// instead of the enum values ("InService", "CustomerUnit", "YesNo"...). Views inject
/// <c>IStringLocalizer&lt;AssetNames&gt;</c> to use them.
/// </summary>
public sealed class AssetNames
{
    private AssetNames()
    {
    }

    /// <summary>
    /// Returns the name of an asset status.
    /// </summary>
    /// <param name="S">The string localizer.</param>
    /// <param name="status">The status.</param>
    /// <returns>Its name.</returns>
    public static string Of(IStringLocalizer S, AssetStatus status)
        => status switch
        {
            AssetStatus.Active => S["Active"],
            AssetStatus.InService => S["In service"],
            AssetStatus.OutOfService => S["Out of service"],
            AssetStatus.Retired => S["Retired"],
            _ => status.ToString(),
        };

    /// <summary>
    /// Returns the name of a life cycle state.
    /// </summary>
    /// <param name="S">The string localizer.</param>
    /// <param name="state">The state.</param>
    /// <returns>Its name.</returns>
    public static string Of(IStringLocalizer S, AssetLifecycleState state)
        => state switch
        {
            AssetLifecycleState.Ordered => S["Ordered"],
            AssetLifecycleState.InStock => S["In stock"],
            AssetLifecycleState.Deployed => S["Deployed"],
            AssetLifecycleState.InRepair => S["In repair"],
            AssetLifecycleState.Retired => S["Retired"],
            AssetLifecycleState.Disposed => S["Disposed"],
            _ => state.ToString(),
        };

    /// <summary>
    /// Returns the name of an asset category.
    /// </summary>
    /// <param name="S">The string localizer.</param>
    /// <param name="category">The category.</param>
    /// <returns>Its name.</returns>
    public static string Of(IStringLocalizer S, AssetCategory category)
        => category switch
        {
            AssetCategory.Equipment => S["Equipment"],
            AssetCategory.Vehicle => S["Vehicle"],
            AssetCategory.Tool => S["Tool"],
            AssetCategory.CustomerUnit => S["Customer unit"],
            AssetCategory.Component => S["Component"],
            AssetCategory.Facility => S["Facility"],
            _ => category.ToString(),
        };

    /// <summary>
    /// Returns the name of an attribute kind.
    /// </summary>
    /// <param name="S">The string localizer.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>Its name.</returns>
    public static string Of(IStringLocalizer S, AssetAttributeKind kind)
        => kind switch
        {
            AssetAttributeKind.Text => S["Text"],
            AssetAttributeKind.Number => S["Number"],
            AssetAttributeKind.Date => S["Date"],
            AssetAttributeKind.YesNo => S["Yes or no"],
            _ => kind.ToString(),
        };

    /// <summary>
    /// Returns the name of the kind of an asset's owner.
    /// </summary>
    /// <param name="S">The string localizer.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>Its name.</returns>
    public static string Of(IStringLocalizer S, AssetOwnerKind kind)
        => kind switch
        {
            AssetOwnerKind.Internal => S["The business"],
            AssetOwnerKind.Customer => S["Customer"],
            AssetOwnerKind.Account => S["Account"],
            AssetOwnerKind.Contact => S["Contact"],
            _ => kind.ToString(),
        };

    /// <summary>
    /// Returns the choices of a select for an enum, each with its name; the value is the enum's name, which model
    /// binding reads back.
    /// </summary>
    /// <typeparam name="TEnum">The enum.</typeparam>
    /// <param name="S">The string localizer.</param>
    /// <param name="name">Returns the name of a value.</param>
    /// <returns>The choices, in the enum's order.</returns>
    public static List<SelectListItem> Choices<TEnum>(IStringLocalizer S, Func<IStringLocalizer, TEnum, string> name)
        where TEnum : struct, Enum
        => [.. Enum.GetValues<TEnum>().Select(value => new SelectListItem(name(S, value), value.ToString()))];
}
