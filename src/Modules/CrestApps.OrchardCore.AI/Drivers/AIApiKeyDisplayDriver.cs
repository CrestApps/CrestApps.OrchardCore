using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.Calendars;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.AI.Drivers;

/// <summary>
/// Displays an API key in the admin list and edits it.
/// </summary>
public sealed class AIApiKeyDisplayDriver : DisplayDriver<AIApiKey>
{
    private static readonly LocalizationSource _accessSource = LocalizationSource.Create<AIApiKeyDisplayDriver>("Access");
    private static readonly LocalizationSource _availabilitySource = LocalizationSource.Create<AIApiKeyDisplayDriver>("Availability");

    private readonly IRoleService _roleService;
    private readonly IAIProfileManager _profileManager;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIApiKeyDisplayDriver"/> class.
    /// </summary>
    /// <param name="roleService">Lists the roles a server key may act with.</param>
    /// <param name="profileManager">Lists the profiles a browser key may chat with.</param>
    /// <param name="localClock">Shows and reads the expiry in the site's time zone.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIApiKeyDisplayDriver(
        IRoleService roleService,
        IAIProfileManager profileManager,
        ILocalClock localClock,
        IStringLocalizer<AIApiKeyDisplayDriver> stringLocalizer)
    {
        _roleService = roleService;
        _profileManager = profileManager;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(AIApiKey key, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        return CombineAsync(
            View("AIApiKey_Fields_SummaryAdmin", key)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("AIApiKey_Description_SummaryAdmin", key)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            View("AIApiKey_DefaultTags_SummaryAdmin", key)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Access:5"),
            View("AIApiKey_Buttons_SummaryAdmin", key).Location("Actions:5"),
            View("AIApiKey_ActionsMenu_SummaryAdmin", key).Location("ActionsMenu:10"));
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(AIApiKey key, BuildEditorContext context)
    {
        return Combine(
            Initialize<AIApiKeyViewModel>("AIApiKeyFields_Edit", model => Populate(key, context, model))
                .Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.General, "10")),
            Initialize<AIApiKeyViewModel>("AIApiKeyAccess_Edit", model => PopulateAccessAsync(key, context, model))
                .Location(l => l.Zone("Content", "1").Card(_accessSource, "20")),
            Initialize<AIApiKeyViewModel>("AIApiKeyAvailability_Edit", model => PopulateAvailabilityAsync(key, context, model))
                .Location(l => l.Zone("Content", "1").Card(_availabilitySource, "30")));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(AIApiKey key, UpdateEditorContext context)
    {
        var model = new AIApiKeyViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // The kind is chosen once: a server key's secret cannot become public, nor the other way round.
        if (context.IsNew)
        {
            key.Kind = model.Kind;
        }

        var errors = AIApiKeyValidator.Apply(key, new AIApiKeyValues
        {
            Name = model.Name,
            Enabled = model.Enabled,
            ExpiresUtc = model.Expires is { } expires ? await _localClock.ToUtcLenientAsync(expires) : null,
            AllowedOrigins = (model.AllowedOrigins ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            AllowedProfileIds = model.AllowedProfileIds,
            Scopes = model.Scopes,
            Roles = model.Roles,
        }, S);

        foreach (var error in errors)
        {
            context.Updater.ModelState.AddModelError(Prefix, error.MemberNames.First(), error.ErrorMessage);
        }

        return Edit(key, context);
    }

    private static void Populate(AIApiKey key, BuildEditorContext context, AIApiKeyViewModel model)
    {
        model.Name = key.Name;
        model.Kind = key.Kind;
        model.IsNew = context.IsNew;
        model.PublicKey = key.PublicKey;
    }

    private async ValueTask PopulateAccessAsync(AIApiKey key, BuildEditorContext context, AIApiKeyViewModel model)
    {
        Populate(key, context, model);

        model.Scopes = key.Scopes?.ToArray() ?? [];
        model.Roles = key.Roles?.ToArray() ?? [];
        model.AllowedOrigins = string.Join(Environment.NewLine, key.AllowedOrigins ?? []);
        model.AllowedProfileIds = key.AllowedProfileIds?.ToArray() ?? [];
        model.AvailableRoles = (await _roleService.GetRoleNamesAsync())
            .Where(role => !string.Equals(role, OrchardCoreConstants.Roles.Anonymous, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(role => new SelectListItem(role, role, model.Roles.Contains(role, StringComparer.OrdinalIgnoreCase)))
            .ToList();
        model.AvailableProfiles = (await _profileManager.GetAllAsync())
            .OrderBy(profile => profile.DisplayText ?? profile.Name, StringComparer.OrdinalIgnoreCase)
            .Select(profile => new SelectListItem(profile.DisplayText ?? profile.Name, profile.ItemId, model.AllowedProfileIds.Contains(profile.ItemId)))
            .ToList();
    }

    private async ValueTask PopulateAvailabilityAsync(AIApiKey key, BuildEditorContext context, AIApiKeyViewModel model)
    {
        Populate(key, context, model);

        model.Expires = key.ExpiresUtc is { } expiresUtc
            ? (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(expiresUtc, DateTimeKind.Utc))).DateTime
            : null;
        model.Enabled = key.Enabled;
    }
}
