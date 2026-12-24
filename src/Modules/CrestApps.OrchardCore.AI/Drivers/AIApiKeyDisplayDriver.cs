using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.Calendars;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Drivers;

/// <summary>
/// Displays an API key in the admin list and edits it.
/// </summary>
public sealed class AIApiKeyDisplayDriver : DisplayDriver<AIApiKey>
{
    private static readonly LocalizationSource _accessSource = LocalizationSource.Create<AIApiKeyDisplayDriver>("Access");
    private static readonly LocalizationSource _availabilitySource = LocalizationSource.Create<AIApiKeyDisplayDriver>("Availability");

    private readonly AIServiceIdentityRoles _serviceIdentityRoles;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAIProfileManager _profileManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly ILocalClock _localClock;
    private readonly INotifier _notifier;
    private readonly AIToolDefinitionOptions _toolDefinitions;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIApiKeyDisplayDriver"/> class.
    /// </summary>
    /// <param name="serviceIdentityRoles">Decides the roles a server key may act as, and which of them the editor may choose.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor, for the person who saves the key.</param>
    /// <param name="profileManager">Lists the profiles a browser key may chat with.</param>
    /// <param name="authorizationService">Decides which of those profiles the person who saves the key may query.</param>
    /// <param name="localClock">Shows and reads the expiry in the site's time zone.</param>
    /// <param name="notifier">Warns when a browser key opens a profile with tools not safe for visitors.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public AIApiKeyDisplayDriver(
        AIServiceIdentityRoles serviceIdentityRoles,
        IHttpContextAccessor httpContextAccessor,
        IAIProfileManager profileManager,
        IAuthorizationService authorizationService,
        ILocalClock localClock,
        INotifier notifier,
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IStringLocalizer<AIApiKeyDisplayDriver> stringLocalizer,
        IHtmlLocalizer<AIApiKeyDisplayDriver> htmlLocalizer)
    {
        _serviceIdentityRoles = serviceIdentityRoles;
        _httpContextAccessor = httpContextAccessor;
        _profileManager = profileManager;
        _authorizationService = authorizationService;
        _localClock = localClock;
        _notifier = notifier;
        _toolDefinitions = toolDefinitions.Value;
        S = stringLocalizer;
        H = htmlLocalizer;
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

        DateTime? expiresUtc = model.Expires is { } expires ? await _localClock.ToUtcLenientAsync(expires) : null;

        // A server key acts as its roles, so only a role the person saving it may choose can be added: never the
        // Administrator role, a role that holds a security-critical permission or one that runs the site, nor a role with a
        // permission the person doesn't hold. A role saved before may stay, but the key can't be given more reach with it.
        if (key.Kind == AIApiKeyKind.Server)
        {
            var user = _httpContextAccessor.HttpContext?.User;
            var saved = new HashSet<string>(key.Roles ?? [], StringComparer.OrdinalIgnoreCase);

            foreach (var role in (model.Roles ?? []).Where(role => !string.IsNullOrEmpty(role) && !saved.Contains(role)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!await _serviceIdentityRoles.CanChooseAsync(user, role))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.Roles), S["You can't choose the role '{0}'. An API key may act only as a role that is not the Administrator role, holds no security-critical permission and no permission that runs the site, and whose every permission you hold.", role]);
                }
            }

            var lockedRoles = context.IsNew
                ? []
                : await AIApiKeyRoleLock.GetLockedRolesAsync(_serviceIdentityRoles, user, saved.Intersect(model.Roles ?? [], StringComparer.OrdinalIgnoreCase));

            if (lockedRoles.Count > 0)
            {
                foreach (var field in AIApiKeyRoleLock.GetWidenedFields(key, model.Enabled, expiresUtc, model.Scopes))
                {
                    context.Updater.ModelState.AddModelError(
                        Prefix,
                        field == nameof(AIApiKeyValues.ExpiresUtc) ? nameof(model.Expires) : field,
                        S["The key acts as a role you can't choose ({0}), so you can't let it do more: add an area, enable it again or make it last longer. Remove the role first, or ask someone who holds its permissions.", string.Join(", ", lockedRoles)]);
                }
            }
        }

        var origins = (model.AllowedOrigins ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var lockedProfileIds = key.Kind == AIApiKeyKind.Browser
            ? await CheckProfilesAsync(key, model, expiresUtc, origins, context)
            : [];

        var errors = AIApiKeyValidator.Apply(key, new AIApiKeyValues
        {
            Name = model.Name,
            Enabled = model.Enabled,
            ExpiresUtc = expiresUtc,
            AllowedOrigins = origins,
            AllowedProfileIds = (model.AllowedProfileIds ?? []).Union(lockedProfileIds, StringComparer.Ordinal),
            Scopes = model.Scopes,
            Roles = model.Roles,
        }, S);

        foreach (var error in errors)
        {
            context.Updater.ModelState.AddModelError(Prefix, error.MemberNames.First(), error.ErrorMessage);
        }

        // A browser key is public: whoever opens the page that carries it can chat with its profiles.
        if (context.Updater.ModelState.IsValid && key.Kind == AIApiKeyKind.Browser && key.Enabled)
        {
            // The editor isn't told about a profile they may not query.
            foreach (var profileId in (key.AllowedProfileIds ?? []).Except(lockedProfileIds, StringComparer.Ordinal))
            {
                var profile = await _profileManager.FindByIdAsync(profileId);
                var notSafe = profile is null ? [] : AIProfileReach.GetNotSafeForVisitors(profile, _toolDefinitions);

                if (notSafe.Count > 0)
                {
                    await _notifier.WarningAsync(H["This browser API key, which is public, lets anyone chat with the AI profile '{0}', and it has {1}, which are not marked safe for callers who are not signed in. Remove them from the profile, or use a profile made for visitors.",
                        profile.DisplayText ?? profile.Name,
                        string.Join(", ", notSafe)]);
                }
            }
        }

        return Edit(key, context);
    }

    // A browser key lets anyone chat with its profiles, so only a profile the person saving it may chat with can be added. A
    // profile saved before that they may not query stays, although the form can't name it, but the key can't open it further.
    private async Task<IReadOnlyList<string>> CheckProfilesAsync(AIApiKey key, AIApiKeyViewModel model, DateTime? expiresUtc, string[] origins, UpdateEditorContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var saved = context.IsNew ? [] : key.AllowedProfileIds?.ToArray() ?? [];
        var added = (model.AllowedProfileIds ?? [])
            .Where(id => !string.IsNullOrEmpty(id))
            .Except(saved, StringComparer.Ordinal)
            .ToArray();

        foreach (var profileId in added)
        {
            // The same answer whether the profile is missing or not allowed, so an ID can't be guessed.
            if (await _profileManager.FindByIdAsync(profileId) is not { } profile || !await CanQueryAsync(user, profile))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.AllowedProfileIds), S["You can't add this profile. A browser key may only name profiles you may chat with yourself."]);

                break;
            }
        }

        var locked = await AIApiKeyProfileLock.GetLockedProfileIdsAsync(_authorizationService, _profileManager, user, saved);

        if (locked.Count > 0)
        {
            foreach (var field in AIApiKeyProfileLock.GetWidenedFields(key, model.Enabled, expiresUtc, origins))
            {
                context.Updater.ModelState.AddModelError(
                    Prefix,
                    field == nameof(AIApiKeyValues.ExpiresUtc) ? nameof(model.Expires) : field,
                    S["The key names a profile you may not chat with, so you can't open it further: add a web site, enable it again or make it last longer. Ask someone who may chat with all its profiles."]);
            }
        }

        return locked;
    }

    private Task<bool> CanQueryAsync(ClaimsPrincipal user, AIProfile profile)
        => _authorizationService.AuthorizeAsync(user ?? new ClaimsPrincipal(new ClaimsIdentity()), AIPermissions.QueryAnyAIProfile, profile);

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
        model.AvailableRoles = (await _serviceIdentityRoles.GetChoosableRolesAsync(_httpContextAccessor.HttpContext?.User))
            .Concat(model.Roles)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(role => new SelectListItem(role, role, model.Roles.Contains(role, StringComparer.OrdinalIgnoreCase)))
            .ToList();

        var user = _httpContextAccessor.HttpContext?.User;
        var profiles = new List<AIProfile>();

        foreach (var profile in await _profileManager.GetAllAsync())
        {
            if (await CanQueryAsync(user, profile))
            {
                profiles.Add(profile);
            }
            else if (model.AllowedProfileIds.Contains(profile.ItemId))
            {
                model.HiddenProfileCount++;
            }
        }

        model.AvailableProfiles = profiles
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
